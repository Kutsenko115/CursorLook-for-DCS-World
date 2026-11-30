using System.Diagnostics;
using System.IO;
using System.Text;
using CursorLook.App.Platform;
using CursorLook.Core;

namespace CursorLook.App;

public sealed record AutoCalOutcome(ParallaxResult Result, (double Factor, double RmsPx, int Tracks, bool Ok) Roll,
    double GameFov, ScreenRect Rect, TargetKind Target, string Log)
{
    public bool Ok => Result.Ok;
}

/// <summary>
/// Автокалибровка без участия пользователя. Камера пошагово поворачивается на известные
/// модельные углы (вправо, вниз, вправо и влево с наклоном вниз, вверх), программа снимает экран
/// и отслеживает контрастные детали кабины (курсор DCS аппаратный и в снимки не попадает).
/// По трекам находятся масштаб углов, фокусное расстояние, реальный наклон камеры и — так как
/// DCS вращает голову вокруг «шеи» — расстояние до каждой детали (карта глубины кабины).
/// </summary>
public static class AutoCalibrator
{
    private const int SettleMs = 250;       // задержка opentrack + кадр игры + запас
    private const double MinScore = 0.75;   // ниже — деталь потеряна

    public static Task<AutoCalOutcome?> RunAsync(EngineHost host, Settings s, IProgress<string> progress, CancellationToken ct) =>
        Task.Run(() => Run(host, s.Clone(), progress, ct), ct);

    private static AutoCalOutcome? Run(EngineHost host, Settings s, IProgress<string> progress, CancellationToken ct)
    {
        var log = new StringBuilder();
        void Say(string m) { progress.Report(m); log.AppendLine(m); }

        Say(Loc.T("Ac_SwitchToDcs"));
        var focus = Stopwatch.StartNew();
        var waitStart = Stopwatch.StartNew();
        while (true)
        {
            ct.ThrowIfCancellationRequested();
            if (waitStart.Elapsed.TotalSeconds > 90) { Say(Loc.T("Ac_NoFocus")); return null; }
            if (host.Status.Target == TargetKind.None) focus.Restart();
            else if (focus.Elapsed.TotalSeconds > 1.2) break;
            Thread.Sleep(50);
        }

        var target = host.Status.Target;
        double gameFov = host.Status.GameFov;
        double b = s.PitchOffset; // модельный pitch, которому соответствует 0 на выходе
        using var cap = new ScreenCapture();

        try
        {
            host.SetOsd(Loc.F("Ac_Osd", KeyNames.Name(s.ToggleKey)));
            host.SetExternalPose(0, b);
            Wait(host, 1500, ct);
            // Подсказка поверх игры попала бы в снимки как «неподвижная деталь» — убираем.
            host.SetOsd(null);
            Native.MessageBeep(0);
            var rect = host.Status.Rect;
            if (rect.IsEmpty) { Say(Loc.T("Ac_NoWindow")); return null; }
            int half = Math.Clamp(rect.Height / 60, 10, 24);

            double down = Math.Min(40, b + s.PitchDownLimit - 3);
            double tilt = Math.Min(30, down);
            double up = Math.Min(20, s.PitchUpLimit - b - 3);
            double yawMax = Math.Min(45, s.YawLimit - 3);

            var all = new List<IReadOnlyList<CalSample>>();
            List<IReadOnlyList<CalSample>> Run1(string what, double y0, double p0, double dy, double dp, double extent, double dr = 0)
            {
                Say(what);
                host.SetExternalPose(y0, p0);
                Wait(host, 600, ct);
                var tr = Sweep(host, cap, rect, half, y0, p0, dy, dp, dr, extent, ct, log, what);
                all.AddRange(tr);
                return tr;
            }

            Run1(Loc.T("Ac_SwRight"), 0, b, 1, 0, Math.Min(35, yawMax));
            Run1(Loc.T("Ac_SwDown"), 0, b, 0, -1, down);
            Run1(Loc.T("Ac_SwDownRight"), 0, b - tilt, 1, 0, yawMax);
            Run1(Loc.T("Ac_SwDownLeft"), 0, b - tilt, -1, 0, yawMax);
            if (up > 5) Run1(Loc.T("Ac_SwUp"), 0, b, 0, 1, up);
            Run1(Loc.T("Ac_SwRoll"), 0, b, 0, 0, 10, dr: 1);
            host.SetExternalPose(0, b);
            Wait(host, 400, ct);
            Native.MessageBeep(0x40);

            Say(Loc.T("Ac_Compute"));
            DumpTracks(all, rect, b, s);
            // Начальное приближение: FOV из игры (или ручной) и текущие настройки — после
            // настройки opentrack 1:1 они близки к истине; решатель перебирает окрестность.
            double fovNow = target == TargetKind.Simulator ? host.Status.Fov : (double.IsNaN(gameFov) ? s.ManualFov : gameFov);
            double fGuess = target == TargetKind.Simulator ? ViewMath.FocalFromFov(rect.Width, fovNow) : s.Focal(rect, fovNow);
            log.AppendLine($"guess: f={fGuess:F0} (FOV {fovNow:F1}), p0={b:F1}");
            var eye = new Vec3(0, s.EyeUp, s.EyeForward);
            var r = ParallaxSolver.Solve(all, b, eye, fGuess, 1.0, b);
            log.AppendLine($"result: f={r.Focal:F1} cY={r.YawFactor:F4} cP={r.PitchFactor:F4} p0={r.Pitch0:F2} " +
                           $"rms={r.RmsPx:F2} (без параллакса {r.RmsNoParallaxPx:F2}) tracks={r.Tracks} points={r.Points} depth={r.Depth.Count}");
            for (int i = 0; i < r.TrackW.Count; i++)
                log.AppendLine($"  track {i}: w={r.TrackW[i]:F2} ({(r.TrackW[i] > 0.05 ? (1 / r.TrackW[i]).ToString("F2") + " м" : "далеко")}) rms={r.TrackRms[i]:F2}");
            var roll = r.Focal > 0 ? ParallaxSolver.SolveRoll(all, r, b, eye) : (0, double.NaN, 0, false);
            log.AppendLine($"roll: factor={roll.Item1:F4} rms={roll.Item2:F2} tracks={roll.Item3} ok={roll.Item4}");
            return new AutoCalOutcome(r, roll, gameFov, rect, target, log.ToString());
        }
        finally
        {
            host.ClearExternalPose();
        }
    }

    /// <summary>Сырые треки — в файл рядом с программой (для разбора, если калибровка не сошлась).</summary>
    private static void DumpTracks(List<IReadOnlyList<CalSample>> all, ScreenRect rect, double pitchRef, Settings s)
    {
        try
        {
            var sb = new StringBuilder();
            sb.AppendLine(FormattableString.Invariant($"rect {rect.Width} {rect.Height} pitchRef {pitchRef} eye {s.EyeForward} {s.EyeUp}"));
            for (int i = 0; i < all.Count; i++)
                foreach (var c in all[i])
                    sb.AppendLine(FormattableString.Invariant($"{i} {c.YawM:F3} {c.PitchM:F3} {c.U:F2} {c.V:F2} {c.RollM:F3}"));
            File.WriteAllText(Path.Combine(App.BaseDir, "autocal_tracks.txt"), sb.ToString());
        }
        catch { /* не критично */ }
    }

    private static List<IReadOnlyList<CalMark>> ToMarks(List<IReadOnlyList<CalSample>> tracks, bool yaw) =>
        tracks.Where(t => t.Count > 0)
            .Select(t => (IReadOnlyList<CalMark>)t.Select(s => new CalMark(
                yaw ? s.YawM - t[0].YawM : s.PitchM - t[0].PitchM, s.U, s.V)).ToList())
            .ToList();

    private static void Wait(EngineHost host, int ms, CancellationToken ct)
    {
        var sw = Stopwatch.StartNew();
        while (sw.ElapsedMilliseconds < ms)
        {
            ct.ThrowIfCancellationRequested();
            if (host.TakeExternalCancel()) throw new OperationCanceledException(Loc.T("Ac_CancelKey"));
            if (host.Status.Target == TargetKind.None) throw new OperationCanceledException(Loc.T("Ac_LostFocus"));
            Thread.Sleep(10);
        }
    }

    private sealed class Track
    {
        public required float[] Template;
        public double X, Y, PrevX, PrevY;
        public bool Alive = true;
        public int Steps;
        public double LastStep = 1;
        public readonly List<CalSample> Samples = new();
    }

    /// <summary>
    /// Пошаговый поворот из (y0, p0) в направлении (dy, dp) на <paramref name="extent"/> градусов
    /// с отслеживанием деталей. dy, dp — ±1 или 0.
    /// </summary>
    private static List<IReadOnlyList<CalSample>> Sweep(EngineHost host, ScreenCapture cap, ScreenRect rect, int half,
        double y0, double p0, double dy, double dp, double dr, double extent, CancellationToken ct, StringBuilder log, string name)
    {
        int w = rect.Width, h = rect.Height;
        var img0 = cap.Capture(rect);

        // Детали смещаются против поворота: вправо → влево, вниз → вверх. Берём их с той стороны,
        // откуда они пойдут через весь экран.
        double ex = -Math.Sign(dy), ey = Math.Sign(dp);   // ожидаемое направление сдвига на картинке (y вниз)
        int xa = (int)(w * (ex < 0 ? 0.45 : ex > 0 ? 0.10 : 0.12)), xb = (int)(w * (ex < 0 ? 0.90 : ex > 0 ? 0.55 : 0.88));
        int ya = (int)(h * (ey < 0 ? 0.45 : ey > 0 ? 0.10 : 0.15)), yb = (int)(h * (ey < 0 ? 0.90 : ey > 0 ? 0.55 : 0.88));
        var feats = ImageTracker.PickFeatures(img0, xa, ya, xb, yb, half, 10, half * 3);

        var tracks = feats.Select(f => new Track
        {
            Template = ImageTracker.Template(img0, f.X, f.Y, half),
            X = f.X, Y = f.Y, PrevX = f.X, PrevY = f.Y,
        }).ToList();
        foreach (var t in tracks)
            t.Samples.Add(new CalSample(y0, p0, t.X - w / 2.0, h / 2.0 - t.Y, 0));

        double delta = 0, step = 1.0;
        while (tracks.Count(t => t.Alive) >= 2)
        {
            double next = delta + step;
            if (next > extent) break;
            delta = next;
            double ym = y0 + dy * delta, pm = p0 + dp * delta, rm = dr * delta;
            host.SetExternalPose(ym, pm, rm);
            Wait(host, SettleMs, ct);
            var img = cap.Capture(rect);

            foreach (var t in tracks.Where(t => t.Alive))
            {
                bool first = t.Steps == 0;
                double k = step / Math.Max(1e-9, t.LastStep);
                double vx = t.X - t.PrevX, vy = t.Y - t.PrevY;
                int px, py, rx, ry;
                if (first)
                {
                    rx = dy != 0 ? w / 5 : 40;
                    ry = dp != 0 ? h / 5 : 40;
                    px = (int)Math.Round(t.X + ex * rx / 2.0);
                    py = (int)Math.Round(t.Y + ey * ry / 2.0);
                }
                else
                {
                    px = (int)Math.Round(t.X + vx * k);
                    py = (int)Math.Round(t.Y + vy * k);
                    rx = (int)(Math.Abs(vx * k) * 0.6) + 16;
                    ry = (int)(Math.Abs(vy * k) * 0.6) + 16;
                }

                if (!ImageTracker.Match(t.Template, half, img, px, py, rx, ry, out double mx, out double my, out double score)
                    || score < MinScore)
                {
                    t.Alive = false;
                    continue;
                }
                t.PrevX = t.X; t.PrevY = t.Y; t.X = mx; t.Y = my; t.Steps++; t.LastStep = step;
                t.Samples.Add(new CalSample(ym, pm, mx - w / 2.0, h / 2.0 - my, rm));

                if (mx < half * 3 || mx > w - half * 3 || my < half * 3 || my > h - half * 3)
                    t.Alive = false;
            }

            // Шаг — чтобы детали сдвигались примерно на 40 пикселей.
            var moving = tracks.Where(t => t.Alive && t.Steps > 0).ToList();
            if (moving.Count > 0)
            {
                double pxPerDeg = moving.Average(t => Math.Sqrt(Math.Pow(t.X - t.PrevX, 2) + Math.Pow(t.Y - t.PrevY, 2))) / step;
                if (pxPerDeg > 1) step = Math.Clamp(40.0 / pxPerDeg, 0.5, dr != 0 ? 1.5 : 4.0);
            }
        }

        log.AppendLine($"{name} дошли до {delta:F1}°, деталей {tracks.Count}, точек: {string.Join(", ", tracks.Select(t => t.Samples.Count))}");
        return tracks.Select(t => (IReadOnlyList<CalSample>)t.Samples).ToList();
    }
}
