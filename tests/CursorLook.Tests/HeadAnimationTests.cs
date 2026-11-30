using CursorLook.Core;

namespace CursorLook.Tests;

public class HeadAnimationTests
{
    private static readonly Vec3 Eye = new(0, 0.10, 0.05);
    private static readonly ScreenRect Screen = new(0, 0, 1920, 1080);

    [Fact]
    public void Roll_RoundTrip()
    {
        var rnd = new Random(9);
        for (int i = 0; i < 1000; i++)
        {
            var d = new Vec3(rnd.NextDouble() - 0.5, rnd.NextDouble() - 0.5, rnd.NextDouble() - 0.5);
            double y = rnd.NextDouble() * 300 - 150, p = rnd.NextDouble() * 160 - 80, r = rnd.NextDouble() * 60 - 30;
            var back = ViewMath.WorldToCam(ViewMath.CamToWorld(d, y, p, r), y, p, r);
            Assert.Equal(d.X, back.X, 9);
            Assert.Equal(d.Y, back.Y, 9);
            Assert.Equal(d.Z, back.Z, 9);
        }
        // Крен вправо: «верх» камеры уходит вправо.
        var up = ViewMath.CamToWorld(new Vec3(0, 1, 0), 0, 0, 10);
        Assert.True(up.X > 0.17 && up.X < 0.18);
    }

    [Fact]
    public void Engine_WithAnimations_CursorStaysOnCockpitPoint()
    {
        double f = ViewMath.FocalFromFov(1920, 70), D = 0.65, w = 1 / D;
        var p = DynParams.Default with { K = 4, KPitch = 4, MaxSpeed = 2000, Eye = Eye, Depth = DepthMap.Constant(w) };
        var e = new LookEngine();
        var cur = new FakeCursor(960 + 350, 540 + 380);
        var anim = new HeadAnimator();
        var tel = new FlightTelemetry(true, 0.3, 4.5, -0.4, 120, 1500, 22); // вираж 4.5G, тряска на большом угле атаки

        // Настоящая точка кабины (метры от центра вращения головы) — по первому кадру.
        var dir0 = ViewMath.CamToWorld(ViewMath.Unproject(350, -380, f), 0, 0);
        var P = ViewMath.CamToWorld(Eye, 0, 0) + D * dir0;
        // Допуск 2.5 пикс: округление до пикселя (~0.7) плюс упрощение теста — «глубина» одна
        // во всех направлениях, а глаз при анимациях сдвигается на сантиметры.
        double tol = Math.Atan(2.5 / f) / ViewMath.Deg;
        double maxRoll = 0;
        for (int i = 0; i < 3000; i++)
        {
            var a = anim.Update(0.002, e.Yaw, e.Pitch, tel, 1.5, 1.5, 1.5, 1.5, rollAllowed: true);
            e.Step(cur, 0.002, Screen, f, p, StepKind.Follow, anim: a);
            maxRoll = Math.Max(maxRoll, Math.Abs(e.Roll));
            var eyeNow = ViewMath.CamToWorld(Eye, e.TotalYaw, e.TotalPitch, e.Roll);
            var toP = (P - eyeNow).Normalized();
            var ray = ViewMath.CamToWorld(ViewMath.Unproject(cur.X - 960, 540 - cur.Y, f), e.TotalYaw, e.TotalPitch, e.Roll);
            double err = Math.Acos(Math.Clamp(Vec3.Dot(toP, ray), -1, 1)) / ViewMath.Deg;
            Assert.True(err < tol, $"tick {i}: cursor left the cockpit point by {err:F3}°");
        }
        Assert.True(maxRoll > 1, $"roll animation should be visible, max {maxRoll:F2}°");
    }

    [Fact]
    public void Coast_LeavesCursorAlone_CameraSlowsSmoothly_AnimationsContinue()
    {
        double f = ViewMath.FocalFromFov(1920, 70);
        var p = DynParams.Default with { K = 4, KPitch = 4, MaxSpeed = 2000 };
        var e = new LookEngine();
        var cur = new FakeCursor(960 + 600, 540);
        for (int i = 0; i < 60; i++) e.Step(cur, 0.002, Screen, f, p, StepKind.Follow); // камера разогналась
        double w0 = e.OmegaYaw;
        Assert.True(w0 > 20, $"omega {w0}");

        int sets = cur.Sets;
        double prevYaw = e.Yaw, prevW = w0;
        for (int i = 0; i < 500; i++)
        {
            var a = new HeadOffset(0.3 * Math.Sin(i * 0.05), 0, 0);
            e.Step(cur, 0.002, Screen, f, p, StepKind.Coast, anim: a);
            Assert.True(e.OmegaYaw <= prevW + 1e-9 && e.OmegaYaw >= 0, "speed must only decay");
            Assert.True(e.Yaw >= prevYaw - 1e-12, "no jerk back");
            Assert.Equal(a, e.Anim);
            prevW = e.OmegaYaw;
            prevYaw = e.Yaw;
        }
        Assert.Equal(sets, cur.Sets);                // курсор не трогали
        Assert.True(e.OmegaYaw < 0.01 * w0);         // за секунду скорость погасла
    }

    [Fact]
    public void Animator_DisabledIsZero_AndGPushesHeadDown()
    {
        var a = new HeadAnimator();
        var tel = new FlightTelemetry(true, 0, 5, 0, 150, 2000, 8);
        HeadOffset o = default;
        for (int i = 0; i < 500; i++) o = a.Update(0.002, 30, -10, tel, 0, 0, 0, 0, true);
        Assert.Equal(default, o);

        var b = new HeadAnimator();
        for (int i = 0; i < 1000; i++) o = b.Update(0.002, 0, 0, tel, 0, 0, 1, 0, true);
        Assert.InRange(o.Pitch, -3.1, -2.5); // 5G → голову прижимает вниз (~−2.8°)

        var c = new HeadAnimator();
        for (int i = 0; i < 1000; i++) o = c.Update(0.002, 90, 0, FlightTelemetry.None, 0, 1, 1, 1, rollAllowed: false);
        Assert.Equal(0, o.Roll); // без калибровки крена голова вбок не наклоняется
    }

    [Fact]
    public void SolveRoll_RecoversFactor()
    {
        double f = 1186, cY = 1.0, cP = 0.68, p0 = -15.9, cR = -0.8;
        var geo = new ParallaxResult(f, cY, cP, p0, 0.4, 4, 100, 10, true,
            Array.Empty<double>(), Array.Empty<double>(), Array.Empty<DepthSample>());
        var rnd = new Random(3);
        var tracks = new List<IReadOnlyList<CalSample>>();
        foreach (var (u0, v0, D) in new[] { (600.0, 300.0, 0.0), (-500.0, -350.0, 0.7), (450.0, -400.0, 0.6), (-650.0, 200.0, 0.0), (300.0, 420.0, 0.0) })
        {
            var dir = ViewMath.CamToWorld(ViewMath.Unproject(u0, v0, f), 0, p0);
            var P = D == 0 ? dir : ViewMath.CamToWorld(Eye, 0, p0) + D * dir;
            var t = new List<CalSample>();
            for (int k = 0; k <= 8; k++)
            {
                double rm = k * 1.25, r = cR * rm;
                var q = D == 0 ? ViewMath.WorldToCam(P, 0, p0, r) : ViewMath.WorldToCam(P - ViewMath.CamToWorld(Eye, 0, p0, r), 0, p0, r);
                ViewMath.Project(q, f, out double u, out double v);
                t.Add(new CalSample(0, 0, Math.Round(u + rnd.NextDouble() - 0.5), Math.Round(v + rnd.NextDouble() - 0.5), rm));
            }
            tracks.Add(t);
        }
        var res = ParallaxSolver.SolveRoll(tracks, geo, 0, Eye);
        Assert.True(res.Ok, $"rms {res.RmsPx:F2}");
        Assert.InRange(res.Factor, cR - 0.04, cR + 0.04);
    }
}
