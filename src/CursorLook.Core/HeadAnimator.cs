namespace CursorLook.Core;

/// <summary>Данные полёта из DCS для анимаций головы.</summary>
public readonly record struct FlightTelemetry(
    bool Valid,
    double Gx,   // продольная перегрузка, G (+ — разгон вперёд)
    double Gy,   // вертикальная перегрузка, G (1 — горизонтальный полёт)
    double Gz,   // боковая перегрузка, G (+ — вправо)
    double Ias,  // приборная скорость, м/с
    double Agl,  // высота над землёй, м
    double Aoa)  // угол атаки, °
{
    public static FlightTelemetry None => new(false, 0, 1, 0, 0, 1000, 0);
    public bool OnGround => Valid && Agl < 4;
}

/// <summary>
/// «Живая голова»: небольшие движения камеры поверх той позы, что следует за курсором.
/// Все движения проходят через модель камеры, поэтому курсор остаётся на точке кабины.
/// Время анимаций идёт только тогда, когда вызывается <see cref="Update"/> — после паузы
/// движение продолжается с того же места, без рывка.
/// </summary>
public sealed class HeadAnimator
{
    private double _t;
    private double _gPitch, _gPitchV, _gRoll, _gRollV;   // «голова на пружине» под перегрузкой
    private double _tilt;                                // сглаженный наклон при взгляде в сторону
    private double _shakeAmp;                            // сглаженная сила тряски
    private double _prevGy = 1;
    private double _jolt;                                // затухающий рывок перегрузки

    // Частоты и фазы «шума» — суммы синусов с несоизмеримыми частотами (плавно и без повторов).
    private static readonly (double F, double Ph)[] SlowYaw = { (0.07, 0.3), (0.13, 1.9), (0.29, 4.1) };
    private static readonly (double F, double Ph)[] SlowPitch = { (0.05, 2.2), (0.11, 0.7), (0.23, 5.3) };
    private static readonly (double F, double Ph)[] ShakeYaw = { (6.1, 0.2), (8.7, 2.9), (11.3, 4.4) };
    private static readonly (double F, double Ph)[] ShakePitch = { (5.3, 1.1), (7.9, 3.7), (10.1, 0.5) };
    private static readonly (double F, double Ph)[] ShakeRoll = { (4.7, 2.5), (9.1, 1.3) };

    private static double Noise((double F, double Ph)[] parts, double t)
    {
        double s = 0;
        foreach (var (f, ph) in parts) s += Math.Sin(2 * Math.PI * f * t + ph);
        return s / Math.Sqrt(parts.Length * 0.5); // ≈ единичная амплитуда
    }

    public void Reset()
    {
        _gPitch = _gPitchV = _gRoll = _gRollV = _tilt = _shakeAmp = _jolt = 0;
        _prevGy = 1;
    }

    /// <param name="dt">Время тика, с.</param>
    /// <param name="baseYaw">Куда сейчас смотрит голова (базовая поза), °.</param>
    /// <param name="basePitch">Базовый pitch, °.</param>
    /// <param name="tel">Данные полёта (если нет — без перегрузки и тряски).</param>
    public HeadOffset Update(double dt, double baseYaw, double basePitch, in FlightTelemetry tel,
        double idle, double lookTilt, double gForce, double shake, bool rollAllowed)
    {
        dt = Math.Clamp(dt, 0, 0.05);
        _t += dt;
        double yaw = 0, pitch = 0, roll = 0;

        // 1. Дыхание и микродвижения: медленный вдох-выдох (~14 в минуту) и лёгкий дрейф.
        if (idle > 0)
        {
            pitch += idle * (0.12 * Math.Sin(2 * Math.PI * 0.23 * _t) + 0.10 * Noise(SlowPitch, _t));
            yaw += idle * 0.16 * Noise(SlowYaw, _t);
        }

        // 2. Наклон головы при взгляде в сторону: чем дальше вбок, тем сильнее (до ~7° на 120°).
        double tiltTarget = rollAllowed ? lookTilt * 6.0 * Math.Clamp(baseYaw / 100.0, -1.2, 1.2) : 0;
        _tilt += (tiltTarget - _tilt) * (1 - Math.Exp(-dt / 0.35));
        roll += _tilt;

        // 3. Перегрузка: голова как груз на пружине (немного «пружинит» при резких изменениях).
        double gpTarget = 0, grTarget = 0;
        if (tel.Valid && gForce > 0)
        {
            gpTarget = gForce * Math.Clamp(-0.7 * (tel.Gy - 1) + 0.8 * tel.Gx, -6, 3);
            grTarget = rollAllowed ? gForce * Math.Clamp(-3.0 * tel.Gz, -6, 6) : 0;
        }
        const double omega = 11, zeta = 0.55;
        int n = Math.Max(1, (int)Math.Ceiling(dt / 0.002));
        double h = dt / n;
        for (int i = 0; i < n; i++)
        {
            _gPitchV += (omega * omega * (gpTarget - _gPitch) - 2 * zeta * omega * _gPitchV) * h;
            _gPitch += _gPitchV * h;
            _gRollV += (omega * omega * (grTarget - _gRoll) - 2 * zeta * omega * _gRollV) * h;
            _gRoll += _gRollV * h;
        }
        pitch += _gPitch;
        roll += _gRoll;

        // 4. Тряска: рулёжка по земле, рывки перегрузки, тряска на больших углах атаки.
        double shakeTarget = 0;
        if (tel.Valid && shake > 0)
        {
            double dG = dt > 0 ? Math.Abs(tel.Gy - _prevGy) / dt : 0;
            _jolt = Math.Max(_jolt * Math.Exp(-dt / 0.25), Math.Min(0.6, 0.04 * dG));
            double ground = tel.OnGround && tel.Ias > 2 ? 0.12 * Math.Min(1, tel.Ias / 40) : 0;
            double buffet = !tel.OnGround && tel.Aoa > 16 ? Math.Min(0.4, 0.03 * (tel.Aoa - 16)) : 0;
            shakeTarget = shake * (ground + buffet + _jolt);
        }
        _prevGy = tel.Valid ? tel.Gy : 1;
        _shakeAmp += (shakeTarget - _shakeAmp) * (1 - Math.Exp(-dt / 0.15));
        if (_shakeAmp > 1e-4)
        {
            yaw += _shakeAmp * Noise(ShakeYaw, _t);
            pitch += _shakeAmp * Noise(ShakePitch, _t);
            if (rollAllowed) roll += 0.6 * _shakeAmp * Noise(ShakeRoll, _t);
        }

        return new HeadOffset(yaw, pitch, rollAllowed ? roll : 0);
    }
}
