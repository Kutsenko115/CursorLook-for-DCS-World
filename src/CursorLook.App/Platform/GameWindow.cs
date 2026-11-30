using System.Diagnostics;
using CursorLook.Core;

namespace CursorLook.App.Platform;

/// <summary>Поиск окна DCS: процесс запущен, окно на переднем плане, клиентская область на экране.</summary>
internal sealed class GameWindow
{
    private static readonly string[] ProcessNames = { "DCS", "DCS_mt" };

    private readonly HashSet<uint> _pids = new();
    // Не long.MinValue: «now - MinValue» переполняется и кэш никогда не обновляется.
    private bool _scanned;
    private long _lastPidScan;
    private IntPtr _rectHwnd;
    private bool _rectValid;
    private long _lastRect;
    private ScreenRect _rect;

    public bool Running => _pids.Count > 0;

    /// <summary>Обновить список процессов DCS (не чаще раза в 2 с).</summary>
    public void ScanProcesses(long now)
    {
        if (_scanned && now - _lastPidScan < Stopwatch.Frequency * 2)
            return;
        _scanned = true;
        _lastPidScan = now;
        _pids.Clear();
        foreach (var name in ProcessNames)
        {
            foreach (var p in Process.GetProcessesByName(name))
            {
                _pids.Add((uint)p.Id);
                p.Dispose();
            }
        }
    }

    public static uint ProcessOf(IntPtr hwnd)
    {
        Native.GetWindowThreadProcessId(hwnd, out uint pid);
        return pid;
    }

    public bool IsDcsWindow(IntPtr hwnd) => hwnd != IntPtr.Zero && _pids.Count > 0 && _pids.Contains(ProcessOf(hwnd));

    /// <summary>Клиентская область окна в экранных координатах; кэш на 250 мс.</summary>
    public ScreenRect ClientRect(IntPtr hwnd, long now)
    {
        if (_rectValid && hwnd == _rectHwnd && now - _lastRect < Stopwatch.Frequency / 4)
            return _rect;
        _rectValid = true;
        _rectHwnd = hwnd;
        _lastRect = now;
        _rect = GetClientScreenRect(hwnd);
        return _rect;
    }

    public static ScreenRect GetClientScreenRect(IntPtr hwnd)
    {
        if (hwnd == IntPtr.Zero || Native.IsIconic(hwnd) || !Native.GetClientRect(hwnd, out var rc))
            return default;
        var tl = new Native.POINT { X = 0, Y = 0 };
        if (!Native.ClientToScreen(hwnd, ref tl))
            return default;
        return new ScreenRect(tl.X, tl.Y, rc.Right - rc.Left, rc.Bottom - rc.Top);
    }

    public static bool IsProcessRunning(string name)
    {
        var ps = Process.GetProcessesByName(name);
        foreach (var p in ps) p.Dispose();
        return ps.Length > 0;
    }
}
