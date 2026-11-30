using System.Collections.Concurrent;
using System.Diagnostics;
using CursorLook.App.Platform;
using CursorLook.Core;

namespace CursorLook.App;

public enum EngineState
{
    Off,
    NoTarget,
    Active,
    Frozen,
    CursorFree,
    Recentering,
    OutsideCockpit,
    CursorOutside,
    Sway,
    Calibrating,
}

public enum TargetKind { None, Dcs, Simulator }

public sealed record EngineStatus
{
    public EngineState State { get; init; }
    public TargetKind Target { get; init; }
    public bool Enabled { get; init; }
    public bool DcsRunning { get; init; }
    public double TickRate { get; init; }
    public bool HighResTimer { get; init; }
    public double Yaw { get; init; }
    public double Pitch { get; init; }
    public double OmegaYaw { get; init; }
    public double OmegaPitch { get; init; }
    public double OutYaw { get; init; }
    public double OutPitch { get; init; }
    public double OutRoll { get; init; }
    public HeadOffset Anim { get; init; }
    public FlightTelemetry Telemetry { get; init; }
    public double CursorU { get; init; }
    public double CursorV { get; init; }
    public ScreenRect Rect { get; init; }
    public double Fov { get; init; }
    public double Focal { get; init; }
    public string FovSource { get; init; } = "";
    public double GameFov { get; init; } = double.NaN;
    public string? GameCamera { get; init; }
    public double CameraDistance { get; init; } = double.NaN;
    public string? GameFovReason { get; init; }
    public bool GameDataFresh { get; init; }
    public long FovPackets { get; init; }
    public string? FovError { get; init; }
    public string? SendError { get; init; }
    public double CursorWritesPerSec { get; init; }
    public string? Error { get; init; }
}

/// <summary>Окно симулятора как цель движка (заполняется из UI-потока).</summary>
public sealed record SimTarget(IntPtr Hwnd, ScreenRect Rect, double Fov);

public sealed record CalibrationOutcome(
    CalResult Yaw, CalResult Pitch, IReadOnlyList<CalMark> YawMarks, IReadOnlyList<CalMark> PitchMarks,
    double GameFov, ScreenRect Rect, TargetKind Target);

/// <summary>
/// Поток движка: таймер ~500 Гц, клавиши, выбор режима, шаг <see cref="LookEngine"/>,
/// отправка позы в opentrack. Настройки приходят неизменяемым снимком.
/// </summary>
public sealed class EngineHost : IDisposable
{
    private enum Cmd { SetEnabled, Toggle, Recenter, StartSway, StopSway, StartCalibration, CancelCalibration, ResetPose }

    private readonly ConcurrentQueue<(Cmd Cmd, object? Arg)> _commands = new();
    private readonly ConcurrentQueue<string> _osdMessages = new();
    private volatile Settings _settings;
    private volatile EngineStatus _status = new();
    private volatile SimTarget? _sim;
    private volatile string? _osdPersistent;
    private volatile CalibrationOutcome? _calibrationOutcome;
    private Thread? _thread;
    private volatile bool _stop;

    private readonly LookEngine _engine = new();
    private readonly SystemCursor _systemCursor = new();
    private readonly InjectedCursor _injectedCursor = new();
    private ICursor _cursor;
    private readonly CursorClip _clip = new();
    private readonly GameWindow _game = new();
    private readonly KeyState _keys = new();
    private readonly OpentrackSender _sender = new();
    private readonly FovReceiver _fov = new();
    private readonly HeadAnimator _animator = new();

    private bool _enabled;
    private bool _recentering;
    private SwayRun? _sway;
    private CalibrationRun? _cal;

    public PoseHistory History { get; } = new();

    // --- Внешнее управление позой (автокалибровка) ---
    private sealed record ExternalPose(double Yaw, double Pitch, double Roll);
    private volatile ExternalPose? _external;
    private volatile bool _externalCancel;

    /// <summary>Поставить камеру в заданные модельные углы (курсор не трогается) — для автокалибровки.</summary>
    public void SetExternalPose(double yaw, double pitch, double roll = 0) => _external = new ExternalPose(yaw, pitch, roll);

    public void ClearExternalPose()
    {
        _external = null;
        _osdPersistent = null;
    }

    /// <summary>Пользователь нажал клавишу вкл/выкл во время автокалибровки.</summary>
    public bool TakeExternalCancel()
    {
        bool v = _externalCancel;
        _externalCancel = false;
        return v;
    }

    public void SetOsd(string? persistent) => _osdPersistent = persistent;

    /// <summary>Только для автотеста на живой системе: симулятор — цель независимо от фокуса.</summary>
    private static readonly bool SimAlwaysTarget = Environment.GetEnvironmentVariable("CURSORLOOK_SIM_ALWAYS") == "1";

    public EngineHost(Settings initial)
    {
        _settings = initial.Clone();
        _cursor = _injectedCursor;
        _enabled = initial.EnabledOnStart;
        _engine.ResetPose(0, initial.PitchOffset);
    }

    public EngineStatus Status => _status;
    public string? OsdPersistent => _osdPersistent;
    public bool TryDequeueOsd(out string msg) => _osdMessages.TryDequeue(out msg!);

    public CalibrationOutcome? TakeCalibrationOutcome() => Interlocked.Exchange(ref _calibrationOutcome, null);

    public void UpdateSettings(Settings s) => _settings = s.Clone();
    public void SetSimTarget(SimTarget? t) => _sim = t;

    public void SetEnabled(bool on) => _commands.Enqueue((Cmd.SetEnabled, on));
    public void Recenter() => _commands.Enqueue((Cmd.Recenter, null));
    public void StartSway(CalAxis axis) => _commands.Enqueue((Cmd.StartSway, axis));
    public void StopSway() => _commands.Enqueue((Cmd.StopSway, null));
    public void StartCalibration() => _commands.Enqueue((Cmd.StartCalibration, null));
    public void CancelCalibration() => _commands.Enqueue((Cmd.CancelCalibration, null));
    public void ResetPose() => _commands.Enqueue((Cmd.ResetPose, null));

    public void Start()
    {
        _fov.Start(_settings.FovPort);
        _thread = new Thread(Loop) { IsBackground = true, Name = "cursorlook-engine", Priority = ThreadPriority.AboveNormal };
        _thread.Start();
    }

    // ------------------------------------------------------------------

    private void Loop()
    {
        using var timer = new HighResTimer();
        long freq = Stopwatch.Frequency;
        long last = Stopwatch.GetTimestamp();
        double next = 0;
        var clock = Stopwatch.StartNew();

        long statTicks = 0, statStart = last, lastPublish = last;
        long writesAtStatStart = 0;
        double tickRate = 0, writesRate = 0;
        string? error = null;
        int fovPort = _settings.FovPort;

        Span<int> keyList = stackalloc int[7];

        while (!_stop)
        {
            var s = _settings;
            double period = 1.0 / s.TickRate;
            next += period;
            double wait = next - clock.Elapsed.TotalSeconds;
            if (wait > 0)
                timer.Wait(wait);
            else if (wait < -0.1)
                next = clock.Elapsed.TotalSeconds; // сильно отстали (сон системы и т. п.) — не догонять

            long now = Stopwatch.GetTimestamp();
            double dt = Math.Min((now - last) / (double)freq, 0.05);
            last = now;

            if (s.FovPort != fovPort)
            {
                fovPort = s.FovPort;
                _fov.Start(fovPort);
            }

            TickInfo info = default;
            try
            {
                keyList[0] = s.ToggleKey; keyList[1] = s.FreezeKey; keyList[2] = s.RecenterKey; keyList[3] = s.MarkKey;
                keyList[4] = KeyNames.VK_LBUTTON; keyList[5] = KeyNames.VK_RBUTTON; keyList[6] = KeyNames.VK_MBUTTON;
                _keys.Poll(keyList);
                info = Tick(s, now, dt);
                error = null;
            }
            catch (Exception ex)
            {
                error = ex.Message;
            }

            statTicks++;
            if (now - statStart >= freq)
            {
                double span = (now - statStart) / (double)freq;
                tickRate = statTicks / span;
                writesRate = (_engine.CursorWrites - writesAtStatStart) / span;
                writesAtStatStart = _engine.CursorWrites;
                statTicks = 0;
                statStart = now;
            }

            if (now - lastPublish >= freq / 30)
            {
                lastPublish = now;
                _status = new EngineStatus
                {
                    State = info.State,
                    Target = info.Target,
                    Enabled = _enabled,
                    DcsRunning = _game.Running,
                    TickRate = tickRate,
                    HighResTimer = timer.IsHighResolution,
                    Yaw = _engine.Yaw,
                    Pitch = _engine.Pitch,
                    OmegaYaw = _engine.OmegaYaw,
                    OmegaPitch = _engine.OmegaPitch,
                    OutYaw = info.OutYaw,
                    OutPitch = info.OutPitch,
                    OutRoll = info.OutRoll,
                    Anim = _engine.Anim,
                    Telemetry = _fov.Telemetry(0.5),
                    CursorU = info.U,
                    CursorV = info.V,
                    Rect = info.Rect,
                    Fov = info.Fov,
                    Focal = info.Focal,
                    FovSource = info.FovSource ?? "",
                    GameFov = _fov.FreshFov(2.0),
                    GameCamera = _fov.Camera,
                    CameraDistance = _fov.CameraDistance,
                    GameFovReason = _fov.FovReason,
                    GameDataFresh = _fov.IsFresh(2.0),
                    FovPackets = _fov.Packets,
                    FovError = _fov.Error,
                    SendError = _sender.Error,
                    CursorWritesPerSec = writesRate,
                    Error = error,
                };
            }
        }

        _clip.Release();
    }

    private struct TickInfo
    {
        public EngineState State;
        public TargetKind Target;
        public ScreenRect Rect;
        public double Fov, Focal, U, V, OutYaw, OutPitch, OutRoll;
        public string? FovSource;
    }

    private TickInfo Tick(Settings s, long now, double dt)
    {
        var info = new TickInfo();
        _cursor = s.CursorMethod == CursorMethod.MouseInput ? _injectedCursor : _systemCursor;

        // --- цель: окно DCS или симулятор на переднем плане ---
        _game.ScanProcesses(now);
        IntPtr fg = Native.GetForegroundWindow();
        var sim = _sim;
        if (sim != null && (fg == sim.Hwnd || SimAlwaysTarget) && !sim.Rect.IsEmpty)
        {
            info.Target = TargetKind.Simulator;
            info.Rect = sim.Rect;
            info.Fov = sim.Fov;
            info.Focal = ViewMath.FocalFromFov(sim.Rect.Width, sim.Fov);
            info.FovSource = "sim";
        }
        else if (_game.IsDcsWindow(fg))
        {
            info.Rect = _game.ClientRect(fg, now);
            if (!info.Rect.IsEmpty)
            {
                info.Target = TargetKind.Dcs;
                double gameFov = s.UseGameFov ? _fov.FreshFov(2.0) : double.NaN;
                info.Fov = double.IsNaN(gameFov) ? s.ManualFov : gameFov;
                info.FovSource = double.IsNaN(gameFov) ? "manual" : "game";
                info.Focal = s.Focal(info.Rect, info.Fov);
            }
        }

        // --- команды и клавиши ---
        while (_commands.TryDequeue(out var c))
            HandleCommand(c.Cmd, c.Arg, s, info);

        var external = _external;
        if (_keys.Pressed(s.ToggleKey))
        {
            if (external != null) _externalCancel = true;
            else if (_cal != null) CancelCal(Loc.T("Osd_CalCancelled"));
            else if (_sway != null) { _sway = null; Osd(Loc.T("Osd_SwayStopped")); }
            else SetEnabledInternal(!_enabled);
        }
        if (_keys.Pressed(s.RecenterKey) && _enabled && _cal == null && _sway == null)
            BeginRecenter(s, info);

        var dyn = s.ToDynParams();
        StepKind kind = StepKind.Hold;
        double argYaw = 0, argPitch = 0;
        bool compensate = true;

        var (cx, cy) = _cursor.Get();
        bool mouseHeld = _keys.Down(KeyNames.VK_LBUTTON) || _keys.Down(KeyNames.VK_RBUTTON) || _keys.Down(KeyNames.VK_MBUTTON);

        if (info.Target == TargetKind.None)
        {
            info.State = _enabled ? EngineState.NoTarget : EngineState.Off;
        }
        else if (external != null)
        {
            info.State = EngineState.Calibrating;
            kind = StepKind.SetPose;
            argYaw = external.Yaw;
            argPitch = external.Pitch;
            compensate = false;
        }
        else if (_cal != null)
        {
            info.State = EngineState.Calibrating;
            _cal.Tick(this, s, info, dt, cx, cy, out kind, out argYaw, out argPitch);
            compensate = false;
        }
        else if (_sway != null)
        {
            info.State = EngineState.Sway;
            _sway.T += dt;
            double a = _sway.Amplitude * Math.Sin(2 * Math.PI * _sway.T / _sway.Period);
            kind = StepKind.SetPose;
            argYaw = _sway.BaseYaw + (_sway.Axis == CalAxis.Yaw ? a : 0);
            argPitch = _sway.BasePitch + (_sway.Axis == CalAxis.Pitch ? a : 0);
            compensate = true;
        }
        else if (!_enabled)
        {
            info.State = EngineState.Off;
        }
        else if (_recentering)
        {
            info.State = EngineState.Recentering;
            kind = StepKind.DriveTo;
            argYaw = 0;
            argPitch = s.PitchOffset;
            if (Math.Abs(_engine.Yaw) < 0.05 && Math.Abs(_engine.Pitch - s.PitchOffset) < 0.05)
            {
                _recentering = false;
                kind = StepKind.Hold;
            }
        }
        else if (s.PauseOutsideCockpit && info.Target == TargetKind.Dcs && IsOutsideCockpit())
        {
            info.State = EngineState.OutsideCockpit;
        }
        else if (_keys.Down(s.FreezeKey) || (mouseHeld && s.MouseButtonMode == MouseButtonMode.Freeze))
        {
            info.State = EngineState.Frozen;
        }
        else if (mouseHeld && s.MouseButtonMode == MouseButtonMode.FreeCursor)
        {
            // Кнопка мыши зажата: курсор только ваш, камера плавно гасит скорость, анимации идут.
            info.State = EngineState.CursorFree;
            kind = StepKind.Coast;
        }
        else if (!info.Rect.Contains(cx, cy))
        {
            info.State = EngineState.CursorOutside;
        }
        else
        {
            info.State = EngineState.Active;
            kind = StepKind.Follow;
        }

        // --- ограничение курсора окном DCS ---
        bool confine = s.ConfineCursor && info.Target == TargetKind.Dcs && _enabled &&
                       info.State is EngineState.Active or EngineState.Frozen or EngineState.CursorFree or EngineState.Recentering
                           or EngineState.CursorOutside or EngineState.Sway or EngineState.Calibrating;
        if (confine) _clip.Apply(info.Rect, now, Stopwatch.Frequency / 4);
        else _clip.Release();

        // --- шаг ---
        // --- живая голова ---
        HeadOffset anim = default;
        if (external != null)
            anim = new HeadOffset(0, 0, external.Roll);
        else if (s.AnimEnabled && info.State is EngineState.Active or EngineState.Recentering or EngineState.CursorFree)
            anim = _animator.Update(dt, _engine.Yaw, _engine.Pitch, _fov.Telemetry(0.5),
                s.AnimIdle, s.AnimLookTilt, s.AnimGForce, s.AnimShake, s.RollCalibrated);
        else if (info.State is EngineState.Sway or EngineState.Calibrating)
            anim = default;
        else
            anim = _engine.Anim; // пауза: анимации замирают, после паузы продолжатся с того же места

        var r = _engine.Step(_cursor, dt, info.Rect, info.Focal, dyn, kind, argYaw, argPitch, compensate, anim);
        info.U = r.CursorU;
        info.V = r.CursorV;
        // Ступенчатые повороты автокалибровки — без упреждения (иначе всплеск скорости → рывок в игре).
        if (external != null) _engine.StopMotion();

        // --- вывод ---
        var ar = _engine.AnimRate;
        var (oy, op, or) = s.ToOutput(_engine.TotalYaw, _engine.TotalPitch, _engine.Roll,
            _engine.OmegaYaw + ar.Yaw, _engine.OmegaPitch + ar.Pitch, ar.Roll);
        info.OutYaw = oy;
        info.OutPitch = op;
        info.OutRoll = or;
        _sender.Send(s.OpentrackHost, s.OpentrackPort, oy, op, or);

        double lead = s.LeadMs / 1000.0;
        History.Add(now, _engine.TotalYaw + (_engine.OmegaYaw + ar.Yaw) * lead, _engine.TotalPitch + (_engine.OmegaPitch + ar.Pitch) * lead,
            _engine.Roll + ar.Roll * lead);
        return info;
    }

    private const double CockpitMaxDistance = 6.0;

    private bool IsOutsideCockpit()
    {
        if (!_fov.IsFresh(2.0)) return false;
        // Вид из кабины: камера в паре метров от своего самолёта. Внешние виды (F2, F10…) — дальше.
        double dist = _fov.CameraDistance;
        if (!double.IsNaN(dist)) return dist > CockpitMaxDistance;
        var cam = _fov.Camera;
        return !string.IsNullOrEmpty(cam) && !cam.Contains("Cockpit", StringComparison.OrdinalIgnoreCase);
    }

    private void HandleCommand(Cmd cmd, object? arg, Settings s, in TickInfo info)
    {
        switch (cmd)
        {
            case Cmd.SetEnabled: SetEnabledInternal((bool)arg!); break;
            case Cmd.Recenter: BeginRecenter(s, info); break;
            case Cmd.StartSway:
                _cal = null;
                _osdPersistent = null;
                _sway = new SwayRun((CalAxis)arg!, _engine.Yaw, _engine.Pitch);
                Osd(Loc.F("Osd_Sway", KeyNames.Name(s.ToggleKey)));
                break;
            case Cmd.StopSway: _sway = null; break;
            case Cmd.StartCalibration:
                _sway = null;
                _recentering = false;
                _cal = new CalibrationRun(s.PitchOffset);
                break;
            case Cmd.CancelCalibration: CancelCal(Loc.T("Osd_CalCancelled")); break;
            case Cmd.ResetPose: _engine.ResetPose(0, s.PitchOffset); break;
        }
    }

    private void SetEnabledInternal(bool on)
    {
        _enabled = on;
        _recentering = false;
        if (!on) _clip.Release();
        Osd(Loc.T(on ? "Osd_On" : "Osd_Off"));
    }

    private void BeginRecenter(Settings s, in TickInfo info)
    {
        if (info.Target == TargetKind.None)
            return;
        _recentering = true;
        _engine.StopMotion();
        _cursor.Set((int)Math.Round(info.Rect.CenterX), (int)Math.Round(info.Rect.CenterY));
    }

    private void CancelCal(string msg)
    {
        _cal = null;
        _osdPersistent = null;
        Osd(msg);
    }

    internal void Osd(string msg) => _osdMessages.Enqueue(msg);
    internal void SetOsdPersistent(string? msg) => _osdPersistent = msg;

    internal void FinishCalibration(CalibrationOutcome outcome)
    {
        _calibrationOutcome = outcome;
        _cal = null;
        _osdPersistent = null;
        Osd(Loc.T("Osd_CalDone"));
    }

    public void Dispose()
    {
        _stop = true;
        _thread?.Join(1000);
        _clip.Release();
        _sender.Dispose();
        _fov.Dispose();
    }

    // ------------------------------------------------------------------

    private sealed class SwayRun
    {
        public SwayRun(CalAxis axis, double baseYaw, double basePitch)
        {
            Axis = axis;
            BaseYaw = baseYaw;
            BasePitch = basePitch;
        }

        public CalAxis Axis { get; }
        public double BaseYaw { get; }
        public double BasePitch { get; }
        public double Amplitude { get; } = 10;
        public double Period { get; } = 3;
        public double T { get; set; }
    }

    /// <summary>
    /// Мастер «три клика» на каждую ось. Камера поворачивается программой на известный
    /// модельный угол без компенсации курсора; пользователь каждый раз наводит курсор на ту же точку.
    /// </summary>
    private sealed class CalibrationRun
    {
        private enum Phase { GoBase, WaitMark, Move, Done }

        private readonly double _baseYaw;
        private readonly double _basePitch;
        private CalAxis _axis = CalAxis.Yaw;
        private Phase _phase = Phase.GoBase;
        private int _mark;
        private readonly double[] _deltas = new double[3];
        private readonly List<CalMark> _yawMarks = new();
        private readonly List<CalMark> _pitchMarks = new();
        private double _cur;          // текущий модельный поворот по оси
        private double _moveFrom, _moveTo, _moveT;
        private const double MoveDuration = 0.7;
        private double _gameFov = double.NaN;
        private ScreenRect _rect;
        private TargetKind _target;

        public CalibrationRun(double pitchOffset)
        {
            _baseYaw = 0;
            _basePitch = pitchOffset;
        }

        public void Tick(EngineHost host, Settings s, in TickInfo info, double dt, int cx, int cy,
            out StepKind kind, out double yaw, out double pitch)
        {
            var e = host._engine;
            string key = KeyNames.Name(s.MarkKey);
            yaw = _baseYaw;
            pitch = _basePitch;

            switch (_phase)
            {
                case Phase.GoBase:
                    kind = StepKind.DriveTo;
                    host.SetOsdPersistent(Loc.T("Osd_CalReturning"));
                    if (Math.Abs(e.Yaw - _baseYaw) < 0.05 && Math.Abs(e.Pitch - _basePitch) < 0.05)
                    {
                        _phase = Phase.WaitMark;
                        _mark = 0;
                        _cur = 0;
                        Prompt(host, key);
                    }
                    return;

                case Phase.Move:
                {
                    _moveT += dt;
                    double a = Math.Min(1, _moveT / MoveDuration);
                    a = a * a * (3 - 2 * a);
                    _cur = _moveFrom + (_moveTo - _moveFrom) * a;
                    kind = StepKind.SetPose;
                    Apply(out yaw, out pitch);
                    if (_moveT >= MoveDuration)
                    {
                        _cur = _moveTo;
                        if (_axis == CalAxis.Pitch && _pitchMarks.Count == 3 && Math.Abs(_cur) < 1e-9)
                        {
                            Complete(host);
                            return;
                        }
                        _phase = Phase.WaitMark;
                        Prompt(host, key);
                    }
                    return;
                }

                case Phase.WaitMark:
                    kind = StepKind.SetPose;
                    Apply(out yaw, out pitch);
                    if (host._keys.Pressed(s.MarkKey))
                        OnMark(host, s, info, cx, cy, key);
                    return;

                default:
                    kind = StepKind.Hold;
                    return;
            }
        }

        private void Apply(out double yaw, out double pitch)
        {
            yaw = _baseYaw + (_axis == CalAxis.Yaw ? _cur : 0);
            pitch = _basePitch + (_axis == CalAxis.Pitch ? _cur : 0);
        }

        private void OnMark(EngineHost host, Settings s, in TickInfo info, int cx, int cy, string key)
        {
            double u = cx - info.Rect.CenterX;
            double v = info.Rect.CenterY - cy;
            var list = _axis == CalAxis.Yaw ? _yawMarks : _pitchMarks;
            list.Add(new CalMark(_cur, u, v));
            _rect = info.Rect;
            _target = info.Target;
            if (!double.IsNaN(host._fov.FreshFov(2.0))) _gameFov = host._fov.FreshFov(2.0);
            Native.MessageBeep(0);

            if (_mark == 0)
            {
                double offset = _axis == CalAxis.Yaw ? u : v;
                double half = (_axis == CalAxis.Yaw ? info.Rect.Width : info.Rect.Height) / 2.0;
                double span = CalibrationSolver.SuggestSpan(offset, half, info.Focal);
                double maxSpan = _axis == CalAxis.Yaw ? 60 : 40;
                span = Math.Clamp(span, -maxSpan, maxSpan);
                _deltas[0] = 0;
                _deltas[1] = span * 0.45;
                _deltas[2] = span;
            }

            _mark++;
            if (_mark < 3)
            {
                StartMove(_deltas[_mark]);
                return;
            }

            // Ось закончена: вернуться в исходную позу.
            if (_axis == CalAxis.Yaw)
            {
                StartMove(0);
                _axis = CalAxis.Yaw; // движение назад ещё по yaw
                _switchToPitchAfterMove = true;
            }
            else
            {
                StartMove(0);
            }
        }

        private bool _switchToPitchAfterMove;

        private void StartMove(double to)
        {
            _moveFrom = _cur;
            _moveTo = to;
            _moveT = 0;
            _phase = Phase.Move;
        }

        private void Prompt(EngineHost host, string key)
        {
            if (_switchToPitchAfterMove)
            {
                _switchToPitchAfterMove = false;
                _axis = CalAxis.Pitch;
                _mark = 0;
                _cur = 0;
            }

            int step = (_axis == CalAxis.Yaw ? 0 : 3) + _mark + 1;
            string text = _mark == 0
                ? (_axis == CalAxis.Yaw
                    ? Loc.F("Osd_CalYaw0", step, key)
                    : Loc.F("Osd_CalPitch0", step, key))
                : Loc.F("Osd_CalNext", step, key);
            host.SetOsdPersistent(text + Loc.F("Osd_CancelHint", KeyNames.Name(host._settings.ToggleKey)));
        }

        private void Complete(EngineHost host)
        {
            _phase = Phase.Done;
            var ry = CalibrationSolver.Solve(_yawMarks, CalAxis.Yaw, _baseYaw, _basePitch);
            var rp = CalibrationSolver.Solve(_pitchMarks, CalAxis.Pitch, _baseYaw, _basePitch);
            Native.MessageBeep(0x40);
            host.FinishCalibration(new CalibrationOutcome(ry, rp, _yawMarks.ToArray(), _pitchMarks.ToArray(), _gameFov, _rect, _target));
        }
    }
}
