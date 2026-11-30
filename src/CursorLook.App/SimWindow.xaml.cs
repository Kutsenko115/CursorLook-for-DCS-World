using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using CursorLook.Core;

namespace CursorLook.App;

public partial class SimWindow : Window
{
    private readonly EngineHost _engine;
    private IntPtr _hwnd;

    public SimWindow(EngineHost engine)
    {
        _engine = engine;
        InitializeComponent();
        View.History = engine.History;
        SourceInitialized += (_, _) => { _hwnd = new WindowInteropHelper(this).Handle; Publish(); };
        View.SizeChanged += (_, _) => Publish();
        LocationChanged += (_, _) => Publish();
        DpiChanged += (_, _) => Publish();
        CompositionTarget.Rendering += OnRendering;
        Closed += (_, _) =>
        {
            CompositionTarget.Rendering -= OnRendering;
            _engine.SetSimTarget(null);
        };
        View.MouseWheel += OnWheel;
        Fov_Changed(this, null!);
        Delay_Changed(this, null!);
    }

    private void OnRendering(object? sender, EventArgs e) => View.InvalidateVisual();

    private void OnWheel(object sender, MouseWheelEventArgs e)
    {
        FovSlider.Value = Math.Clamp(FovSlider.Value - e.Delta / 120.0 * 4, FovSlider.Minimum, FovSlider.Maximum);
    }

    private void Publish()
    {
        if (_hwnd == IntPtr.Zero || View.ActualWidth < 1 || !IsLoaded && !IsVisible) return;
        var tl = View.PointToScreen(new Point(0, 0));
        var br = View.PointToScreen(new Point(View.ActualWidth, View.ActualHeight));
        var rect = new ScreenRect((int)Math.Round(tl.X), (int)Math.Round(tl.Y),
            (int)Math.Round(br.X - tl.X), (int)Math.Round(br.Y - tl.Y));
        _engine.SetSimTarget(new SimTarget(_hwnd, rect, View.Fov));
    }

    private void Fov_Changed(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (View == null || FovText == null) return;
        View.Fov = FovSlider.Value;
        FovText.Text = $"{FovSlider.Value:F0}°";
        Publish();
    }

    private void Delay_Changed(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (View == null || DelayText == null) return;
        View.DelaySeconds = DelaySlider.Value / 1000.0;
        DelayText.Text = $"{DelaySlider.Value:F0} {Loc.T("Unit_Ms")}";
    }
}
