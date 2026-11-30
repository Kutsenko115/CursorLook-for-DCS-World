namespace CursorLook.Core;

/// <summary>Отметка детали при автокалибровке: модельные углы камеры и где деталь на экране (от центра, v вверх).</summary>
public readonly record struct CalSample(double YawM, double PitchM, double U, double V, double RollM = 0);

public sealed record ParallaxResult(
    double Focal, double YawFactor, double PitchFactor, double Pitch0,
    double RmsPx, double RmsNoParallaxPx, int Points, int Tracks, bool Ok,
    IReadOnlyList<double> TrackW, IReadOnlyList<double> TrackRms, IReadOnlyList<DepthSample> Depth);

/// <summary>
/// Автокалибровка с учётом того, что DCS вращает голову вокруг «шеи» (глаз смещён на eye).
/// Реальная поза камеры: yaw = cY·yawM, pitch = p0 + cP·(pitchM − pitchRef).
/// Неизвестные: f, cY, cP, p0 и для каждой детали обратное расстояние w = 1/D.
/// Близкие детали (приборы) при повороте смещаются сильнее далёких — по этому и находится w.
/// </summary>
public static class ParallaxSolver
{
    private const double MaxW = 3.0;       // ближе 33 см деталей в кабине не бывает
    private const double WPrior = 2.0;     // слабое предпочтение «далеко», когда данных мало (пикс²)

    private readonly record struct Pose(double Yaw, double Pitch, double Roll);

    private static Pose Real(CalSample s, double cY, double cP, double p0, double pitchRef, double cR = 0) =>
        new(cY * s.YawM, p0 + cP * (s.PitchM - pitchRef), cR * s.RollM);

    public static double TrackCost(IReadOnlyList<CalSample> t, double f, double cY, double cP, double p0,
        double pitchRef, Vec3 eye, double w, double cR = 0)
    {
        var s0 = t[0];
        var r0 = Real(s0, cY, cP, p0, pitchRef, cR);
        var d0 = ViewMath.CamToWorld(ViewMath.Unproject(s0.U, s0.V, f), r0.Yaw, r0.Pitch, r0.Roll);
        var pt = ViewMath.PointOnRay(d0, w, eye, r0.Yaw, r0.Pitch, r0.Roll);
        double sum = 0;
        for (int i = 1; i < t.Count; i++)
        {
            var s = t[i];
            var r = Real(s, cY, cP, p0, pitchRef, cR);
            var q = ViewMath.PointToCam(pt, w, eye, r.Yaw, r.Pitch, r.Roll);
            if (!ViewMath.Project(q, f, out double u, out double v))
                return 1e12;
            sum += (u - s.U) * (u - s.U) + (v - s.V) * (v - s.V);
        }
        return sum;
    }

    /// <summary>Лучшее w для одной детали (золотое сечение на [0, MaxW]).</summary>
    public static (double W, double Cost) BestW(IReadOnlyList<CalSample> t, double f, double cY, double cP, double p0,
        double pitchRef, Vec3 eye, double cR = 0)
    {
        double C(double w) => TrackCost(t, f, cY, cP, p0, pitchRef, eye, w, cR) + WPrior * w * w;
        double a = 0, b = MaxW;
        const double g = 0.6180339887498949;
        double x1 = b - g * (b - a), x2 = a + g * (b - a);
        double f1 = C(x1), f2 = C(x2);
        for (int i = 0; i < 26; i++)
        {
            if (f1 < f2) { b = x2; x2 = x1; f2 = f1; x1 = b - g * (b - a); f1 = C(x1); }
            else { a = x1; x1 = x2; f1 = f2; x2 = a + g * (b - a); f2 = C(x2); }
        }
        double wBest = (a + b) / 2, cBest = C(wBest);
        double c0 = C(0);
        return c0 <= cBest ? (0, c0) : (wBest, cBest);
    }

    /// <summary>
    /// Множитель крена: во сколько раз (и в какую сторону) реальный крен камеры в игре больше заказанного.
    /// Остальная геометрия уже известна; расстояние до каждой детали подбирается заново.
    /// </summary>
    public static (double Factor, double RmsPx, int Tracks, bool Ok) SolveRoll(
        IReadOnlyList<IReadOnlyList<CalSample>> tracks, ParallaxResult geo, double pitchRef, Vec3 eye)
    {
        var ts = tracks.Where(t => t.Count >= 3 && !IsStatic(t) && t.Any(s => s.RollM != 0)).ToList();
        if (ts.Count < 3 || geo.Focal <= 0) return (0, double.NaN, ts.Count, false);
        int points = ts.Sum(t => t.Count - 1);

        double Cost(double cR)
        {
            var costs = new double[ts.Count];
            Parallel.For(0, ts.Count, i =>
                costs[i] = Math.Min(BestW(ts[i], geo.Focal, geo.YawFactor, geo.PitchFactor, geo.Pitch0, pitchRef, eye, cR).Cost,
                    (ts[i].Count - 1) * 64.0));
            return costs.Sum();
        }

        double best = 0, bestCost = Cost(0);
        for (double c = -3; c <= 3.0001; c += 0.05)
        {
            if (Math.Abs(c) < 0.15) continue;
            double e = Cost(c);
            if (e < bestCost) { bestCost = e; best = c; }
        }
        double a = best - 0.05, b = best + 0.05;
        for (int i = 0; i < 30; i++)
        {
            double m1 = a + (b - a) / 3, m2 = b - (b - a) / 3;
            if (Cost(m1) < Cost(m2)) b = m2; else a = m1;
        }
        best = (a + b) / 2;
        double rms = Math.Sqrt(Cost(best) / points);
        // Если крен в игре не работает (кривая Roll в opentrack пустая), лучшим будет «0» — это провал.
        bool ok = Math.Abs(best) >= 0.15 && rms < 2.5 && rms < 0.5 * Math.Sqrt(Cost(0) / points);
        return (best, rms, ts.Count, ok);
    }

    private static bool OutOfBounds(double f, double cY, double cP, double p0) =>
        f < 150 || f > 20000 || Math.Abs(cY) < 0.2 || Math.Abs(cY) > 5 || Math.Abs(cP) < 0.2 || Math.Abs(cP) > 5 || Math.Abs(p0) > 60;

    /// <summary>Деталь, которая почти не двигалась (надписи интерфейса поверх игры, счётчик FPS и т. п.).</summary>
    private static bool IsStatic(IReadOnlyList<CalSample> t) =>
        t.Max(s => Math.Abs(s.U - t[0].U) + Math.Abs(s.V - t[0].V)) < 12;

    /// <param name="tracks">Треки деталей (первая отметка — исходная поза трека).</param>
    /// <param name="pitchRef">Модельный pitch, которому соответствует 0 на выходе.</param>
    /// <param name="eye">Смещение глаза от центра вращения головы.</param>
    /// <param name="focalGuess">Начальное приближение f (например, по FOV из игры).</param>
    /// <param name="factorGuess">Начальное приближение множителя углов.</param>
    /// <param name="pitch0Guess">Начальное приближение реального наклона при нулевом выходе.</param>
    public static ParallaxResult Solve(IReadOnlyList<IReadOnlyList<CalSample>> tracks, double pitchRef, Vec3 eye,
        double focalGuess, double factorGuess = 1, double pitch0Guess = 0)
    {
        // Проходы с креном здесь не участвуют — крен калибруется отдельно (SolveRoll).
        var ts = tracks.Where(t => t.Count >= 3 && !IsStatic(t) && t.All(s => s.RollM == 0)).ToList();
        int points = ts.Sum(t => t.Count - 1);
        var empty = new ParallaxResult(0, 0, 0, 0, double.NaN, double.NaN, points, ts.Count, false,
            Array.Empty<double>(), Array.Empty<double>(), Array.Empty<DepthSample>());
        if (ts.Count < 4 || points < 15 || focalGuess <= 0)
            return empty;

        // Усечённая сумма: трек с ошибкой больше cap пикс (сбой слежения) не тянет решение на себя.
        double Trunc(double cost, int n, double cap) => Math.Min(cost, (n - 1) * cap * cap);

        double Flat(double[] x, double cap)
        {
            double f = Math.Exp(x[0]);
            if (OutOfBounds(f, x[1], x[2], x[3])) return 1e15;
            double s = 0;
            foreach (var t in ts) s += Trunc(TrackCost(t, f, x[1], x[2], x[3], pitchRef, eye, 0), t.Count, cap);
            return s;
        }

        double Full(double[] x, List<IReadOnlyList<CalSample>> set, double cap)
        {
            double f = Math.Exp(x[0]);
            if (OutOfBounds(f, x[1], x[2], x[3])) return 1e15;
            // Детали независимы при фиксированных общих параметрах — считаем параллельно.
            var costs = new double[set.Count];
            Parallel.For(0, set.Count, i =>
                costs[i] = Trunc(BestW(set[i], f, x[1], x[2], x[3], pitchRef, eye).Cost, set[i].Count, cap));
            return costs.Sum();
        }

        // 1. Грубый перебор без параллакса вокруг начального приближения.
        double[] best = { Math.Log(focalGuess), factorGuess, factorGuess, pitch0Guess };
        double bestCost = Flat(best, 25);
        foreach (double fs in new[] { 0.6, 0.75, 0.9, 1.0, 1.1, 1.25, 1.5 })
            foreach (double cs in new[] { 0.5, 0.7, 0.85, 1.0, 1.15, 1.4, 2.0 })
                foreach (double sgn in new[] { 1.0, -1.0 })
                    foreach (double pp in new[] { pitch0Guess, pitch0Guess - 15, pitch0Guess + 15 })
                    {
                        var x = new[] { Math.Log(focalGuess * fs), factorGuess * cs, sgn * factorGuess * cs, pp };
                        double c = Flat(x, 25);
                        if (c < bestCost) { bestCost = c; best = x; }
                    }
        var (xf, ef) = CalibrationSolver.NelderMeadN(x => Flat(x, 25), best, new[] { 0.05, 0.05, 0.05, 2.0 });
        double rmsFlat = Math.Sqrt(ts.Sum(t => TrackCost(t, Math.Exp(xf[0]), xf[1], xf[2], xf[3], pitchRef, eye, 0)) / points);

        // 2. С параллаксом (своё w у каждой детали), усечённо.
        var (xb, _) = CalibrationSolver.NelderMeadN(x => Full(x, ts, 15), xf, new[] { 0.03, 0.03, 0.03, 1.5 }, 1200);

        // 3. Отбросить сбойные треки и уточнить по оставшимся.
        var rms0 = ts.Select(t => Math.Sqrt(BestW(t, Math.Exp(xb[0]), xb[1], xb[2], xb[3], pitchRef, eye).Cost / (t.Count - 1))).ToList();
        double median = rms0.OrderBy(v => v).ElementAt(rms0.Count / 2);
        double limit = Math.Max(3.0, 3 * median);
        var good = ts.Where((t, i) => rms0[i] <= limit).ToList();
        if (good.Count >= 4)
        {
            (xb, _) = CalibrationSolver.NelderMeadN(x => Full(x, good, 8), xb, new[] { 0.01, 0.01, 0.01, 0.5 }, 1200);
            (xb, _) = CalibrationSolver.NelderMeadN(x => Full(x, good, 8), xb, new[] { 0.003, 0.003, 0.003, 0.15 }, 800);
        }

        double fB = Math.Exp(xb[0]), cY = xb[1], cP = xb[2], p0 = xb[3];
        var trackW = new List<double>();
        var trackRms = new List<double>();
        var depth = new List<DepthSample>();
        double goodCost = 0;
        int goodPoints = 0;
        foreach (var t in tracks)
        {
            if (!ts.Contains(t)) { trackW.Add(double.NaN); trackRms.Add(double.NaN); continue; }
            var (w, _) = BestW(t, fB, cY, cP, p0, pitchRef, eye);
            double c = TrackCost(t, fB, cY, cP, p0, pitchRef, eye, w);
            double rms = Math.Sqrt(c / (t.Count - 1));
            trackW.Add(w);
            trackRms.Add(rms);
            if (!good.Contains(t)) continue;
            goodCost += c;
            goodPoints += t.Count - 1;

            // В карту глубины — только уверенно отслеженные детали с заметным поворотом.
            var s0 = t[0];
            var r0 = Real(s0, cY, cP, p0, pitchRef);
            var rl = Real(t[^1], cY, cP, p0, pitchRef);
            double travel = Math.Abs(ViewMath.Wrap180(rl.Yaw - r0.Yaw)) + Math.Abs(rl.Pitch - r0.Pitch);
            if (t.Count >= 4 && rms < 2.5 && travel >= 6)
            {
                var d0 = ViewMath.CamToWorld(ViewMath.Unproject(s0.U, s0.V, fB), r0.Yaw, r0.Pitch);
                var (dy, dp) = ViewMath.DirToAngles(d0);
                depth.Add(new DepthSample(dy, dp, w));
            }
        }
        double rmsGood = goodPoints > 0 ? Math.Sqrt(goodCost / goodPoints) : double.NaN;
        bool ok = good.Count >= 4 && rmsGood < 2.5 && good.Count >= ts.Count / 2 && !OutOfBounds(fB, cY, cP, p0);
        return new ParallaxResult(fB, cY, cP, p0, rmsGood, rmsFlat, goodPoints, good.Count, ok, trackW, trackRms, depth);
    }
}
