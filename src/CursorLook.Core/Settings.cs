using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace CursorLook.Core;

public enum FovAxis { Horizontal, Vertical }

/// <summary>Поведение при зажатой кнопке мыши.</summary>
public enum MouseButtonMode
{
    /// <summary>Курсор свободен, камера плавно останавливается, анимации идут.</summary>
    FreeCursor,
    /// <summary>Ничего не меняется — камера следует за курсором.</summary>
    KeepFollowing,
    /// <summary>Камера сразу останавливается, анимации замирают.</summary>
    Freeze,
}

/// <summary>Как программа сдвигает курсор.</summary>
public enum CursorMethod
{
    /// <summary>Абсолютные события мыши (SendInput). Нужно для DCS: он принимает только ввод мыши.</summary>
    MouseInput,
    /// <summary>SetCursorPos. DCS такие сдвиги откатывает; подходит для обычных окон.</summary>
    SetCursorPos,
}

/// <summary>
/// Все настройки программы. Изменяемый объект для привязки к интерфейсу;
/// движок получает копию (<see cref="Clone"/>) и не видит изменений посреди тика.
/// </summary>
public sealed class Settings : INotifyPropertyChanged
{
    public event PropertyChangedEventHandler? PropertyChanged;

    private bool Set<T>(ref T field, T value, [CallerMemberName] string? name = null)
    {
        if (EqualityComparer<T>.Default.Equals(field, value))
            return false;
        field = value;
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
        return true;
    }

    // ---------- Интерфейс ----------
    private string _language = "";
    /// <summary>Язык интерфейса: "ru", "en"; пусто — по языку Windows.</summary>
    public string Language { get => _language; set => Set(ref _language, value ?? ""); }

    // ---------- Движение камеры ----------
    private double _followSpeed = 4.0;
    /// <summary>Скорость доворота k, 1/с. За время 1/k камера проходит ~63% пути до курсора.</summary>
    public double FollowSpeed { get => _followSpeed; set => Set(ref _followSpeed, Math.Clamp(value, 0.2, 30)); }

    private double _smoothness = 0.5;
    /// <summary>Плавность 0..1: доля от максимально допустимой постоянной времени 1/(4k).</summary>
    public double Smoothness { get => _smoothness; set => Set(ref _smoothness, Math.Clamp(value, 0, 1)); }

    private double _maxSpeed = 360;
    /// <summary>Предел угловой скорости камеры, °/с.</summary>
    public double MaxSpeed { get => _maxSpeed; set => Set(ref _maxSpeed, Math.Clamp(value, 10, 2000)); }

    private double _freeZone;
    /// <summary>
    /// Свободная зона, % половины высоты экрана (0–90). Внутри неё курсор ходит, не трогая камеру;
    /// за её краем камера доворачивает, пока курсор не вернётся на границу.
    /// </summary>
    public double FreeZone { get => _freeZone; set => Set(ref _freeZone, Math.Clamp(value, 0, 90)); }

    private bool _freeZoneStretch = true;
    /// <summary>Свободная зона — овал по пропорциям экрана (шире по горизонтали).</summary>
    public bool FreeZoneStretch { get => _freeZoneStretch; set => Set(ref _freeZoneStretch, value); }

    private double _curvePower = 1.0;
    /// <summary>Кривая отклика: 1 — линейно, больше — малые отклонения доворачиваются медленнее.</summary>
    public double CurvePower { get => _curvePower; set => Set(ref _curvePower, Math.Clamp(value, 1, 3)); }

    private double _verticalMultiplier = 1.0;
    /// <summary>Множитель скорости доворота по вертикали.</summary>
    public double VerticalMultiplier { get => _verticalMultiplier; set => Set(ref _verticalMultiplier, Math.Clamp(value, 0.2, 3)); }

    // ---------- Геометрия ----------
    private bool _useGameFov = true;
    /// <summary>Брать FOV из скрипта экспорта DCS, если он приходит.</summary>
    public bool UseGameFov { get => _useGameFov; set => Set(ref _useGameFov, value); }

    private double _manualFov = 78;
    /// <summary>FOV, когда данных из игры нет, °.</summary>
    public double ManualFov { get => _manualFov; set => Set(ref _manualFov, Math.Clamp(value, 10, 150)); }

    private FovAxis _fovAxis = FovAxis.Horizontal;
    /// <summary>К какой стороне экрана относится FOV из игры.</summary>
    public FovAxis FovAxis { get => _fovAxis; set => Set(ref _fovAxis, value); }

    private double _focalScale = 1.0;
    /// <summary>Поправочный множитель фокусного расстояния (из калибровки).</summary>
    public double FocalScale { get => _focalScale; set => Set(ref _focalScale, Math.Clamp(value, 0.2, 5)); }

    private double _yawGain = 1.0;
    public double YawGain { get => _yawGain; set => Set(ref _yawGain, Math.Clamp(value, 0.05, 10)); }

    private double _pitchGain = 1.0;
    public double PitchGain { get => _pitchGain; set => Set(ref _pitchGain, Math.Clamp(value, 0.05, 10)); }

    private bool _invertYaw;
    public bool InvertYaw { get => _invertYaw; set => Set(ref _invertYaw, value); }

    private bool _invertPitch;
    public bool InvertPitch { get => _invertPitch; set => Set(ref _invertPitch, value); }

    private double _pitchOffset;
    /// <summary>
    /// Наклон камеры в игре при нулевом pitch от трекера, ° (вниз — отрицательный).
    /// Модель считает углы от горизонта; в игру уходит pitch − PitchOffset.
    /// </summary>
    public double PitchOffset { get => _pitchOffset; set => Set(ref _pitchOffset, Math.Clamp(value, -45, 45)); }

    private double _rollGain = 1.0;
    public double RollGain { get => _rollGain; set => Set(ref _rollGain, Math.Clamp(value, 0.05, 10)); }

    private bool _invertRoll;
    public bool InvertRoll { get => _invertRoll; set => Set(ref _invertRoll, value); }

    private bool _rollCalibrated;
    /// <summary>Крен откалиброван (без этого анимации не наклоняют голову вбок).</summary>
    public bool RollCalibrated { get => _rollCalibrated; set => Set(ref _rollCalibrated, value); }

    // ---------- Живая голова ----------
    private bool _animEnabled = true;
    public bool AnimEnabled { get => _animEnabled; set => Set(ref _animEnabled, value); }

    private double _animIdle = 1.0;
    /// <summary>Дыхание и микродвижения головы (0 — выкл, 1 — норма, 2 — сильно).</summary>
    public double AnimIdle { get => _animIdle; set => Set(ref _animIdle, Math.Clamp(value, 0, 3)); }

    private double _animLookTilt = 1.0;
    /// <summary>Наклон головы при взгляде в сторону.</summary>
    public double AnimLookTilt { get => _animLookTilt; set => Set(ref _animLookTilt, Math.Clamp(value, 0, 3)); }

    private double _animGForce = 1.0;
    /// <summary>Голову прижимает перегрузкой и отклоняет ускорениями.</summary>
    public double AnimGForce { get => _animGForce; set => Set(ref _animGForce, Math.Clamp(value, 0, 3)); }

    private double _animShake = 1.0;
    /// <summary>Тряска: рулёжка, рывки перегрузки, срыв потока на больших углах атаки.</summary>
    public double AnimShake { get => _animShake; set => Set(ref _animShake, Math.Clamp(value, 0, 3)); }

    private double _eyeForward = 0.05;
    /// <summary>Глаз впереди центра вращения головы, м (F/A-18C: EyePoint в Views.lua — 0.05).</summary>
    public double EyeForward { get => _eyeForward; set => Set(ref _eyeForward, Math.Clamp(value, -0.3, 0.3)); }

    private double _eyeUp = 0.10;
    /// <summary>Глаз выше центра вращения головы, м (F/A-18C: 0.10).</summary>
    public double EyeUp { get => _eyeUp; set => Set(ref _eyeUp, Math.Clamp(value, -0.3, 0.3)); }

    private List<DepthSample> _depthSamples = new();
    /// <summary>Карта глубины кабины из автокалибровки.</summary>
    public List<DepthSample> DepthSamples
    {
        get => _depthSamples;
        set
        {
            if (Set(ref _depthSamples, value ?? new List<DepthSample>()))
                _depthMap = null;
        }
    }

    private DepthMap? _depthMap;
    [JsonIgnore]
    public DepthMap? Depth => _depthSamples.Count == 0 ? null : _depthMap ??= new DepthMap(_depthSamples);

    private double _yawLimit = 150;
    /// <summary>Предел поворота влево/вправо в модели, °.</summary>
    public double YawLimit { get => _yawLimit; set => Set(ref _yawLimit, Math.Clamp(value, 10, 180)); }

    private double _pitchUpLimit = 85;
    public double PitchUpLimit { get => _pitchUpLimit; set => Set(ref _pitchUpLimit, Math.Clamp(value, 5, CameraDynamics.PitchHardLimit)); }

    private double _pitchDownLimit = 80;
    public double PitchDownLimit { get => _pitchDownLimit; set => Set(ref _pitchDownLimit, Math.Clamp(value, 5, CameraDynamics.PitchHardLimit)); }

    private double _leadMs = 8;
    /// <summary>Упреждение позы, мс: компенсирует задержку opentrack и кадра игры.</summary>
    public double LeadMs { get => _leadMs; set => Set(ref _leadMs, Math.Clamp(value, 0, 60)); }

    // ---------- Управление ----------
    private bool _enabledOnStart = true;
    public bool EnabledOnStart { get => _enabledOnStart; set => Set(ref _enabledOnStart, value); }

    private int _toggleKey = 0x91; // Scroll Lock
    public int ToggleKey { get => _toggleKey; set => Set(ref _toggleKey, value); }

    private int _freezeKey = 0x05; // XButton1 (боковая «назад»)
    public int FreezeKey { get => _freezeKey; set => Set(ref _freezeKey, value); }

    private int _recenterKey = 0x06; // XButton2 (боковая «вперёд»)
    public int RecenterKey { get => _recenterKey; set => Set(ref _recenterKey, value); }

    private int _markKey = 0xA3; // Right Ctrl
    /// <summary>Клавиша отметки в мастере калибровки.</summary>
    public int MarkKey { get => _markKey; set => Set(ref _markKey, value); }

    private CursorMethod _cursorMethod = CursorMethod.MouseInput;
    public CursorMethod CursorMethod { get => _cursorMethod; set => Set(ref _cursorMethod, value); }

    private int _tickRate = 500;
    public int TickRate { get => _tickRate; set => Set(ref _tickRate, Math.Clamp(value, 125, 1000)); }

    private MouseButtonMode _mouseButtonMode = MouseButtonMode.FreeCursor;
    /// <summary>Что делать, пока зажата ЛКМ / ПКМ / СКМ.</summary>
    public MouseButtonMode MouseButtonMode { get => _mouseButtonMode; set => Set(ref _mouseButtonMode, value); }

    private bool _confineCursor = true;
    /// <summary>Не выпускать курсор из окна DCS, пока программа активна.</summary>
    public bool ConfineCursor { get => _confineCursor; set => Set(ref _confineCursor, value); }

    private bool _pauseOutsideCockpit = true;
    /// <summary>Пауза, если скрипт экспорта сообщает, что камера не в кабине.</summary>
    public bool PauseOutsideCockpit { get => _pauseOutsideCockpit; set => Set(ref _pauseOutsideCockpit, value); }

    private bool _showOsd = true;
    /// <summary>Подсказки поверх игры.</summary>
    public bool ShowOsd { get => _showOsd; set => Set(ref _showOsd, value); }

    // ---------- Связь ----------
    private string _opentrackHost = "127.0.0.1";
    public string OpentrackHost { get => _opentrackHost; set => Set(ref _opentrackHost, value); }

    private int _opentrackPort = 4242;
    public int OpentrackPort { get => _opentrackPort; set => Set(ref _opentrackPort, value); }

    private int _fovPort = 4243;
    public int FovPort { get => _fovPort; set => Set(ref _fovPort, value); }

    // ---------- Расчёт ----------

    public const double CurveRefDeg = 10.0;

    /// <summary>Фактическая постоянная времени сглаживания, с. Гарантирует k·τ ≤ 0.25 (без перелёта).</summary>
    [JsonIgnore]
    public double EffectiveTau
    {
        get
        {
            double kMax = FollowSpeed * Math.Max(1.0, VerticalMultiplier);
            return Smoothness * 0.25 / kMax;
        }
    }

    public DynParams ToDynParams() => new()
    {
        K = FollowSpeed,
        KPitch = FollowSpeed * VerticalMultiplier,
        Tau = EffectiveTau,
        MaxSpeed = MaxSpeed,
        Deadzone = 0,
        Eye = new Vec3(0, EyeUp, EyeForward),
        Depth = Depth,
        ZoneFraction = FreeZone / 100.0,
        ZoneStretch = FreeZoneStretch,
        CurvePower = CurvePower,
        CurveRef = CurveRefDeg,
        YawMin = -YawLimit,
        YawMax = YawLimit,
        PitchMin = -PitchDownLimit,
        PitchMax = PitchUpLimit,
    };

    /// <summary>Фокусное расстояние для окна <paramref name="screen"/> и FOV <paramref name="fovDeg"/>.</summary>
    public double Focal(ScreenRect screen, double fovDeg)
    {
        double extent = FovAxis == FovAxis.Horizontal ? screen.Width : screen.Height;
        return ViewMath.FocalFromFov(extent, fovDeg) * FocalScale;
    }

    /// <summary>Наши углы → значения для opentrack (градусы игры).</summary>
    public (double Yaw, double Pitch, double Roll) ToOutput(double yaw, double pitch, double roll,
        double wYaw, double wPitch, double wRoll)
    {
        double lead = LeadMs / 1000.0;
        double y = (yaw + wYaw * lead) * YawGain * (InvertYaw ? -1 : 1);
        double p = (pitch - PitchOffset + wPitch * lead) * PitchGain * (InvertPitch ? -1 : 1);
        double r = (roll + wRoll * lead) * RollGain * (InvertRoll ? -1 : 1);
        return (y, p, r);
    }

    public Settings Clone()
    {
        var c = (Settings)MemberwiseClone();
        c.PropertyChanged = null;
        return c;
    }

    /// <summary>Скопировать все значения из другого объекта (с уведомлениями).</summary>
    public void CopyFrom(Settings other)
    {
        foreach (var prop in typeof(Settings).GetProperties())
        {
            if (prop.CanRead && prop.CanWrite && prop.GetCustomAttributes(typeof(JsonIgnoreAttribute), false).Length == 0)
                prop.SetValue(this, prop.GetValue(other));
        }
    }

    // ---------- JSON ----------

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true,
        Converters = { new JsonStringEnumConverter() },
    };

    public string ToJson() => JsonSerializer.Serialize(this, JsonOptions);

    public static Settings FromJson(string json) =>
        JsonSerializer.Deserialize<Settings>(json, JsonOptions) ?? new Settings();

    public static Settings LoadOrDefault(string path)
    {
        try
        {
            if (File.Exists(path))
                return FromJson(File.ReadAllText(path));
        }
        catch
        {
            // Повреждённый файл — стартуем с настроек по умолчанию.
        }
        return new Settings();
    }

    public void Save(string path)
    {
        var tmp = path + ".tmp";
        File.WriteAllText(tmp, ToJson());
        File.Move(tmp, path, overwrite: true);
    }
}
