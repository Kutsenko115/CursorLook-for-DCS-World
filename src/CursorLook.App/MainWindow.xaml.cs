using System.ComponentModel;
using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Threading;
using CursorLook.App.Platform;
using CursorLook.Core;
using Microsoft.Win32;

namespace CursorLook.App;

public partial class MainWindow : Window
{
    private readonly Settings _settings;
    private readonly EngineHost _engine;
    private readonly OsdWindow _osd = new();
    private SimWindow? _sim;

    private readonly DispatcherTimer _uiTimer = new() { Interval = TimeSpan.FromMilliseconds(33) };
    private readonly DispatcherTimer _saveTimer = new() { Interval = TimeSpan.FromSeconds(1) };
    private readonly DispatcherTimer _slowTimer = new() { Interval = TimeSpan.FromSeconds(1) };
    private readonly DispatcherTimer _keyTimer = new() { Interval = TimeSpan.FromMilliseconds(15) };

    private string? _transientOsd;
    private DateTime _transientUntil;

    private Button? _assignButton;
    private bool _assignWaitRelease;
    private bool _suppressCombo;

    private CalibrationOutcome? _pendingCal;
    private string? _opentrackWarning;
    private string _page = "Overview";
    private string? _footerOverride;

    // мини-схема
    private readonly Rectangle _mmScreen = new() { Stroke = new SolidColorBrush(Color.FromArgb(0x90, 0xff, 0xff, 0xff)), StrokeThickness = 1, RadiusX = 3, RadiusY = 3 };
    private readonly Line _mmCrossH = new() { Stroke = new SolidColorBrush(Color.FromArgb(0x50, 0xff, 0xff, 0xff)) };
    private readonly Line _mmCrossV = new() { Stroke = new SolidColorBrush(Color.FromArgb(0x50, 0xff, 0xff, 0xff)) };
    private readonly Line _mmVel = new() { Stroke = Brushes.Orange, StrokeThickness = 2.5, StrokeEndLineCap = PenLineCap.Round };
    private readonly Ellipse _mmCursor = new() { Width = 10, Height = 10, Fill = new SolidColorBrush(Color.FromRgb(0x6C, 0xCB, 0x5F)) };
    private readonly Ellipse _mmZone = new()
    {
        Stroke = new SolidColorBrush(Color.FromArgb(0xa0, 0x60, 0xcd, 0xff)), StrokeThickness = 1,
        StrokeDashArray = new DoubleCollection { 4, 3 }, Fill = new SolidColorBrush(Color.FromArgb(0x18, 0x60, 0xcd, 0xff)),
    };

    public MainWindow(Settings settings)
    {
        _settings = settings;
        InitializeComponent();
        DataContext = _settings;

        _engine = new EngineHost(_settings);
        _engine.Start();

        _settings.PropertyChanged += OnSettingChanged;
        _saveTimer.Tick += (_, _) => { _saveTimer.Stop(); SaveSettings(); };
        _uiTimer.Tick += (_, _) => UiTick();
        _slowTimer.Tick += (_, _) => SlowTick();
        _keyTimer.Tick += (_, _) => KeyAssignTick();

        MiniMap.Children.Add(_mmScreen);
        MiniMap.Children.Add(_mmZone);
        MiniMap.Children.Add(_mmCrossH);
        MiniMap.Children.Add(_mmCrossV);
        MiniMap.Children.Add(_mmVel);
        MiniMap.Children.Add(_mmCursor);

        _suppressCombo = true;
        LanguageBox.SelectedIndex = Loc.Lang == "ru" ? 0 : 1;
        _suppressCombo = false;
        Loc.Changed += OnLanguageChanged;

        NavList.SelectedIndex = 0;
        RefreshDerived();
        Loaded += (_, _) =>
        {
            _uiTimer.Start();
            _slowTimer.Start();
            SlowTick();
        };
        Closing += OnClosing;
    }

    // ------------------------------------------------------------------ навигация и язык

    private void Nav_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (NavList.SelectedItem is not ListBoxItem item) return;
        _page = (string)item.Tag;
        foreach (var p in new FrameworkElement[] { PageOverview, PageMotion, PageHead, PageCalibration, PageGeometry, PageControls, PageSetup })
            p.Visibility = p.Name == "Page" + _page ? Visibility.Visible : Visibility.Collapsed;
        UpdatePageHeader();
        PageScroll.ScrollToTop();
    }

    private void Navigate(string page)
    {
        foreach (ListBoxItem item in NavList.Items)
            if ((string)item.Tag == page) { NavList.SelectedItem = item; return; }
    }

    private void UpdatePageHeader()
    {
        PageTitle.Text = Loc.T($"Page_{_page}_T");
        PageSubtitle.Text = Loc.T($"Page_{_page}_S");
    }

    private void Language_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (_suppressCombo || LanguageBox.SelectedItem is not ComboBoxItem item) return;
        var lang = (string)item.Tag;
        if (lang == Loc.Lang) return;
        _settings.Language = lang;
        Loc.Set(lang);
    }

    private void OnLanguageChanged()
    {
        UpdatePageHeader();
        RefreshDerived();
        foreach (var cb in new[] { FovAxisBox, MouseModeBox, CursorMethodBox })
            RefreshComboText(cb);
        AutoCalStatus.Text = "";
        SlowTick();
    }

    /// <summary>ComboBox не перерисовывает выбранный элемент при смене текста — переизбираем.</summary>
    private void RefreshComboText(ComboBox cb)
    {
        int i = cb.SelectedIndex;
        _suppressCombo = true;
        cb.SelectedIndex = -1;
        cb.SelectedIndex = i;
        _suppressCombo = false;
    }

    // ------------------------------------------------------------------ настройки

    private void OnSettingChanged(object? sender, PropertyChangedEventArgs e)
    {
        _engine.UpdateSettings(_settings);
        _saveTimer.Stop();
        _saveTimer.Start();
        RefreshDerived();
    }

    private void RefreshDerived()
    {
        TauText.Text = _settings.Smoothness > 0 ? Loc.F("Mv_Tau", _settings.EffectiveTau * 1000) : Loc.T("Mv_TauOff");

        _suppressCombo = true;
        FovAxisBox.SelectedIndex = _settings.FovAxis == FovAxis.Horizontal ? 0 : 1;
        CursorMethodBox.SelectedIndex = _settings.CursorMethod == CursorMethod.MouseInput ? 0 : 1;
        MouseModeBox.SelectedIndex = (int)_settings.MouseButtonMode;
        _suppressCombo = false;

        var ds = _settings.DepthSamples;
        var near = ds.Where(d => d.W > 0.6).ToList();
        DepthInfo.Text = ds.Count == 0
            ? Loc.T("Geo_DepthEmpty")
            : Loc.F("Geo_DepthFmt", near.Count,
                near.Count > 0 ? Loc.F("Geo_DepthRange", near.Min(d => 1 / d.W), near.Max(d => 1 / d.W)) : "",
                ds.Count - near.Count);

        if (_assignButton == null)
        {
            KeyToggle.Content = KeyNames.Name(_settings.ToggleKey);
            KeyFreeze.Content = KeyNames.Name(_settings.FreezeKey);
            KeyRecenter.Content = KeyNames.Name(_settings.RecenterKey);
            KeyMark.Content = KeyNames.Name(_settings.MarkKey);
        }

        CalHelp.Text = Loc.F("Cal_ManualHelp", KeyNames.Name(_settings.MarkKey), KeyNames.Name(_settings.ToggleKey));
        KeysSummary.Text = Loc.F("Ov_KeysFmt", KeyNames.Name(_settings.ToggleKey), KeyNames.Name(_settings.FreezeKey),
            KeyNames.Name(_settings.RecenterKey), Loc.T(_settings.MouseButtonMode switch
            {
                MouseButtonMode.FreeCursor => "Ov_MouseFree",
                MouseButtonMode.KeepFollowing => "Ov_MouseKeep",
                _ => "Ov_MouseFreeze",
            }));
        UpdateFooter();
    }

    private void UpdateFooter() => FooterText.Text = _footerOverride ?? Loc.F("Footer_Settings", App.SettingsPath);

    private void SetFooter(string text)
    {
        _footerOverride = text;
        UpdateFooter();
    }

    private void SaveSettings()
    {
        try { _settings.Save(App.SettingsPath); }
        catch (Exception ex) { SetFooter(Loc.F("Footer_SaveErr", ex.Message)); }
    }

    private void DepthReset_Click(object sender, RoutedEventArgs e) => _settings.DepthSamples = new List<DepthSample>();

    private void MouseMode_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (!_suppressCombo && MouseModeBox.SelectedItem is ComboBoxItem item && Enum.TryParse<MouseButtonMode>((string)item.Tag, out var m))
            _settings.MouseButtonMode = m;
    }

    private void CursorMethod_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (!_suppressCombo && CursorMethodBox.SelectedItem is ComboBoxItem item && Enum.TryParse<CursorMethod>((string)item.Tag, out var m))
            _settings.CursorMethod = m;
    }

    private void FovAxis_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (!_suppressCombo && FovAxisBox.SelectedItem is ComboBoxItem item && Enum.TryParse<FovAxis>((string)item.Tag, out var axis))
            _settings.FovAxis = axis;
    }

    // ------------------------------------------------------------------ статус

    private void UiTick()
    {
        var st = _engine.Status;
        UpdateState(st);
        UpdateInfo(st);
        UpdateMiniMap(st);
        UpdateOsd(st);

        var cal = _engine.TakeCalibrationOutcome();
        if (cal != null)
            ShowCalibration(cal);
    }

    private Brush Res(string key) => (Brush)FindResource(key);

    private void UpdateState(EngineStatus st)
    {
        string toggle = KeyNames.Name(_settings.ToggleKey);
        (string text, string reason, string brush) = st.State switch
        {
            EngineState.Off => (Loc.T("St_Off"), Loc.F("St_Off_R", toggle), ""),
            EngineState.NoTarget => (Loc.T("St_Wait"), Loc.T(st.DcsRunning ? "St_Wait_NoFocus" : "St_Wait_NoDcs"), "WarnBrush"),
            EngineState.Active => (Loc.T("St_Active"), Loc.T(st.Target == TargetKind.Simulator ? "St_Active_Sim" : "St_Active_R"), "OkBrush"),
            EngineState.CursorFree => (Loc.T("St_Free"), Loc.T("St_Free_R"), "InfoBrush"),
            EngineState.Frozen => (Loc.T("St_Pause"), Loc.T("St_Frozen_R"), "WarnBrush"),
            EngineState.Recentering => (Loc.T("St_Recenter"), Loc.T("St_Recenter_R"), "InfoBrush"),
            EngineState.OutsideCockpit => (Loc.T("St_Pause"), double.IsNaN(st.CameraDistance)
                ? Loc.F("St_Outside_R", st.GameCamera) : Loc.F("St_OutsideDist_R", st.CameraDistance), "WarnBrush"),
            EngineState.CursorOutside => (Loc.T("St_Pause"), Loc.T("St_CursorOut_R"), "WarnBrush"),
            EngineState.Sway => (Loc.T("St_Sway"), Loc.F("St_Sway_R", toggle), "InfoBrush"),
            EngineState.Calibrating => (Loc.T("St_Cal"), _engine.OsdPersistent ?? "", "InfoBrush"),
            _ => ("—", "", ""),
        };
        var fill = brush == "" ? Brushes.Gray : Res(brush);
        StateText.Text = text;
        StateReason.Text = st.Error != null ? Loc.F("Err_Engine", st.Error) : reason;
        StateDot.Fill = fill;
        NavStateText.Text = text;
        NavStateDot.Fill = fill;

        string toggleText = Loc.T(st.Enabled ? "Btn_Disable" : "Btn_Enable");
        ToggleText.Text = toggleText;
        NavToggleText.Text = toggleText;

        WarningText.Text = _opentrackWarning ?? "";
        WarningBox.Visibility = _opentrackWarning != null ? Visibility.Visible : Visibility.Collapsed;
    }

    private void UpdateInfo(EngineStatus st)
    {
        InfoTarget.Text = st.Target switch
        {
            TargetKind.Dcs => $"DCS  {st.Rect.Width}×{st.Rect.Height} @ {st.Rect.Left},{st.Rect.Top}",
            TargetKind.Simulator => Loc.F("Info_TargetSim", st.Rect.Width, st.Rect.Height),
            _ => st.DcsRunning ? Loc.T("Info_TargetBg") : Loc.T("Info_None"),
        };
        string degS = Loc.T("Unit_DegPerSec"), px = Loc.T("Unit_Px");
        InfoPose.Text = $"yaw {st.Yaw,7:F2}°  pitch {st.Pitch,6:F2}°   ω {Math.Sqrt(st.OmegaYaw * st.OmegaYaw + st.OmegaPitch * st.OmegaPitch),5:F0}{degS}";
        InfoOut.Text = $"yaw {st.OutYaw,7:F2}°  pitch {st.OutPitch,6:F2}°  roll {st.OutRoll,6:F2}°" +
                       (st.SendError != null ? Loc.F("Info_SendErr", st.SendError) : "");
        InfoCursor.Text = st.Target == TargetKind.None ? "—" : $"{st.CursorU,6:F0}, {st.CursorV,5:F0} {px}";
        InfoFov.Text = st.Target == TargetKind.None
            ? (double.IsNaN(st.GameFov) ? "—" : Loc.F("Info_FovGame", st.GameFov))
            : $"{st.Fov:F1}° ({Loc.T("FovSrc_" + st.FovSource)}),  f = {st.Focal:F0} {px}";
        InfoGame.Text = st.FovError != null
            ? st.FovError
            : st.GameDataFresh
                ? Loc.F("Info_HookData", double.IsNaN(st.GameFov)
                      ? Loc.T("Info_HookNoFov") + (st.GameFovReason != null ? $" ({st.GameFovReason})" : "")
                      : st.GameFov.ToString("F1") + "°") +
                  (double.IsNaN(st.CameraDistance) ? "" : Loc.F("Info_HookCamDist", st.CameraDistance))
                : Loc.T(st.FovPackets > 0 ? "Info_HookStopped" : "Info_HookNone");
        InfoEngine.Text = Loc.F("Info_EngineFmt", st.TickRate, st.HighResTimer ? "" : Loc.T("Info_TimerStd"), st.CursorWritesPerSec);

        if (_page == "Head")
        {
            var tel = st.Telemetry;
            AnimStatus.Text =
                Loc.F("Hd_StatusOffset", st.Anim.Yaw, st.Anim.Pitch, st.Anim.Roll) + "\n" +
                (tel.Valid
                    ? Loc.F("Hd_StatusTel", tel.Gy, tel.Gx, tel.Gz, tel.Ias * 3.6, tel.Aoa, tel.OnGround ? Loc.T("Hd_OnGround") : "")
                    : Loc.T("Hd_StatusNoTel")) + "\n" +
                (_settings.RollCalibrated
                    ? Loc.F("Hd_RollOk", _settings.RollGain, _settings.InvertRoll ? Loc.T("Inverted") : "")
                    : Loc.T("Hd_RollNo"));
        }

        if (_page == "Geometry")
            GameFovText.Text = double.IsNaN(st.GameFov) ? Loc.T("Geo_GameFovNone") : Loc.F("Geo_GameFovNow", st.GameFov);
    }

    private void UpdateMiniMap(EngineStatus st)
    {
        double cw = MiniMap.Width, ch = MiniMap.Height;
        double aspect = st.Rect.IsEmpty ? 16.0 / 9.0 : st.Rect.Width / (double)st.Rect.Height;
        double w = cw - 8, h = w / aspect;
        if (h > ch - 8) { h = ch - 8; w = h * aspect; }
        double left = (cw - w) / 2, top = (ch - h) / 2, cx = cw / 2, cy = ch / 2;
        _mmScreen.Width = w;
        _mmScreen.Height = h;
        Canvas.SetLeft(_mmScreen, left);
        Canvas.SetTop(_mmScreen, top);
        _mmCrossH.X1 = cx - 8; _mmCrossH.X2 = cx + 8; _mmCrossH.Y1 = _mmCrossH.Y2 = cy;
        _mmCrossV.Y1 = cy - 8; _mmCrossV.Y2 = cy + 8; _mmCrossV.X1 = _mmCrossV.X2 = cx;

        // Свободная зона — в долях схемы экрана, видна и без DCS.
        var unit = new ScreenRect(0, 0, (int)Math.Round(w * 100), (int)Math.Round(h * 100));
        var (zrx, zry) = FreeZone.Radii(unit, _settings.FreeZone / 100.0, _settings.FreeZoneStretch);
        _mmZone.Width = 2 * zrx / 100;
        _mmZone.Height = 2 * zry / 100;
        Canvas.SetLeft(_mmZone, cx - zrx / 100);
        Canvas.SetTop(_mmZone, cy - zry / 100);
        _mmZone.Visibility = _settings.FreeZone > 0 ? Visibility.Visible : Visibility.Hidden;

        double scale = st.Rect.IsEmpty ? 0 : w / st.Rect.Width;
        double pxx = Math.Clamp(cx + st.CursorU * scale, left, left + w);
        double pyy = Math.Clamp(cy - st.CursorV * scale, top, top + h);
        Canvas.SetLeft(_mmCursor, pxx - 5);
        Canvas.SetTop(_mmCursor, pyy - 5);
        _mmCursor.Visibility = st.Target == TargetKind.None ? Visibility.Hidden : Visibility.Visible;

        const double velScale = 0.4;
        _mmVel.X1 = cx; _mmVel.Y1 = cy;
        _mmVel.X2 = cx + Math.Clamp(st.OmegaYaw * velScale, -w / 2, w / 2);
        _mmVel.Y2 = cy - Math.Clamp(st.OmegaPitch * velScale, -h / 2, h / 2);
    }

    private void UpdateOsd(EngineStatus st)
    {
        while (_engine.TryDequeueOsd(out var msg))
        {
            _transientOsd = msg;
            _transientUntil = DateTime.Now.AddSeconds(1.6);
        }
        if (_transientOsd != null && DateTime.Now > _transientUntil)
            _transientOsd = null;

        string? text = _engine.OsdPersistent ?? _transientOsd;
        bool show = _settings.ShowOsd && text != null && st.Target != TargetKind.None;
        _osd.ShowText(show ? text : null, st.Rect);
    }

    // ------------------------------------------------------------------ готовность (раз в секунду)

    private void SlowTick()
    {
        var st = _engine.Status;
        var ot = OpentrackProfile.Inspect();
        bool smooth = GameWindow.IsProcessRunning("SmoothHead");
        var dirs = DcsScriptInstaller.FindDcsWriteDirs();
        bool hookInstalled = dirs.Any(DcsScriptInstaller.IsInstalled);
        bool hookOutdated = dirs.Any(DcsScriptInstaller.IsOutdated);
        string problems = string.Join("; ", ot.Problems);

        _opentrackWarning = ot.Running && ot.Problems.Count > 0 ? Loc.F("Warn_Ot", ot.Profile, problems) : null;

        // --- текст на странице «DCS и opentrack» ---
        var sb = new StringBuilder();
        sb.AppendLine(!ot.Running ? Loc.T("Set_St_OtOff")
            : ot.Problems.Count == 0 ? Loc.F("Set_St_OtOk", ot.Profile ?? "?")
            : Loc.F("Set_St_OtBad", ot.Profile, problems));
        if (smooth) sb.AppendLine(Loc.T("Set_St_Smooth"));
        if (dirs.Count == 0) sb.AppendLine(Loc.T("Set_St_NoDcsDir"));
        foreach (var d in dirs)
        {
            string state = !DcsScriptInstaller.IsInstalled(d) ? Loc.T("Hook_NotInstalled")
                : DcsScriptInstaller.IsOutdated(d) ? Loc.T("Hook_Outdated") : Loc.T("Hook_Installed");
            sb.AppendLine(Loc.F("Set_St_Hook", state, d));
        }
        sb.Append(Loc.F("Set_St_FovRx", st.FovError ?? Loc.F("Set_St_FovPort", _settings.FovPort, st.FovPackets)));
        SetupStatus.Text = sb.ToString();

        // --- чек-лист на «Обзоре» ---
        Checklist.Children.Clear();
        if (!ot.Running) AddCheck(2, Loc.T("Chk_Ot"), Loc.T("Chk_Ot_Off"), "Setup");
        else if (ot.Problems.Count > 0) AddCheck(1, Loc.T("Chk_Ot"), Loc.F("Chk_Ot_Bad", ot.Profile, problems), "Setup");
        else AddCheck(0, Loc.T("Chk_Ot"), Loc.F("Chk_Ot_Ok", ot.Profile ?? "?"), null);

        if (!st.DcsRunning) AddCheck(1, Loc.T("Chk_Dcs"), Loc.T("Chk_Dcs_Off"), null);
        else AddCheck(0, Loc.T("Chk_Dcs"), Loc.T(st.Target == TargetKind.Dcs ? "Chk_Dcs_Focus" : "Chk_Dcs_Bg"), null);

        if (st.GameDataFresh && !double.IsNaN(st.GameFov)) AddCheck(0, Loc.T("Chk_Hook"), Loc.F("Chk_Hook_Data", st.GameFov), null);
        else if (!hookInstalled) AddCheck(2, Loc.T("Chk_Hook"), Loc.T("Chk_Hook_None"), "Setup");
        else if (hookOutdated) AddCheck(1, Loc.T("Chk_Hook"), Loc.T("Chk_Hook_Outdated"), "Setup");
        else AddCheck(1, Loc.T("Chk_Hook"), Loc.T("Chk_Hook_Wait"), null);

        int depthCount = _settings.DepthSamples.Count;
        if (depthCount > 0 && _settings.RollCalibrated)
            AddCheck(0, Loc.T("Chk_Cal"), Loc.F("Chk_Cal_Ok", depthCount), null);
        else if (depthCount > 0)
            AddCheck(1, Loc.T("Chk_Cal"), Loc.F("Chk_Cal_NoRoll", depthCount), "Calibration");
        else
            AddCheck(1, Loc.T("Chk_Cal"), Loc.T("Chk_Cal_No"), "Calibration");

        if (smooth) AddCheck(2, Loc.T("Chk_Smooth"), Loc.T("Chk_Smooth_R"), null);
    }

    /// <summary>Строка чек-листа: 0 — всё хорошо, 1 — внимание, 2 — проблема.</summary>
    private void AddCheck(int level, string title, string detail, string? page)
    {
        var row = new Grid { Margin = new Thickness(0, 0, 0, 12) };
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var icon = new TextBlock
        {
            Style = (Style)FindResource("Icon"),
            Text = level == 0 ? "\uE73E" : level == 1 ? "\uE7BA" : "\uE711",
            Foreground = Res(level == 0 ? "OkBrush" : level == 1 ? "WarnBrush" : "BadBrush"),
            FontSize = 16, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, 2, 12, 0),
        };
        row.Children.Add(icon);

        var text = new StackPanel();
        text.Children.Add(new TextBlock { Text = title, FontWeight = FontWeights.SemiBold });
        text.Children.Add(new TextBlock { Text = detail, TextWrapping = TextWrapping.Wrap, Opacity = 0.7, FontSize = 12.5, Margin = new Thickness(0, 1, 0, 0) });
        Grid.SetColumn(text, 1);
        row.Children.Add(text);

        if (page != null)
        {
            var btn = new Button { Content = Loc.T("Chk_Open"), Padding = new Thickness(10, 3, 10, 4), Margin = new Thickness(10, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
            btn.Click += (_, _) => Navigate(page);
            Grid.SetColumn(btn, 2);
            row.Children.Add(btn);
        }
        Checklist.Children.Add(row);
    }

    // ------------------------------------------------------------------ кнопки

    private void Toggle_Click(object sender, RoutedEventArgs e) => _engine.SetEnabled(!_engine.Status.Enabled);
    private void Recenter_Click(object sender, RoutedEventArgs e) => _engine.ResetPose();

    private void SwayYaw_Click(object sender, RoutedEventArgs e) => _engine.StartSway(CalAxis.Yaw);
    private void SwayPitch_Click(object sender, RoutedEventArgs e) => _engine.StartSway(CalAxis.Pitch);
    private void SwayStop_Click(object sender, RoutedEventArgs e) => _engine.StopSway();

    private void CalStart_Click(object sender, RoutedEventArgs e)
    {
        CalResultPanel.Visibility = Visibility.Collapsed;
        _pendingCal = null;
        _engine.StartCalibration();
    }

    private void CalCancel_Click(object sender, RoutedEventArgs e) => _engine.CancelCalibration();

    private void Sim_Click(object sender, RoutedEventArgs e) => OpenSimulator();

    public void OpenSimulator()
    {
        if (_sim == null)
        {
            _sim = new SimWindow(_engine);
            _sim.Closed += (_, _) => _sim = null;
            _sim.Show();
        }
        else
        {
            _sim.Activate();
        }
    }

    // ------------------------------------------------------------------ автокалибровка

    private CancellationTokenSource? _autoCts;
    private string? _autoBackup;

    private async void AutoCal_Click(object sender, RoutedEventArgs e)
    {
        if (_autoCts != null) return;
        _autoCts = new CancellationTokenSource();
        AutoCalButton.IsEnabled = false;
        AutoCalCancelButton.IsEnabled = true;
        AutoCalResult.Text = "";
        AutoCalResultBox.Visibility = Visibility.Collapsed;
        var progress = new Progress<string>(m => AutoCalStatus.Text = m);
        try
        {
            var o = await AutoCalibrator.RunAsync(_engine, _settings, progress, _autoCts.Token);
            if (o != null) ShowAutoResult(o);
        }
        catch (OperationCanceledException ex)
        {
            AutoCalStatus.Text = string.IsNullOrEmpty(ex.Message) || ex.Message.StartsWith("The operation") || ex.Message.StartsWith("Операция")
                ? Loc.T("Ac_Cancelled") : Loc.F("Ac_CancelledWhy", ex.Message);
        }
        catch (Exception ex)
        {
            AutoCalStatus.Text = Loc.F("Ac_Error", ex.Message);
            App.Log("autocal: " + ex);
        }
        finally
        {
            _autoCts.Dispose();
            _autoCts = null;
            AutoCalButton.IsEnabled = true;
            AutoCalCancelButton.IsEnabled = false;
        }
    }

    private void AutoCalCancel_Click(object sender, RoutedEventArgs e) => _autoCts?.Cancel();

    private void AutoCalRevert_Click(object sender, RoutedEventArgs e)
    {
        if (_autoBackup == null) return;
        _settings.CopyFrom(Settings.FromJson(_autoBackup));
        _autoBackup = null;
        AutoCalRevertButton.IsEnabled = false;
        AutoCalStatus.Text = Loc.T("Ac_Reverted");
    }

    private void ShowAutoResult(AutoCalOutcome o)
    {
        var r = o.Result;
        var sb = new StringBuilder();
        int near = r.Depth.Count(d => d.W > 0.6), far = r.Depth.Count(d => d.W <= 0.6);
        if (r.Focal > 0)
        {
            sb.AppendLine(Loc.F("Ac_RYaw", r.YawFactor));
            sb.AppendLine(Loc.F("Ac_RPitch", r.PitchFactor));
            sb.AppendLine(Loc.F("Ac_RPitch0", r.Pitch0));
            sb.AppendLine(Loc.F("Ac_RF", r.Focal, r.RmsPx, r.RmsNoParallaxPx));
            sb.AppendLine(Loc.F("Ac_RDepth", near, far, r.Tracks, r.Points));
            var nearD = r.Depth.Where(d => d.W > 0.6).Select(d => 1 / d.W).OrderBy(x => x).ToList();
            if (nearD.Count > 0)
                sb.AppendLine(Loc.F("Ac_RDist", nearD[0], nearD[^1]));
            sb.AppendLine(o.Roll.Ok ? Loc.F("Ac_RRollOk", o.Roll.Factor, o.Roll.RmsPx) : Loc.T("Ac_RRollNo"));
        }
        else
        {
            sb.AppendLine(Loc.F("Ac_RTracks", r.Tracks, r.Points));
        }

        if (o.Target == TargetKind.Simulator)
        {
            sb.AppendLine(Loc.T("Ac_SimNote"));
            AutoCalStatus.Text = Loc.T("Ac_SimDone");
        }
        else if (!o.Ok)
        {
            AutoCalStatus.Text = Loc.T(r.Tracks >= 4 ? "Ac_FailModel" : "Ac_FailTrack");
        }
        else
        {
            _autoBackup = _settings.ToJson();
            ApplyGains(r.YawFactor, r.PitchFactor);
            _settings.PitchOffset = r.Pitch0;
            ApplyFocal(r.Focal, o.GameFov, o.Rect);
            _settings.DepthSamples = r.Depth.ToList();
            if (o.Roll.Ok)
            {
                double sr = _settings.RollGain * (_settings.InvertRoll ? -1 : 1) / o.Roll.Factor;
                _settings.RollGain = Math.Abs(sr);
                _settings.InvertRoll = sr < 0;
            }
            _settings.RollCalibrated = o.Roll.Ok;
            sb.AppendLine(Loc.F("Ac_RFov", ViewMath.FovFromFocal(o.Rect.Width, r.Focal)));
            AutoCalRevertButton.IsEnabled = true;
            AutoCalStatus.Text = Loc.T("Ac_Done");
        }
        AutoCalResult.Text = sb.ToString().TrimEnd();
        AutoCalResultBox.Visibility = Visibility.Visible;
        App.Log("autocal:\n" + o.Log);
        SlowTick();
    }

    /// <summary>Поправить масштаб и знак осей: реальный поворот в игре был в factor раз больше модельного.</summary>
    private void ApplyGains(double yawFactor, double pitchFactor)
    {
        double sy = _settings.YawGain * (_settings.InvertYaw ? -1 : 1) / yawFactor;
        _settings.YawGain = Math.Abs(sy);
        _settings.InvertYaw = sy < 0;
        double sp = _settings.PitchGain * (_settings.InvertPitch ? -1 : 1) / pitchFactor;
        _settings.PitchGain = Math.Abs(sp);
        _settings.InvertPitch = sp < 0;
    }

    /// <summary>Записать измеренное фокусное расстояние: через FOV из игры (если есть) или ручной FOV.</summary>
    private void ApplyFocal(double f, double gameFov, ScreenRect rect)
    {
        if (!double.IsNaN(gameFov))
        {
            double fh = ViewMath.FocalFromFov(rect.Width, gameFov), fv = ViewMath.FocalFromFov(rect.Height, gameFov);
            bool h = Math.Abs(Math.Log(f / fh)) <= Math.Abs(Math.Log(f / fv));
            _settings.FovAxis = h ? FovAxis.Horizontal : FovAxis.Vertical;
            _settings.FocalScale = f / (h ? fh : fv);
        }
        else
        {
            _settings.FocalScale = 1.0;
            double extent = _settings.FovAxis == FovAxis.Horizontal ? rect.Width : rect.Height;
            _settings.ManualFov = ViewMath.FovFromFocal(extent, f);
        }
    }

    // ------------------------------------------------------------------ ручная калибровка

    private void ShowCalibration(CalibrationOutcome o)
    {
        _pendingCal = o;
        var sb = new StringBuilder();
        void Axis(string name, CalResult r, double gain, bool inv)
        {
            if (!r.Ok)
            {
                sb.AppendLine(Loc.F("Mc_Fail", name, r.RmsPx));
                return;
            }
            double newSigned = gain * (inv ? -1 : 1) / r.Factor;
            sb.AppendLine(Loc.F("Mc_Ok", name, r.Factor, r.Focal, r.RmsPx));
            sb.AppendLine(Loc.F("Mc_Scale", Math.Abs(newSigned), newSigned < 0 ? Loc.T("Inverted") : ""));
        }
        Axis(Loc.T("Axis_H"), o.Yaw, _settings.YawGain, _settings.InvertYaw);
        Axis(Loc.T("Axis_V"), o.Pitch, _settings.PitchGain, _settings.InvertPitch);

        double f = ChooseFocal(o);
        if (f > 0)
        {
            sb.AppendLine(Loc.F("Mc_Fov", ViewMath.FovFromFocal(o.Rect.Width, f), ViewMath.FovFromFocal(o.Rect.Height, f)));
            if (!double.IsNaN(o.GameFov))
                sb.AppendLine(Loc.F("Mc_GameFov", o.GameFov, Loc.T(IsHorizontal(o, f) ? "Mc_Width" : "Mc_Height")));
        }

        bool sim = o.Target == TargetKind.Simulator;
        if (sim)
            sb.AppendLine(Loc.T("Mc_SimNote"));
        CalApplyButton.IsEnabled = !sim && (o.Yaw.Ok || o.Pitch.Ok);
        CalResultText.Text = sb.ToString().TrimEnd();
        CalResultPanel.Visibility = Visibility.Visible;
    }

    private static double ChooseFocal(CalibrationOutcome o)
    {
        if (o.Yaw.Ok && o.Pitch.Ok)
            return Math.Abs(Math.Log(o.Yaw.Focal / o.Pitch.Focal)) < 0.15 ? (o.Yaw.Focal + o.Pitch.Focal) / 2 : o.Yaw.Focal;
        if (o.Yaw.Ok) return o.Yaw.Focal;
        if (o.Pitch.Ok) return o.Pitch.Focal;
        return 0;
    }

    private static bool IsHorizontal(CalibrationOutcome o, double f)
    {
        double fh = ViewMath.FocalFromFov(o.Rect.Width, o.GameFov);
        double fv = ViewMath.FocalFromFov(o.Rect.Height, o.GameFov);
        return Math.Abs(Math.Log(f / fh)) <= Math.Abs(Math.Log(f / fv));
    }

    private void CalApply_Click(object sender, RoutedEventArgs e)
    {
        var o = _pendingCal;
        if (o == null) return;

        if (o.Yaw.Ok)
        {
            double signed = _settings.YawGain * (_settings.InvertYaw ? -1 : 1) / o.Yaw.Factor;
            _settings.YawGain = Math.Abs(signed);
            _settings.InvertYaw = signed < 0;
        }
        if (o.Pitch.Ok)
        {
            double signed = _settings.PitchGain * (_settings.InvertPitch ? -1 : 1) / o.Pitch.Factor;
            _settings.PitchGain = Math.Abs(signed);
            _settings.InvertPitch = signed < 0;
        }

        double f = ChooseFocal(o);
        if (f > 0)
        {
            if (!double.IsNaN(o.GameFov))
            {
                bool h = IsHorizontal(o, f);
                _settings.FovAxis = h ? FovAxis.Horizontal : FovAxis.Vertical;
                double nominal = ViewMath.FocalFromFov(h ? o.Rect.Width : o.Rect.Height, o.GameFov);
                _settings.FocalScale = f / nominal;
            }
            else
            {
                _settings.FocalScale = 1.0;
                double extent = _settings.FovAxis == FovAxis.Horizontal ? o.Rect.Width : o.Rect.Height;
                _settings.ManualFov = ViewMath.FovFromFocal(extent, f);
            }
        }

        CalResultPanel.Visibility = Visibility.Collapsed;
        _pendingCal = null;
        SetFooter(Loc.T("Mc_Applied"));
    }

    private void CalDiscard_Click(object sender, RoutedEventArgs e)
    {
        CalResultPanel.Visibility = Visibility.Collapsed;
        _pendingCal = null;
    }

    // ------------------------------------------------------------------ горячие клавиши

    private void AssignKey_Click(object sender, RoutedEventArgs e)
    {
        if (_assignButton != null) return;
        _assignButton = (Button)sender;
        _assignButton.Content = Loc.T("Key_Press");
        _assignWaitRelease = true;
        _keyTimer.Start();
    }

    private void KeyAssignTick()
    {
        if (_assignButton == null) { _keyTimer.Stop(); return; }
        if (_assignWaitRelease)
        {
            if (!KeyNames.AnyDown()) _assignWaitRelease = false;
            return;
        }
        int vk = KeyNames.FirstPressed();
        if (vk == 0) return;

        var prop = (string)_assignButton.Tag;
        _assignButton = null;
        _keyTimer.Stop();

        if (vk != KeyNames.VK_ESCAPE)
        {
            int value = vk is KeyNames.VK_BACK or KeyNames.VK_DELETE ? 0 : vk;
            typeof(Settings).GetProperty(prop)!.SetValue(_settings, value);
        }
        RefreshDerived();
    }

    // ------------------------------------------------------------------ профили

    private static string ProfilesDir()
    {
        var d = System.IO.Path.Combine(App.BaseDir, "profiles");
        Directory.CreateDirectory(d);
        return d;
    }

    private void ProfileSave_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new SaveFileDialog { InitialDirectory = ProfilesDir(), Filter = Loc.T("Prof_Filter"), FileName = "FA-18C.json" };
        if (dlg.ShowDialog(this) == true)
        {
            _settings.Save(dlg.FileName);
            SetFooter(Loc.F("Prof_Saved", dlg.FileName));
        }
    }

    private void ProfileLoad_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new OpenFileDialog { InitialDirectory = ProfilesDir(), Filter = Loc.T("Prof_Filter") };
        if (dlg.ShowDialog(this) == true)
        {
            try
            {
                string lang = _settings.Language;
                _settings.CopyFrom(Settings.FromJson(File.ReadAllText(dlg.FileName)));
                _settings.Language = lang; // язык интерфейса профилем не меняется
                SetFooter(Loc.F("Prof_Loaded", dlg.FileName));
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, Loc.F("Prof_LoadErr", ex.Message), "CursorLook");
            }
        }
    }

    private void ProfileReset_Click(object sender, RoutedEventArgs e)
    {
        if (MessageBox.Show(this, Loc.T("Prof_ResetQ"), "CursorLook", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes)
            return;
        string lang = _settings.Language;
        _settings.CopyFrom(new Settings());
        _settings.Language = lang;
    }

    // ------------------------------------------------------------------ хук DCS

    private void ScriptInstall_Click(object sender, RoutedEventArgs e)
    {
        var dirs = DcsScriptInstaller.FindDcsWriteDirs();
        if (dirs.Count == 0)
        {
            MessageBox.Show(this, Loc.T("Hook_NoDir"), "CursorLook");
            return;
        }
        var text = string.Join("\n\n", dirs.Select(DcsScriptInstaller.Describe));
        if (MessageBox.Show(this, text + Loc.T("Hook_Continue"), Loc.T("Hook_InstallTitle"),
                MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes)
            return;
        try
        {
            foreach (var d in dirs) DcsScriptInstaller.Install(d);
            SetFooter(Loc.T("Hook_InstalledMsg"));
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, Loc.F("Hook_InstallErr", ex.Message), "CursorLook", MessageBoxButton.OK, MessageBoxImage.Error);
        }
        SlowTick();
    }

    private void ScriptUninstall_Click(object sender, RoutedEventArgs e)
    {
        var dirs = DcsScriptInstaller.FindDcsWriteDirs();
        if (MessageBox.Show(this, Loc.T("Hook_RemoveQ"), "CursorLook", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes)
            return;
        try
        {
            foreach (var d in dirs) DcsScriptInstaller.Uninstall(d);
            SetFooter(Loc.T("Hook_Removed"));
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, Loc.F("Err_Generic", ex.Message), "CursorLook", MessageBoxButton.OK, MessageBoxImage.Error);
        }
        SlowTick();
    }

    // ------------------------------------------------------------------ закрытие

    private void OnClosing(object? sender, CancelEventArgs e)
    {
        Loc.Changed -= OnLanguageChanged;
        _uiTimer.Stop();
        _slowTimer.Stop();
        _saveTimer.Stop();
        _engine.Dispose();
        SaveSettings();
        _sim?.Close();
        _osd.Close();
    }
}
