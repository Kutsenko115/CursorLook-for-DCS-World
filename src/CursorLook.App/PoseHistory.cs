using System.Diagnostics;

namespace CursorLook.App;

/// <summary>История итоговой позы камеры (с упреждением) для симулятора: позволяет показать позу с задержкой.</summary>
public sealed class PoseHistory
{
    private readonly long[] _t;
    private readonly double[] _yaw;
    private readonly double[] _pitch;
    private readonly double[] _roll;
    private int _head;   // следующая позиция записи
    private int _count;
    private readonly object _lock = new();

    public PoseHistory(int capacity = 8192)
    {
        _t = new long[capacity];
        _yaw = new double[capacity];
        _pitch = new double[capacity];
        _roll = new double[capacity];
    }

    public void Add(long ticks, double yaw, double pitch, double roll = 0)
    {
        lock (_lock)
        {
            _t[_head] = ticks;
            _yaw[_head] = yaw;
            _pitch[_head] = pitch;
            _roll[_head] = roll;
            _head = (_head + 1) % _t.Length;
            if (_count < _t.Length) _count++;
        }
    }

    /// <summary>Поза на момент «сейчас − delay» (линейная интерполяция).</summary>
    public (double Yaw, double Pitch, double Roll) Sample(double delaySeconds)
    {
        long target = Stopwatch.GetTimestamp() - (long)(delaySeconds * Stopwatch.Frequency);
        lock (_lock)
        {
            if (_count == 0) return (0, 0, 0);
            int newest = (_head - 1 + _t.Length) % _t.Length;
            if (_t[newest] <= target) return (_yaw[newest], _pitch[newest], _roll[newest]);
            for (int k = 1; k < _count; k++)
            {
                int i = (newest - k + _t.Length) % _t.Length;
                if (_t[i] <= target)
                {
                    int j = (i + 1) % _t.Length;
                    double a = (target - _t[i]) / (double)Math.Max(1, _t[j] - _t[i]);
                    return (_yaw[i] + (_yaw[j] - _yaw[i]) * a, _pitch[i] + (_pitch[j] - _pitch[i]) * a,
                        _roll[i] + (_roll[j] - _roll[i]) * a);
                }
            }
            int oldest = (_head - _count + _t.Length) % _t.Length;
            return (_yaw[oldest], _pitch[oldest], _roll[oldest]);
        }
    }
}
