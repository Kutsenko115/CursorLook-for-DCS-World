namespace CursorLook.App.Platform;

/// <summary>
/// Ожидание с точностью до долей миллисекунды: таймер CREATE_WAITABLE_TIMER_HIGH_RESOLUTION,
/// при его отсутствии — timeBeginPeriod(1) + Sleep.
/// </summary>
internal sealed class HighResTimer : IDisposable
{
    private readonly IntPtr _handle;
    private readonly bool _fallback;

    public bool IsHighResolution => !_fallback;

    public HighResTimer()
    {
        _handle = Native.CreateWaitableTimerExW(IntPtr.Zero, null,
            Native.CREATE_WAITABLE_TIMER_HIGH_RESOLUTION, Native.TIMER_ALL_ACCESS);
        if (_handle == IntPtr.Zero)
        {
            _fallback = true;
            Native.timeBeginPeriod(1);
        }
    }

    public void Wait(double seconds)
    {
        if (seconds <= 0)
            return;
        if (_fallback)
        {
            Thread.Sleep(Math.Max(1, (int)(seconds * 1000)));
            return;
        }
        long due = -(long)(seconds * 10_000_000.0); // относительное время, единицы 100 нс
        if (due == 0) due = -1;
        if (Native.SetWaitableTimer(_handle, ref due, 0, IntPtr.Zero, IntPtr.Zero, false))
            Native.WaitForSingleObject(_handle, 1000);
        else
            Thread.Sleep(1);
    }

    public void Dispose()
    {
        if (_fallback)
            Native.timeEndPeriod(1);
        else
            Native.CloseHandle(_handle);
    }
}
