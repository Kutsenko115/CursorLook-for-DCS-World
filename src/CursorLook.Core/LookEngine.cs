namespace CursorLook.Core;

/// <summary>Системный курсор (или его подделка в тестах). Координаты в физических пикселях экрана.</summary>
public interface ICursor
{
    (int X, int Y) Get();
    void Set(int x, int y);
}

/// <summary>Клиентская область окна игры на экране, физические пиксели.</summary>
public readonly record struct ScreenRect(int Left, int Top, int Width, int Height)
{
    public double CenterX => Left + Width / 2.0;
    public double CenterY => Top + Height / 2.0;
    public bool IsEmpty => Width <= 0 || Height <= 0;
    public bool Contains(int x, int y) => x >= Left && x < Left + Width && y >= Top && y < Top + Height;
}

/// <summary>
/// Свободная зона вокруг центра экрана: внутри неё курсор ходит, не трогая камеру.
/// Радиус — доля половины высоты экрана; при <c>stretch</c> — овал по пропорциям экрана.
/// </summary>
public static class FreeZone
{
    public static (double Rx, double Ry) Radii(ScreenRect screen, double fraction, bool stretch)
    {
        double ry = Math.Max(0, fraction) * screen.Height / 2.0;
        double rx = stretch ? Math.Max(0, fraction) * screen.Width / 2.0 : ry;
        return (rx, ry);
    }

    /// <summary>
    /// Часть смещения курсора за пределами зоны (вдоль того же луча из центра).
    /// Внутри зоны — (0, 0); на границе непрерывно растёт от нуля.
    /// </summary>
    public static (double U, double V) Excess(double u, double v, ScreenRect screen, double fraction, bool stretch)
    {
        var (rx, ry) = Radii(screen, fraction, stretch);
        if (rx < 0.5 || ry < 0.5)
            return (u, v);
        double rho = Math.Sqrt(u / rx * (u / rx) + v / ry * (v / ry));
        if (rho <= 1.0)
            return (0, 0);
        double s = 1.0 - 1.0 / rho;
        return (u * s, v * s);
    }
}

public enum StepKind
{
    /// <summary>Камера стоит, курсор не трогается.</summary>
    Hold,
    /// <summary>Камера доворачивает к точке под курсором, курсор компенсируется.</summary>
    Follow,
    /// <summary>Камера плавно едет к заданным углам, курсор не трогается.</summary>
    DriveTo,
    /// <summary>Камера мгновенно встаёт в заданные углы; компенсация курсора по флагу.</summary>
    SetPose,
    /// <summary>Курсор свободен (программа его не трогает), камера плавно гасит скорость; анимации идут.</summary>
    Coast,
}

public readonly record struct StepResult(
    double Yaw, double Pitch, double OmegaYaw, double OmegaPitch,
    double CursorU, double CursorV, int DeltaX, int DeltaY, bool Wrote);

/// <summary>
/// Один тик: читает курсор, двигает камеру, сдвигает курсор на величину,
/// на которую сместилась точка кабины под ним. Своей «целевой позиции курсора» не хранит:
/// к реальному курсору прибавляется только малая поправка, поэтому движение мыши
/// и поправка складываются, а не спорят.
/// </summary>
public sealed class LookEngine
{
    /// <summary>Базовая поза — та, что следует за курсором (без анимаций головы).</summary>
    public double Yaw { get; private set; }
    public double Pitch { get; private set; }
    public double OmegaYaw { get; private set; }
    public double OmegaPitch { get; private set; }

    /// <summary>Текущее смещение анимаций головы (дыхание, наклоны, перегрузка, тряска).</summary>
    public HeadOffset Anim { get; private set; }
    /// <summary>Скорость изменения смещения анимаций, °/с (для упреждения).</summary>
    public HeadOffset AnimRate { get; private set; }

    /// <summary>Итоговая поза камеры = базовая + анимации. Её и видит игра.</summary>
    public double TotalYaw => Yaw + Anim.Yaw;
    public double TotalPitch => Pitch + Anim.Pitch;
    public double Roll => Anim.Roll;

    private double _rx, _ry;
    private double _prevFocal;      // фокусное расстояние прошлого тика с компенсацией (0 — нет)
    private ScreenRect _prevScreen;

    /// <summary>Обратное расстояние до точки под курсором в последнем тике, 1/м (0 — бесконечность).</summary>
    public double LastDepthW { get; private set; }

    /// <summary>Сколько раз движок вызывал Set (для статистики и тестов).</summary>
    public long CursorWrites { get; private set; }

    public void ResetResidual() => _rx = _ry = 0;

    /// <summary>За сколько секунд камера «гасит» скорость в режиме Coast.</summary>
    public const double CoastTau = 0.15;

    public void ResetPose(double yaw = 0, double pitch = 0)
    {
        Yaw = yaw;
        Pitch = pitch;
        OmegaYaw = OmegaPitch = 0;
        Anim = default;
        AnimRate = default;
        ResetResidual();
    }

    public void StopMotion()
    {
        OmegaYaw = OmegaPitch = 0;
        AnimRate = default;
    }

    /// <param name="cursor">Курсор.</param>
    /// <param name="dt">Время тика, с.</param>
    /// <param name="screen">Клиентская область игры.</param>
    /// <param name="focal">Фокусное расстояние, пиксели.</param>
    /// <param name="p">Динамика.</param>
    /// <param name="kind">Что делать в этом тике.</param>
    /// <param name="argYaw">Углы для DriveTo / SetPose (базовая поза).</param>
    /// <param name="argPitch">Углы для DriveTo / SetPose (базовая поза).</param>
    /// <param name="compensate">Для SetPose: компенсировать курсор.</param>
    /// <param name="anim">Смещение анимаций головы на этот тик (в Hold не меняется).</param>
    public StepResult Step(ICursor cursor, double dt, ScreenRect screen, double focal, in DynParams p,
        StepKind kind, double argYaw = 0, double argPitch = 0, bool compensate = true, HeadOffset anim = default)
    {
        if (kind == StepKind.Hold || screen.IsEmpty || focal <= 0)
        {
            StopMotion();
            ResetResidual();
            _prevFocal = 0;
            return Result(0, 0, 0, 0, false);
        }

        var (px, py) = cursor.Get();
        double cx = screen.CenterX, cy = screen.CenterY;
        double u = px + _rx - cx;
        double v = cy - (py + _ry);

        // Зум: картинка игры масштабируется от центра. Чтобы курсор остался на той же точке
        // кабины, его смещение от центра масштабируется вместе с фокусным расстоянием.
        if (_prevFocal > 0 && _prevScreen == screen && Math.Abs(focal - _prevFocal) > 1e-9)
        {
            double k = focal / _prevFocal;
            u *= k;
            v *= k;
        }

        // Поза, при которой был показан кадр под курсором (с прошлыми анимациями).
        double y0 = TotalYaw, p0 = TotalPitch, r0 = Roll;
        var dWorld = ViewMath.CamToWorld(ViewMath.Unproject(u, v, focal), y0, p0, r0);
        // Точка кабины под курсором: луч из глаза + расстояние по карте глубины.
        var eye = p.Eye;
        double w = p.Depth?.Lookup(dWorld) ?? 0;
        var point = ViewMath.PointOnRay(dWorld, w, eye, y0, p0, r0);
        LastDepthW = w;

        double yaw = Yaw, pitch = Pitch, wy = OmegaYaw, wp = OmegaPitch;
        bool comp;

        switch (kind)
        {
            case StepKind.Follow:
            {
                // Свободная зона: камера доворачивает только на то, насколько курсор вышел за её край.
                var aim = point;
                var (zu, zv) = FreeZone.Excess(u, v, screen, p.ZoneFraction, p.ZoneStretch);
                if (zu != u || zv != v)
                    aim = ViewMath.PointOnRay(ViewMath.CamToWorld(ViewMath.Unproject(zu, zv, focal), y0, p0, r0), w, eye, y0, p0, r0);
                // Цель — для итоговой позы; базовая поза получает цель за вычетом анимаций.
                var (ty, tp) = ViewMath.AnglesToCenter(aim, w, eye, anim.Roll);
                (ty, tp) = NearestEquivalent(ty, tp, y0, p0);
                CameraDynamics.Advance(ref yaw, ref pitch, ref wy, ref wp, ty - anim.Yaw, tp - anim.Pitch, dt, p);
                comp = true;
                break;
            }
            case StepKind.DriveTo:
                CameraDynamics.Advance(ref yaw, ref pitch, ref wy, ref wp, argYaw, argPitch, dt, p);
                comp = false;
                break;
            case StepKind.Coast:
            {
                // Скорость затухает плавно — камера останавливается без рывка.
                double k = Math.Exp(-dt / CoastTau);
                double tau = CoastTau * (1 - k);          // путь за тик при экспоненциальном затухании
                yaw += wy * tau;
                pitch += wp * tau;
                wy *= k;
                wp *= k;
                if (yaw > p.YawMax) { yaw = p.YawMax; wy = 0; }
                if (yaw < p.YawMin) { yaw = p.YawMin; wy = 0; }
                double pMax = Math.Min(p.PitchMax, CameraDynamics.PitchHardLimit), pMin = Math.Max(p.PitchMin, -CameraDynamics.PitchHardLimit);
                if (pitch > pMax) { pitch = pMax; wp = 0; }
                if (pitch < pMin) { pitch = pMin; wp = 0; }
                comp = false;
                break;
            }
            default: // SetPose
                wy = dt > 0 ? ViewMath.Wrap180(argYaw - yaw) / dt : 0;
                wp = dt > 0 ? (argPitch - pitch) / dt : 0;
                yaw = argYaw;
                pitch = argPitch;
                comp = compensate;
                break;
        }

        Yaw = yaw;
        Pitch = pitch;
        OmegaYaw = wy;
        OmegaPitch = wp;
        AnimRate = dt > 0
            ? new HeadOffset((anim.Yaw - Anim.Yaw) / dt, (anim.Pitch - Anim.Pitch) / dt, (anim.Roll - Anim.Roll) / dt)
            : default;
        Anim = anim;

        if (!comp)
        {
            ResetResidual();
            _prevFocal = 0;
            return Result(u, v, 0, 0, false);
        }

        var dCam = ViewMath.PointToCam(point, w, eye, TotalYaw, TotalPitch, Roll);
        if (!ViewMath.Project(dCam, focal, out double u2, out double v2))
        {
            ResetResidual();
            _prevFocal = 0;
            return Result(u, v, 0, 0, false);
        }
        _prevFocal = focal;
        _prevScreen = screen;

        double nx = cx + u2;
        double ny = cy - v2;
        double qx = Math.Round(nx);
        double qy = Math.Round(ny);
        int dx = (int)(qx - px);
        int dy = (int)(qy - py);
        _rx = nx - qx;
        _ry = ny - qy;

        bool wrote = false;
        if (dx != 0 || dy != 0)
        {
            // Перечитать: движение мыши за время расчёта сохраняется.
            var (px2, py2) = cursor.Get();
            cursor.Set(px2 + dx, py2 + dy);
            CursorWrites++;
            wrote = true;
        }

        return Result(u2, v2, dx, dy, wrote);
    }

    /// <summary>
    /// Одно и то же направление задаётся парой (yaw, pitch) и парой (yaw+180, ±180−pitch).
    /// Если точка под курсором «за полюсом» (смотрим почти вертикально и курсор ещё дальше),
    /// atan2 даёт вторую пару — камера рванулась бы разворачиваться на 180°. Берём ближайшую к текущей;
    /// pitch за ±90 потом просто упрётся в предел.
    /// </summary>
    public static (double Yaw, double Pitch) NearestEquivalent(double ty, double tp, double yaw, double pitch)
    {
        double ay = ViewMath.Wrap180(ty + 180);
        double ap = (tp >= 0 ? 180 : -180) - tp;
        double d1 = Math.Abs(ViewMath.Wrap180(ty - yaw)) + Math.Abs(tp - pitch);
        double d2 = Math.Abs(ViewMath.Wrap180(ay - yaw)) + Math.Abs(ap - pitch);
        return d2 < d1 ? (ay, ap) : (ty, tp);
    }

    private StepResult Result(double u, double v, int dx, int dy, bool wrote) =>
        new(Yaw, Pitch, OmegaYaw, OmegaPitch, u, v, dx, dy, wrote);
}

/// <summary>Смещение позы камеры от анимаций головы, градусы (крен: + — правое ухо вниз).</summary>
public readonly record struct HeadOffset(double Yaw, double Pitch, double Roll);
