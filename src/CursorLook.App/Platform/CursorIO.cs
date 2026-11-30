using System.Runtime.InteropServices;
using CursorLook.Core;

namespace CursorLook.App.Platform;

/// <summary>Системный курсор через SetCursorPos. DCS такие перемещения откатывает — для обычных окон.</summary>
internal sealed class SystemCursor : ICursor
{
    public (int X, int Y) Get()
    {
        Native.GetCursorPos(out var p);
        return (p.X, p.Y);
    }

    public void Set(int x, int y) => Native.SetCursorPos(x, y);
}

/// <summary>
/// Перемещение курсора событиями мыши (SendInput, абсолютные координаты).
/// DCS ведёт собственный курсор и принимает только ввод мыши: SetCursorPos он откатывает
/// в следующем кадре, а относительные события проходят через ускорение указателя Windows
/// (сдвиг зависит от скорости). Абсолютные события ставят курсор точно в пиксель.
/// Большие сдвиги разбиваются на шаги — одиночный прыжок на сотни пикселей DCS отбросил.
/// Положение читается через GetCursorPos: DCS держит курсор Windows на месте своего.
/// </summary>
internal sealed class InjectedCursor : ICursor
{
    public const int MaxStepPx = 20;
    private readonly Native.INPUT[] _buf = new Native.INPUT[64];
    private static readonly int InputSize = Marshal.SizeOf<Native.INPUT>();

    public (int X, int Y) Get()
    {
        Native.GetCursorPos(out var p);
        return (p.X, p.Y);
    }

    public void Set(int x, int y)
    {
        Native.GetCursorPos(out var p);
        int dx = x - p.X, dy = y - p.Y;
        if (dx == 0 && dy == 0)
            return;

        int vx = Native.GetSystemMetrics(Native.SM_XVIRTUALSCREEN);
        int vy = Native.GetSystemMetrics(Native.SM_YVIRTUALSCREEN);
        int vw = Math.Max(1, Native.GetSystemMetrics(Native.SM_CXVIRTUALSCREEN));
        int vh = Math.Max(1, Native.GetSystemMetrics(Native.SM_CYVIRTUALSCREEN));

        int steps = Math.Clamp((Math.Max(Math.Abs(dx), Math.Abs(dy)) + MaxStepPx - 1) / MaxStepPx, 1, _buf.Length);
        for (int i = 1; i <= steps; i++)
        {
            int tx = p.X + (int)Math.Round(dx * (double)i / steps);
            int ty = p.Y + (int)Math.Round(dy * (double)i / steps);
            _buf[i - 1] = new Native.INPUT
            {
                type = 0,
                mi = new Native.MOUSEINPUT
                {
                    // Центр пикселя в нормализованных координатах 0..65535 виртуального рабочего стола.
                    dx = (int)Math.Round((tx - vx + 0.5) * 65536.0 / vw),
                    dy = (int)Math.Round((ty - vy + 0.5) * 65536.0 / vh),
                    dwFlags = Native.MOUSEEVENTF_MOVE | Native.MOUSEEVENTF_ABSOLUTE | Native.MOUSEEVENTF_VIRTUALDESK,
                },
            };
        }
        Native.SendInput((uint)steps, _buf, InputSize);
    }
}

/// <summary>Ограничение курсора прямоугольником окна (ClipCursor). Снимает только то, что поставило само.</summary>
internal sealed class CursorClip
{
    private bool _active;
    private ScreenRect _rect;
    private long _lastApply;

    public void Apply(ScreenRect r, long nowTicks, long reapplyTicks)
    {
        if (_active && r == _rect && nowTicks - _lastApply < reapplyTicks)
            return;
        var rc = new Native.RECT { Left = r.Left, Top = r.Top, Right = r.Left + r.Width, Bottom = r.Top + r.Height };
        Native.ClipCursor(ref rc);
        _active = true;
        _rect = r;
        _lastApply = nowTicks;
    }

    public void Release()
    {
        if (!_active)
            return;
        Native.ClipCursorNull(IntPtr.Zero);
        _active = false;
    }
}
