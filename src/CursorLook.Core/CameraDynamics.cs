namespace CursorLook.Core;

/// <summary>Параметры движения камеры (уже пересчитанные из настроек).</summary>
public readonly record struct DynParams
{
    /// <summary>Скорость доворота по горизонтали, 1/с.</summary>
    public double K { get; init; }
    /// <summary>Скорость доворота по вертикали, 1/с.</summary>
    public double KPitch { get; init; }
    /// <summary>Постоянная времени сглаживания скорости, с. 0 — без сглаживания.</summary>
    public double Tau { get; init; }
    /// <summary>Ограничение модуля угловой скорости, °/с.</summary>
    public double MaxSpeed { get; init; }
    /// <summary>Радиальная мёртвая зона, °.</summary>
    public double Deadzone { get; init; }
    /// <summary>Показатель кривой отклика, ≥ 1. 1 — линейно.</summary>
    public double CurvePower { get; init; }
    /// <summary>Ошибка, при которой кривая отклика даёт множитель 1, °.</summary>
    public double CurveRef { get; init; }

    /// <summary>Свободная зона: доля половины высоты экрана (0 — нет зоны).</summary>
    public double ZoneFraction { get; init; }
    /// <summary>Свободная зона — овал по пропорциям экрана, а не круг.</summary>
    public bool ZoneStretch { get; init; }

    /// <summary>Смещение глаза от центра вращения головы (система камеры, м). 0 — чистый поворот.</summary>
    public Vec3 Eye { get; init; }
    /// <summary>Карта глубины кабины (null — всё на бесконечности).</summary>
    public DepthMap? Depth { get; init; }

    public double YawMin { get; init; }
    public double YawMax { get; init; }
    public double PitchMin { get; init; }
    public double PitchMax { get; init; }

    public static DynParams Default => new()
    {
        K = 4, KPitch = 4, Tau = 0, MaxSpeed = 400, Deadzone = 0, CurvePower = 1, CurveRef = 10,
        YawMin = -160, YawMax = 160, PitchMin = -80, PitchMax = 85,
    };
}

/// <summary>
/// Движение камеры к цели. Желаемая скорость ω_des = k·e (с мёртвой зоной, кривой и
/// ограничением), фактическая скорость догоняет желаемую с постоянной времени τ.
/// Интегрирование подшагами ≤ 1 мс — результат почти не зависит от частоты тиков.
/// </summary>
public static class CameraDynamics
{
    public const double MaxSubstep = 0.001;
    /// <summary>Модельный предел pitch: около ±90° yaw вырождается.</summary>
    public const double PitchHardLimit = 85.0;

    public static void Advance(
        ref double yaw, ref double pitch, ref double wYaw, ref double wPitch,
        double targetYaw, double targetPitch, double dt, in DynParams p)
    {
        if (dt <= 0)
            return;

        double pMin = Math.Max(p.PitchMin, -PitchHardLimit);
        double pMax = Math.Min(p.PitchMax, PitchHardLimit);
        targetPitch = Math.Clamp(targetPitch, -PitchHardLimit, PitchHardLimit);

        int n = Math.Max(1, (int)Math.Ceiling(dt / MaxSubstep - 1e-9));
        double h = dt / n;
        double a = p.Tau > 1e-6 ? 1.0 - Math.Exp(-h / p.Tau) : 1.0;

        for (int i = 0; i < n; i++)
        {
            double ey = ViewMath.Wrap180(targetYaw - yaw);
            double ep = targetPitch - pitch;

            DesiredVelocity(ey, ep, p, out double dy, out double dp);

            wYaw += (dy - wYaw) * a;
            wPitch += (dp - wPitch) * a;

            double ny = yaw + wYaw * h;
            double np = pitch + wPitch * h;

            // Не проскакивать цель: если ошибка сменила знак — встать в цель.
            double eyNew = ViewMath.Wrap180(targetYaw - ny);
            if (ey != 0 && Math.Sign(eyNew) != Math.Sign(ey)) { ny = yaw + ey; wYaw = 0; }
            double epNew = targetPitch - np;
            if (ep != 0 && Math.Sign(epNew) != Math.Sign(ep)) { np = targetPitch; wPitch = 0; }

            // Пределы обзора.
            if (ny > p.YawMax) { ny = p.YawMax; if (wYaw > 0) wYaw = 0; }
            if (ny < p.YawMin) { ny = p.YawMin; if (wYaw < 0) wYaw = 0; }
            if (np > pMax) { np = pMax; if (wPitch > 0) wPitch = 0; }
            if (np < pMin) { np = pMin; if (wPitch < 0) wPitch = 0; }

            yaw = ny;
            pitch = np;
        }
    }

    public static void DesiredVelocity(double ey, double ep, in DynParams p, out double wy, out double wp)
    {
        double mag = Math.Sqrt(ey * ey + ep * ep);
        if (mag <= p.Deadzone || mag < 1e-12)
        {
            wy = wp = 0;
            return;
        }

        // Мягкая мёртвая зона: ошибка уменьшается на dz без ступеньки.
        double effMag = mag - p.Deadzone;
        double scale = effMag / mag;

        // Кривая отклика: малые ошибки — медленнее.
        if (p.CurvePower > 1.0001 && p.CurveRef > 0)
            scale *= Math.Pow(effMag / p.CurveRef, p.CurvePower - 1.0);

        wy = p.K * ey * scale;
        wp = p.KPitch * ep * scale;

        double w = Math.Sqrt(wy * wy + wp * wp);
        if (p.MaxSpeed > 0 && w > p.MaxSpeed)
        {
            double s = p.MaxSpeed / w;
            wy *= s;
            wp *= s;
        }
    }
}
