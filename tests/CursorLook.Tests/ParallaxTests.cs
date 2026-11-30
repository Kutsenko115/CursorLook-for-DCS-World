using CursorLook.Core;

namespace CursorLook.Tests;

public class ParallaxTests
{
    private static readonly Vec3 Eye = new(0, 0.10, 0.05); // F/A-18C: EyePoint {0.05, 0.10, 0}
    private static readonly ScreenRect Screen = new(0, 0, 1920, 1080);

    // ---------------- движок ----------------

    [Fact]
    public void Engine_NearPoint_CursorStaysOnItWhileLookingDown()
    {
        double f = ViewMath.FocalFromFov(1920, 70);
        double D = 0.7, w = 1 / D;
        var p = DynParams.Default with { K = 4, KPitch = 4, MaxSpeed = 2000, Eye = Eye, Depth = DepthMap.Constant(w) };
        var e = new LookEngine();
        var cur = new FakeCursor(960 + 300, 540 + 450); // точка внизу экрана — смотрим вниз
        // Настоящая точка кабины (метры, от центра вращения головы).
        var eye0 = ViewMath.CamToWorld(Eye, 0, 0);
        var dir0 = ViewMath.CamToWorld(ViewMath.Unproject(300, -450, f), 0, 0);
        var P = eye0 + D * dir0;

        double tol = Math.Atan(1.5 / f) / ViewMath.Deg;
        for (int i = 0; i < 3000; i++)
        {
            e.Step(cur, 0.002, Screen, f, p, StepKind.Follow);
            var eyeNow = ViewMath.CamToWorld(Eye, e.Yaw, e.Pitch);
            var toP = (P - eyeNow).Normalized();
            var ray = ViewMath.CamToWorld(ViewMath.Unproject(cur.X - 960, 540 - cur.Y, f), e.Yaw, e.Pitch);
            double err = Math.Acos(Math.Clamp(Vec3.Dot(toP, ray), -1, 1)) / ViewMath.Deg;
            Assert.True(err < tol, $"tick {i}: cursor left the cockpit point by {err:F3}° (pitch {e.Pitch:F1})");
        }
        Assert.True(e.Pitch < -12, $"camera should look down, pitch {e.Pitch}");
        Assert.InRange(cur.X - 960, -1, 1);
        Assert.InRange(cur.Y - 540, -1, 1);
    }

    [Fact]
    public void AnglesToCenter_PutsPointInCenterFromShiftedEye()
    {
        double w = 1 / 0.6;
        var pt = ViewMath.PointOnRay(ViewMath.AnglesToDir(20, -40), w, Eye, 0, 0);
        var (y, p) = ViewMath.AnglesToCenter(pt, w, Eye);
        var q = ViewMath.PointToCam(pt, w, Eye, y, p);
        Assert.InRange(q.X / q.Z, -1e-7, 1e-7);
        Assert.InRange(q.Y / q.Z, -1e-7, 1e-7);
    }

    [Fact]
    public void DepthMap_InterpolatesAndFadesToInfinity()
    {
        var m = new DepthMap(new[] { new DepthSample(0, -40, 1.5), new DepthSample(10, -40, 1.5), new DepthSample(0, 10, 0) });
        Assert.InRange(m.Lookup(ViewMath.AnglesToDir(5, -40)), 1.3, 1.5);
        Assert.InRange(m.Lookup(ViewMath.AnglesToDir(0, 10)), 0, 0.01);
        Assert.InRange(m.Lookup(ViewMath.AnglesToDir(120, 0)), 0, 1e-9);
    }

    // ---------------- решатель ----------------

    private sealed record Feature(double U, double V, double D);

    /// <summary>Отметки деталей при повороте «игровой» камеры с глазом на шее.</summary>
    private static List<IReadOnlyList<CalSample>> Sweep(double f, double cY, double cP, double p0, double pitchRef,
        (double Yaw, double Pitch) start, (double Yaw, double Pitch) step, int steps, Feature[] feats, Random rnd)
    {
        (double, double) Real(double ym, double pm) => (cY * ym, p0 + cP * (pm - pitchRef));
        var (ry0, rp0) = Real(start.Yaw, start.Pitch);
        var tracks = new List<IReadOnlyList<CalSample>>();
        foreach (var ft in feats)
        {
            var dir = ViewMath.CamToWorld(ViewMath.Unproject(ft.U, ft.V, f), ry0, rp0);
            bool far = double.IsInfinity(ft.D);
            var P = far ? dir : ViewMath.CamToWorld(Eye, ry0, rp0) + ft.D * dir;
            var t = new List<CalSample>();
            for (int k = 0; k <= steps; k++)
            {
                double ym = start.Yaw + step.Yaw * k, pm = start.Pitch + step.Pitch * k;
                var (ry, rp) = Real(ym, pm);
                var q = far ? ViewMath.WorldToCam(P, ry, rp) : ViewMath.WorldToCam(P - ViewMath.CamToWorld(Eye, ry, rp), ry, rp);
                if (!ViewMath.Project(q, f, out double u, out double v) || Math.Abs(u) > 900 || Math.Abs(v) > 500) break;
                t.Add(new CalSample(ym, pm, Math.Round(u + (rnd.NextDouble() - 0.5) * 0.6), Math.Round(v + (rnd.NextDouble() - 0.5) * 0.6)));
            }
            tracks.Add(t);
        }
        return tracks;
    }

    [Fact]
    public void Solver_RecoversGeometryAndDepths()
    {
        double f = 1186, cY = 1.9, cP = 0.85, p0 = -15.7, pitchRef = 0;
        var rnd = new Random(5);
        var far = double.PositiveInfinity;
        var tracks = new List<IReadOnlyList<CalSample>>();
        // Поворот вправо: детали справа, часть — горизонт (далеко), часть — приборы (близко).
        tracks.AddRange(Sweep(f, cY, cP, p0, pitchRef, (0, 0), (1.0, 0), 18,
            new[] { new Feature(400, 300, far), new Feature(600, 100, far), new Feature(500, -250, 0.75), new Feature(300, -400, 0.65) }, rnd));
        // Взгляд вниз: детали внизу экрана — приборная панель.
        tracks.AddRange(Sweep(f, cY, cP, p0, pitchRef, (0, 0), (0, -2.0), 20,
            new[] { new Feature(-300, -350, 0.7), new Feature(200, -450, 0.6), new Feature(0, -200, 0.8), new Feature(-500, 200, far) }, rnd));
        // Поворот вправо, глядя вниз: боковой пульт.
        tracks.AddRange(Sweep(f, cY, cP, p0, pitchRef, (0, -30), (1.0, 0), 25,
            new[] { new Feature(500, -200, 0.55), new Feature(700, -400, 0.5), new Feature(300, 100, 0.7) }, rnd));

        var r = ParallaxSolver.Solve(tracks, pitchRef, Eye, 1000, 1.5, 0);
        Assert.True(r.Ok, $"rms {r.RmsPx:F2}, без параллакса {r.RmsNoParallaxPx:F2}");
        Assert.True(r.RmsNoParallaxPx > 3 * r.RmsPx, $"parallax should matter: {r.RmsNoParallaxPx:F2} vs {r.RmsPx:F2}");
        Assert.InRange(r.Focal / f, 0.98, 1.02);
        Assert.InRange(r.YawFactor / cY, 0.98, 1.02);
        Assert.InRange(r.PitchFactor / cP, 0.98, 1.02);
        Assert.InRange(r.Pitch0, p0 - 1, p0 + 1);
        // Глубины: далёкие ≈ 0, приборы ≈ 1/D.
        Assert.InRange(r.TrackW[0], 0, 0.15);
        Assert.InRange(r.TrackW[2], 1 / 0.75 - 0.2, 1 / 0.75 + 0.2);
        Assert.InRange(r.TrackW[4], 1 / 0.7 - 0.2, 1 / 0.7 + 0.2);
        Assert.InRange(r.TrackW[8], 1 / 0.55 - 0.25, 1 / 0.55 + 0.25);
        Assert.NotEmpty(r.Depth);
    }
}
