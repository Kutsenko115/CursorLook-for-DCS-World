namespace CursorLook.Core;

public readonly record struct Vec3(double X, double Y, double Z)
{
    public double Length => Math.Sqrt(X * X + Y * Y + Z * Z);

    public Vec3 Normalized()
    {
        double l = Length;
        return l > 0 ? new Vec3(X / l, Y / l, Z / l) : this;
    }

    public static double Dot(Vec3 a, Vec3 b) => a.X * b.X + a.Y * b.Y + a.Z * b.Z;

    public static Vec3 operator +(Vec3 a, Vec3 b) => new(a.X + b.X, a.Y + b.Y, a.Z + b.Z);
    public static Vec3 operator -(Vec3 a, Vec3 b) => new(a.X - b.X, a.Y - b.Y, a.Z - b.Z);
    public static Vec3 operator *(double k, Vec3 a) => new(k * a.X, k * a.Y, k * a.Z);
}

/// <summary>
/// Геометрия камеры. Оси камеры: x вправо, y вверх, z вперёд. Крен всегда 0.
/// Поворот «камера → кабина»: d_w = Ry(yaw) · Rx(pitch) · d_cam.
/// Экран: u вправо, v вверх от центра, в пикселях; f — фокусное расстояние в пикселях.
/// Углы в градусах.
/// </summary>
public static class ViewMath
{
    public const double Deg = Math.PI / 180.0;

    /// <summary>Фокусное расстояние по полю зрения, отнесённому к размеру экрана <paramref name="extentPx"/>.</summary>
    public static double FocalFromFov(double extentPx, double fovDeg)
    {
        fovDeg = Math.Clamp(fovDeg, 1.0, 179.0);
        return (extentPx / 2.0) / Math.Tan(fovDeg * Deg / 2.0);
    }

    public static double FovFromFocal(double extentPx, double focalPx) =>
        2.0 * Math.Atan((extentPx / 2.0) / focalPx) / Deg;

    public static Vec3 CamToWorld(Vec3 d, double yawDeg, double pitchDeg, double rollDeg = 0)
    {
        if (rollDeg != 0)
        {
            // Rz(roll): крен вправо (правое ухо вниз) — «верх» камеры уходит вправо.
            double cr = Math.Cos(rollDeg * Deg), sr = Math.Sin(rollDeg * Deg);
            d = new Vec3(d.X * cr + d.Y * sr, -d.X * sr + d.Y * cr, d.Z);
        }
        double cp = Math.Cos(pitchDeg * Deg), sp = Math.Sin(pitchDeg * Deg);
        double cy = Math.Cos(yawDeg * Deg), sy = Math.Sin(yawDeg * Deg);
        // Rx(pitch)
        double x1 = d.X;
        double y1 = d.Y * cp + d.Z * sp;
        double z1 = -d.Y * sp + d.Z * cp;
        // Ry(yaw)
        return new Vec3(x1 * cy + z1 * sy, y1, -x1 * sy + z1 * cy);
    }

    public static Vec3 WorldToCam(Vec3 d, double yawDeg, double pitchDeg, double rollDeg = 0)
    {
        double cp = Math.Cos(pitchDeg * Deg), sp = Math.Sin(pitchDeg * Deg);
        double cy = Math.Cos(yawDeg * Deg), sy = Math.Sin(yawDeg * Deg);
        // Ry(-yaw)
        double x1 = d.X * cy - d.Z * sy;
        double y1 = d.Y;
        double z1 = d.X * sy + d.Z * cy;
        // Rx(-pitch)
        var r = new Vec3(x1, y1 * cp - z1 * sp, y1 * sp + z1 * cp);
        if (rollDeg == 0) return r;
        // Rz(-roll)
        double cr = Math.Cos(rollDeg * Deg), sr = Math.Sin(rollDeg * Deg);
        return new Vec3(r.X * cr - r.Y * sr, r.X * sr + r.Y * cr, r.Z);
    }

    /// <summary>Луч камеры через точку экрана (u, v) от центра.</summary>
    public static Vec3 Unproject(double u, double v, double f) => new Vec3(u, v, f).Normalized();

    /// <summary>Точка экрана для направления камеры. false, если точка за камерой или почти на 90°.</summary>
    public static bool Project(Vec3 dCam, double f, out double u, out double v)
    {
        if (dCam.Z <= 1e-4)
        {
            u = v = 0;
            return false;
        }
        u = f * dCam.X / dCam.Z;
        v = f * dCam.Y / dCam.Z;
        return true;
    }

    /// <summary>Углы камеры, при которых направление <paramref name="dWorld"/> окажется в центре экрана.</summary>
    public static (double Yaw, double Pitch) DirToAngles(Vec3 dWorld)
    {
        var d = dWorld.Normalized();
        double yaw = Math.Atan2(d.X, d.Z) / Deg;
        double pitch = Math.Asin(Math.Clamp(d.Y, -1.0, 1.0)) / Deg;
        return (yaw, pitch);
    }

    public static Vec3 AnglesToDir(double yawDeg, double pitchDeg) => CamToWorld(new Vec3(0, 0, 1), yawDeg, pitchDeg);

    // ---------------- Голова на «шее» ----------------
    // DCS вращает голову вокруг точки «шеи»; глаз смещён от неё на eye (в системе камеры:
    // x вправо, y вверх, z вперёд, метры). Точка кабины на расстоянии D от глаза хранится
    // в «масштабированном» виде P̃ = P / D = d + w·R·eye, где d — луч от глаза, w = 1/D.
    // При w = 0 (бесконечность) всё сводится к чистому повороту.

    /// <summary>Масштабированная точка кабины для луча <paramref name="dWorld"/> из глаза при позе (yaw, pitch).</summary>
    public static Vec3 PointOnRay(Vec3 dWorld, double w, Vec3 eye, double yawDeg, double pitchDeg, double rollDeg = 0) =>
        w == 0 ? dWorld : dWorld + w * CamToWorld(eye, yawDeg, pitchDeg, rollDeg);

    /// <summary>Направление в системе камеры на масштабированную точку при позе (yaw, pitch).</summary>
    public static Vec3 PointToCam(Vec3 pScaled, double w, Vec3 eye, double yawDeg, double pitchDeg, double rollDeg = 0) =>
        w == 0 ? WorldToCam(pScaled, yawDeg, pitchDeg, rollDeg) : WorldToCam(pScaled, yawDeg, pitchDeg, rollDeg) - w * eye;

    /// <summary>Углы, при которых масштабированная точка окажется в центре экрана (с учётом сдвига глаза).</summary>
    public static (double Yaw, double Pitch) AnglesToCenter(Vec3 pScaled, double w, Vec3 eye, double rollDeg = 0)
    {
        var (y, p) = DirToAngles(pScaled);
        if (w == 0) return (y, p);
        for (int i = 0; i < 10; i++)
        {
            var dir = pScaled - w * CamToWorld(eye, y, p, rollDeg);
            var (ny, np) = DirToAngles(dir);
            bool done = Math.Abs(Wrap180(ny - y)) < 1e-9 && Math.Abs(np - p) < 1e-9;
            y = ny;
            p = np;
            if (done) break;
        }
        return (y, p);
    }

    public static double Wrap180(double a)
    {
        a %= 360.0;
        if (a > 180.0) a -= 360.0;
        else if (a <= -180.0) a += 360.0;
        return a;
    }
}
