using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using CursorLook.App.Platform;
using CursorLook.Core;

namespace CursorLook.App;

/// <summary>Подсказки поверх игры: прозрачное для мыши окно, не забирает фокус.</summary>
public partial class OsdWindow : Window
{
    private IntPtr _hwnd;
    private string? _shown;

    public OsdWindow()
    {
        InitializeComponent();
        SourceInitialized += (_, _) =>
        {
            _hwnd = new WindowInteropHelper(this).Handle;
            long ex = Native.GetWindowLongPtr(_hwnd, Native.GWL_EXSTYLE).ToInt64();
            ex |= Native.WS_EX_TRANSPARENT | Native.WS_EX_LAYERED | Native.WS_EX_NOACTIVATE | Native.WS_EX_TOOLWINDOW;
            Native.SetWindowLongPtr(_hwnd, Native.GWL_EXSTYLE, new IntPtr(ex));
        };
    }

    /// <summary>Показать текст по центру вверху прямоугольника игры (физические пиксели) или скрыть (null).</summary>
    public void ShowText(string? text, ScreenRect area)
    {
        if (string.IsNullOrEmpty(text) || area.IsEmpty)
        {
            if (IsVisible) Hide();
            _shown = null;
            return;
        }

        if (text != _shown)
        {
            Text.Text = text;
            _shown = text;
        }
        if (!IsVisible)
            Show();

        UpdateLayout();
        var dpi = VisualTreeHelper.GetDpi(this);
        int w = (int)(ActualWidth * dpi.DpiScaleX);
        int x = (int)(area.CenterX - w / 2.0);
        int y = area.Top + (int)(area.Height * 0.08);
        if (_hwnd != IntPtr.Zero)
            Native.SetWindowPos(_hwnd, Native.HWND_TOPMOST, x, y, 0, 0,
                Native.SWP_NOSIZE | Native.SWP_NOACTIVATE | Native.SWP_SHOWWINDOW);
    }
}
