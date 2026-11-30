using CursorLook.Core;

namespace CursorLook.Tests;

/// <summary>Курсор-подделка: целые пиксели, считает записи, умеет «двигать мышь» при чтении.</summary>
internal sealed class FakeCursor : ICursor
{
    public int X, Y;
    public int Sets;
    public int Gets;
    /// <summary>Вызывается при каждом Get до возврата значения: (номер Get) → движение мыши.</summary>
    public Func<int, (int dx, int dy)>? UserMotion;
    public int UserTotalX, UserTotalY;

    public FakeCursor(int x, int y) { X = x; Y = y; }

    public (int X, int Y) Get()
    {
        Gets++;
        if (UserMotion != null)
        {
            var (dx, dy) = UserMotion(Gets);
            X += dx; Y += dy;
            UserTotalX += dx; UserTotalY += dy;
        }
        return (X, Y);
    }

    public void Set(int x, int y) { X = x; Y = y; Sets++; }
}

public class EngineTests
{
    private static readonly ScreenRect Screen = new(0, 0, 1920, 1080);
    private const double Fov = 63;
    private static double F => ViewMath.FocalFromFov(1920, Fov);

    private static DynParams Params(double k = 4, double tau = 0) =>
        DynParams.Default with { K = k, KPitch = k, Tau = tau, MaxSpeed = 2000 };

    /// <summary>Направление в системе кабины точки под курсором (целый пиксель + остаток игнорируется).</summary>
    private static Vec3 WorldDirAt(LookEngine e, double px, double py, double f) =>
        ViewMath.CamToWorld(ViewMath.Unproject(px - Screen.CenterX, Screen.CenterY - py, f), e.Yaw, e.Pitch);

    private static double AngleDeg(Vec3 a, Vec3 b) =>
        Math.Acos(Math.Clamp(Vec3.Dot(a.Normalized(), b.Normalized()), -1, 1)) / ViewMath.Deg;

    // 1
    [Fact]
    public void ProjectUnproject_RoundTrip()
    {
        var rnd = new Random(1);
        for (int i = 0; i < 2000; i++)
        {
            double fov = 20 + rnd.NextDouble() * 120;
            double f = ViewMath.FocalFromFov(1920, fov);
            double u = (rnd.NextDouble() - 0.5) * 1920, v = (rnd.NextDouble() - 0.5) * 1080;
            double yaw = (rnd.NextDouble() - 0.5) * 300, pitch = (rnd.NextDouble() - 0.5) * 160;
            var w = ViewMath.CamToWorld(ViewMath.Unproject(u, v, f), yaw, pitch);
            Assert.True(ViewMath.Project(ViewMath.WorldToCam(w, yaw, pitch), f, out double u2, out double v2));
            Assert.Equal(u, u2, 6);
            Assert.Equal(v, v2, 6);
        }
    }

    [Fact]
    public void DirToAngles_CentersPoint()
    {
        var rnd = new Random(2);
        for (int i = 0; i < 500; i++)
        {
            var d = new Vec3(rnd.NextDouble() - 0.5, rnd.NextDouble() - 0.5, rnd.NextDouble() + 0.1);
            var (y, p) = ViewMath.DirToAngles(d);
            var c = ViewMath.WorldToCam(d.Normalized(), y, p);
            Assert.Equal(0, c.X, 9);
            Assert.Equal(0, c.Y, 9);
            Assert.True(c.Z > 0.999999);
        }
    }

    // 2
    [Fact]
    public void MouseStill_CursorStaysOnWorldPoint()
    {
        var e = new LookEngine();
        var cur = new FakeCursor(960 + 600, 540 + 300);
        var p = Params();
        var start = WorldDirAt(e, cur.X, cur.Y, F);
        double maxIntDrift = 0;
        for (int i = 0; i < 2500; i++) // 5 с при 500 Гц
        {
            e.Step(cur, 0.002, Screen, F, p, StepKind.Follow);
            var now = WorldDirAt(e, cur.X, cur.Y, F);
            maxIntDrift = Math.Max(maxIntDrift, AngleDeg(start, now));
        }
        // Целый пиксель отличается от истинной точки максимум на половину пикселя по осям.
        double halfPixelDeg = Math.Atan(0.75 / F) / ViewMath.Deg;
        Assert.True(maxIntDrift <= halfPixelDeg, $"drift {maxIntDrift:F5}° > {halfPixelDeg:F5}°");
    }

    // 3
    [Fact]
    public void Converges_ToCenter_Monotonically()
    {
        var e = new LookEngine();
        var cur = new FakeCursor(960 + 600, 540 + 300);
        var p = Params();
        var target = WorldDirAt(e, cur.X, cur.Y, F);
        double prev = double.MaxValue;
        for (int i = 0; i < 2500; i++)
        {
            e.Step(cur, 0.002, Screen, F, p, StepKind.Follow);
            double err = AngleDeg(ViewMath.AnglesToDir(e.Yaw, e.Pitch), target);
            // Допуск 1e-5° — точность acos около нуля.
            Assert.True(err <= prev + 1e-5, $"tick {i}: error grew {prev} -> {err}");
            prev = err;
        }
        Assert.InRange(cur.X - 960, -1, 1);
        Assert.InRange(cur.Y - 540, -1, 1);
    }

    // 4
    [Fact]
    public void UserMotion_DuringTick_IsNotLost()
    {
        var e = new LookEngine();
        var cur = new FakeCursor(960 + 400, 540);
        // На каждом втором чтении (перечитывание внутри тика) мышь сдвигается на +3 пикс.
        cur.UserMotion = n => n % 2 == 0 ? (3, 1) : (0, 0);
        var p = Params();

        int engineX = 0, engineY = 0;
        for (int i = 0; i < 200; i++)
        {
            int beforeX = cur.X, beforeY = cur.Y;
            int userBeforeX = cur.UserTotalX, userBeforeY = cur.UserTotalY;
            var r = e.Step(cur, 0.002, Screen, F, p, StepKind.Follow);
            engineX += r.DeltaX; engineY += r.DeltaY;
            // Позиция после тика = до тика + движение мыши + поправка движка.
            Assert.Equal(beforeX + (cur.UserTotalX - userBeforeX) + r.DeltaX, cur.X);
            Assert.Equal(beforeY + (cur.UserTotalY - userBeforeY) + r.DeltaY, cur.Y);
        }
        Assert.True(cur.UserTotalX > 0);
        Assert.Equal(960 + 400 + cur.UserTotalX + engineX, cur.X);
        Assert.Equal(540 + cur.UserTotalY + engineY, cur.Y);
    }

    // 5
    [Fact]
    public void AtYawLimit_CursorDoesNotCreep()
    {
        var e = new LookEngine();
        var p = Params() with { YawMax = 30, YawMin = -30 };
        var cur = new FakeCursor(1900, 540);
        for (int i = 0; i < 3000; i++)
            e.Step(cur, 0.002, Screen, F, p, StepKind.Follow);
        Assert.Equal(30, e.Yaw, 6);
        int x = cur.X, sets = cur.Sets;
        for (int i = 0; i < 1000; i++)
            e.Step(cur, 0.002, Screen, F, p, StepKind.Follow);
        Assert.Equal(x, cur.X);
        Assert.Equal(sets, cur.Sets);
        Assert.Equal(30, e.Yaw, 6);
    }

    // 6
    [Fact]
    public void UnevenDt_SameTrajectory()
    {
        var p = Params(k: 5, tau: 0.03);
        (double yaw, double pitch) Run(Func<int, double> dtAt, double total)
        {
            var e = new LookEngine();
            var cur = new FakeCursor(960 + 500, 540 - 250);
            double t = 0;
            int i = 0;
            while (t < total - 1e-12)
            {
                double dt = Math.Min(dtAt(i++), total - t);
                e.Step(cur, dt, Screen, F, p, StepKind.Follow);
                t += dt;
            }
            return (e.Yaw, e.Pitch);
        }

        var rnd = new Random(3);
        foreach (double total in new[] { 0.1, 0.25, 0.5, 1.0 })
        {
            var a = Run(_ => 0.002, total);
            rnd = new Random(3);
            var b = Run(_ => 0.001 + rnd.NextDouble() * 0.019, total);
            Assert.True(Math.Abs(a.yaw - b.yaw) < 0.15, $"t={total}: yaw {a.yaw} vs {b.yaw}");
            Assert.True(Math.Abs(a.pitch - b.pitch) < 0.15, $"t={total}: pitch {a.pitch} vs {b.pitch}");
        }
    }

    // 7
    [Fact]
    public void AtRest_NoCursorWrites()
    {
        var e = new LookEngine();
        var cur = new FakeCursor(960 + 300, 540 + 100);
        var p = Params(k: 6);
        for (int i = 0; i < 5000; i++)
            e.Step(cur, 0.002, Screen, F, p, StepKind.Follow);
        int sets = cur.Sets;
        for (int i = 0; i < 2000; i++)
            e.Step(cur, 0.002, Screen, F, p, StepKind.Follow);
        Assert.Equal(sets, cur.Sets);
    }

    // 8
    [Fact]
    public void MaxSmoothness_NoOvershoot()
    {
        var s = new Settings { FollowSpeed = 8, Smoothness = 1.0 };
        var p = s.ToDynParams() with { MaxSpeed = 2000 };
        var e = new LookEngine();
        var cur = new FakeCursor(960 + 700, 540 - 350);
        int signU = Math.Sign(cur.X - 960), signV = Math.Sign(540 - cur.Y);
        var target = WorldDirAt(e, cur.X, cur.Y, F);
        var (ty, tp) = ViewMath.DirToAngles(target);
        for (int i = 0; i < 3000; i++)
        {
            e.Step(cur, 0.002, Screen, F, p, StepKind.Follow);
            Assert.True(e.Yaw <= ty + 1e-6, $"yaw overshoot {e.Yaw} > {ty}");
            Assert.True(tp > 0 && e.Pitch <= tp + 1e-6, $"pitch overshoot {e.Pitch} vs {tp}");
            Assert.True(Math.Sign(cur.X - 960) != -signU);
            Assert.True(Math.Sign(540 - cur.Y) != -signV);
        }
    }

    [Fact]
    public void FovChange_CursorStaysOnWorldPoint()
    {
        var e = new LookEngine();
        var cur = new FakeCursor(960 + 400, 540 + 150);
        var p = Params();
        double f = F;
        var start = WorldDirAt(e, cur.X, cur.Y, f);
        // Округление до целого пикселя — и в начальной точке, и в текущей: до ~1.5 пикс в сумме.
        double tol = Math.Atan(1.5 / ViewMath.FocalFromFov(1920, 50)) / ViewMath.Deg;
        for (int i = 0; i < 1500; i++)
        {
            // Плавный зум 63° → 50° → 100° и обратно, как колесом в игре.
            double fov = i < 300 ? 63 - 13.0 * i / 300 : i < 900 ? 50 + 50.0 * (i - 300) / 600 : 100 - 37.0 * (i - 900) / 600;
            f = ViewMath.FocalFromFov(1920, fov);
            e.Step(cur, 0.002, Screen, f, p, StepKind.Follow);
            double err = AngleDeg(start, WorldDirAt(e, cur.X, cur.Y, f));
            Assert.True(err < tol, $"tick {i}: cursor left the world point by {err:F4}°");
        }
    }

    [Fact]
    public void Zoom_WhileCameraStill_ScalesCursorFromCenter()
    {
        var e = new LookEngine();
        var p = Params() with { ZoneFraction = 0.9, ZoneStretch = true }; // камера стоит (курсор в зоне)
        var cur = new FakeCursor(960 + 200, 540 - 100);
        double f1 = ViewMath.FocalFromFov(1920, 80), f2 = ViewMath.FocalFromFov(1920, 40);
        e.Step(cur, 0.002, Screen, f1, p, StepKind.Follow);
        e.Step(cur, 0.002, Screen, f2, p, StepKind.Follow);
        double k = f2 / f1;
        Assert.InRange(cur.X - 960, 200 * k - 1, 200 * k + 1);
        Assert.InRange(540 - cur.Y, 100 * k - 1, 100 * k + 1);
        Assert.Equal(0, e.Yaw, 9);
    }

    [Fact]
    public void DriveTo_DoesNotTouchCursor()
    {
        var e = new LookEngine();
        e.ResetPose(40, -10);
        var cur = new FakeCursor(960, 540);
        for (int i = 0; i < 3000; i++)
            e.Step(cur, 0.002, Screen, F, Params(), StepKind.DriveTo, 0, 0);
        Assert.Equal(0, cur.Sets);
        Assert.Equal(0, e.Yaw, 3);
        Assert.Equal(0, e.Pitch, 3);
    }

    [Fact]
    public void SetPose_WithCompensation_KeepsWorldPoint()
    {
        var e = new LookEngine();
        var cur = new FakeCursor(960 - 300, 540 + 150);
        var start = WorldDirAt(e, cur.X, cur.Y, F);
        for (int i = 0; i <= 1000; i++)
        {
            double a = 10 * Math.Sin(2 * Math.PI * i / 1000.0);
            e.Step(cur, 0.002, Screen, F, Params(), StepKind.SetPose, a, 0, compensate: true);
            Assert.True(AngleDeg(start, WorldDirAt(e, cur.X, cur.Y, F)) < Math.Atan(0.75 / F) / ViewMath.Deg);
        }
    }

    [Fact]
    public void FreeZone_InsideZone_CameraStaysAndCursorUntouched()
    {
        var e = new LookEngine();
        var p = Params() with { ZoneFraction = 0.5, ZoneStretch = true }; // овал 480×270 пикс
        var (zu, _) = FreeZone.Excess(400, 200, Screen, 0.5, true); // (400/480)²+(200/270)² ≈ 1.24 — снаружи
        Assert.NotEqual(0, zu);

        var cur = new FakeCursor(960 + 300, 540 - 150); // (300/480)²+(150/270)² ≈ 0.70 — внутри
        for (int i = 0; i < 1000; i++)
            e.Step(cur, 0.002, Screen, F, p, StepKind.Follow);
        Assert.Equal(0, e.Yaw, 9);
        Assert.Equal(0, e.Pitch, 9);
        Assert.Equal(0, cur.Sets);
    }

    [Theory]
    [InlineData(0.5, true, 900, -400)]
    [InlineData(0.3, false, -700, 300)]
    [InlineData(0.8, true, 950, 0)]
    public void FreeZone_OutsideZone_CursorSettlesOnBoundary(double frac, bool stretch, int du, int dv)
    {
        var e = new LookEngine();
        var p = Params() with { ZoneFraction = frac, ZoneStretch = stretch };
        var cur = new FakeCursor(960 + du, 540 - dv);
        var start = WorldDirAt(e, cur.X, cur.Y, F);
        for (int i = 0; i < 4000; i++)
        {
            e.Step(cur, 0.002, Screen, F, p, StepKind.Follow);
            Assert.True(AngleDeg(start, WorldDirAt(e, cur.X, cur.Y, F)) < Math.Atan(0.75 / F) / ViewMath.Deg);
        }
        var (rx, ry) = FreeZone.Radii(Screen, frac, stretch);
        double u = cur.X - Screen.CenterX, v = Screen.CenterY - cur.Y;
        double rho = Math.Sqrt(u / rx * (u / rx) + v / ry * (v / ry));
        Assert.InRange(rho, 0.99, 1.01);
        // Направление из центра примерно сохранилось (точка кабины идёт по экрану по дуге, не по прямой).
        double angle = Math.Abs(ViewMath.Wrap180((Math.Atan2(v, u) - Math.Atan2(dv, du)) / ViewMath.Deg));
        Assert.True(angle < 6, $"direction changed by {angle:F1}°");
    }

    [Theory]
    [InlineData(80, 0)]     // смотрим вверх до предела
    [InlineData(80, 30)]
    [InlineData(-80, 0)]    // и вниз
    [InlineData(-80, -40)]
    public void AtPitchLimit_CursorBeyondPole_NoSpin(double limit, double yaw0)
    {
        var e = new LookEngine();
        e.ResetPose(yaw0, limit - 5 * Math.Sign(limit));
        var p = Params() with { PitchMax = Math.Abs(limit), PitchMin = -Math.Abs(limit) };
        int sign = Math.Sign(limit);
        var cur = new FakeCursor(960, 540 - sign * 450); // курсор далеко «за полюс»
        double maxYawJump = 0, prevYaw = e.Yaw;
        int prevX = cur.X, prevY = cur.Y, maxCursorJump = 0;
        for (int i = 0; i < 3000; i++)
        {
            // Лёгкие движения мыши вбок — около полюса это раньше разворачивало камеру.
            if (i % 300 == 0) cur.X += (i / 300 % 2 == 0 ? 40 : -40);
            e.Step(cur, 0.002, Screen, F, p, StepKind.Follow);
            maxYawJump = Math.Max(maxYawJump, Math.Abs(ViewMath.Wrap180(e.Yaw - prevYaw)));
            maxCursorJump = Math.Max(maxCursorJump, Math.Abs(cur.Y - prevY));
            prevYaw = e.Yaw; prevX = cur.X; prevY = cur.Y;
        }
        Assert.Equal(limit, e.Pitch, 6);
        Assert.True(maxYawJump < 1.5, $"yaw jumped by {maxYawJump:F2}° in one tick");
        Assert.True(Math.Abs(ViewMath.Wrap180(e.Yaw - yaw0)) < 90, $"camera turned around: yaw {e.Yaw:F1}");
        Assert.True(maxCursorJump < 15, $"cursor jumped {maxCursorJump} px in one tick");
    }

    [Fact]
    public void Smoothness_RespectsDampingBound()
    {
        var s = new Settings { FollowSpeed = 10, Smoothness = 1, VerticalMultiplier = 2 };
        Assert.True(s.EffectiveTau * s.FollowSpeed * s.VerticalMultiplier <= 0.25 + 1e-12);
    }
}
