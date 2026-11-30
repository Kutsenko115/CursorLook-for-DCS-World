using CursorLook.Core;
using System.Diagnostics;
using System.Globalization;
using System.Net;
using System.Net.Sockets;
using System.Text;

namespace CursorLook.App.Platform;

/// <summary>
/// Приём пакетов от dcs\CursorLookHook.lua: «CL1 fov=63.0000 camdist=0.42».
/// Хранит последнее значение; движок читает без блокировок.
/// </summary>
internal sealed class FovReceiver : IDisposable
{
    private Socket? _socket;
    private Thread? _thread;
    private volatile bool _stop;

    private long _lastTicks = long.MinValue;
    private long _lastFovTicks = long.MinValue;
    private double _fov = double.NaN;
    private volatile string? _cam;

    public int Port { get; private set; }
    public string? Error { get; private set; }
    public long Packets { get; private set; }

    public void Start(int port)
    {
        Stop();
        Port = port;
        _stop = false;
        try
        {
            var s = new Socket(AddressFamily.InterNetwork, SocketType.Dgram, ProtocolType.Udp);
            s.Bind(new IPEndPoint(IPAddress.Loopback, port));
            s.ReceiveTimeout = 500;
            _socket = s;
            Error = null;
        }
        catch (Exception ex)
        {
            Error = Loc.F("Fov_PortBusy", port, ex.Message);
            return;
        }
        _thread = new Thread(Loop) { IsBackground = true, Name = "fov-receiver" };
        _thread.Start();
    }

    /// <summary>Свежее значение FOV (не старше <paramref name="maxAgeSeconds"/>), иначе NaN.</summary>
    public double FreshFov(double maxAgeSeconds)
    {
        long last = Interlocked.Read(ref _lastFovTicks);
        if (last == long.MinValue) return double.NaN;
        double age = (Stopwatch.GetTimestamp() - last) / (double)Stopwatch.Frequency;
        return age <= maxAgeSeconds ? Volatile.Read(ref _fov) : double.NaN;
    }

    public bool IsFresh(double maxAgeSeconds)
    {
        long last = Interlocked.Read(ref _lastTicks);
        return last != long.MinValue &&
               (Stopwatch.GetTimestamp() - last) / (double)Stopwatch.Frequency <= maxAgeSeconds;
    }

    public string? Camera => _cam;

    private FlightTelemetry _tel = FlightTelemetry.None;
    private long _lastTelTicks = long.MinValue;
    private readonly object _telLock = new();

    /// <summary>Данные полёта, если они свежее <paramref name="maxAgeSeconds"/>; иначе «нет данных».</summary>
    public FlightTelemetry Telemetry(double maxAgeSeconds)
    {
        long last = Interlocked.Read(ref _lastTelTicks);
        if (last == long.MinValue || (Stopwatch.GetTimestamp() - last) / (double)Stopwatch.Frequency > maxAgeSeconds)
            return FlightTelemetry.None;
        lock (_telLock) return _tel;
    }

    private volatile string? _fovReason;
    /// <summary>Почему хук не смог прочитать FOV (текст ошибки из DCS), если не смог.</summary>
    public string? FovReason => _fovReason;

    private double _camDist = double.NaN;
    /// <summary>Расстояние от камеры до своего самолёта, м (NaN, если игра не сообщает).</summary>
    public double CameraDistance => Volatile.Read(ref _camDist);

    private void Loop()
    {
        var buf = new byte[512];
        EndPoint any = new IPEndPoint(IPAddress.Any, 0);
        while (!_stop)
        {
            int n;
            try
            {
                n = _socket!.ReceiveFrom(buf, ref any);
            }
            catch (SocketException)
            {
                continue; // таймаут
            }
            catch (ObjectDisposedException)
            {
                break;
            }
            Parse(Encoding.ASCII.GetString(buf, 0, n));
        }
    }

    private void Parse(string s)
    {
        if (!s.StartsWith("CL1", StringComparison.Ordinal))
            return;
        double fov = double.NaN, dist = double.NaN;
        double gx = 0, gy = 1, gz = 0, ias = 0, agl = 1000, aoa = 0;
        bool hasG = false;
        static bool Num(string s, out double v) =>
            double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out v);
        string? cam = null;
        foreach (var part in s.Split(' ', StringSplitOptions.RemoveEmptyEntries))
        {
            if (part.StartsWith("fov=", StringComparison.Ordinal) &&
                double.TryParse(part.AsSpan(4), NumberStyles.Float, CultureInfo.InvariantCulture, out var f))
                fov = f;
            else if (part.StartsWith("camdist=", StringComparison.Ordinal) &&
                     double.TryParse(part.AsSpan(8), NumberStyles.Float, CultureInfo.InvariantCulture, out var d))
                dist = d;
            else if (part.StartsWith("cam=", StringComparison.Ordinal))
                cam = part[4..];
            else if (part.StartsWith("fe=", StringComparison.Ordinal))
                _fovReason = part[3..].Replace('_', ' ');
            else if (part.StartsWith("g=", StringComparison.Ordinal))
            {
                var g = part[2..].Split(',');
                if (g.Length == 3 && Num(g[0], out gx) && Num(g[1], out gy) && Num(g[2], out gz)) hasG = true;
            }
            else if (part.StartsWith("ias=", StringComparison.Ordinal)) Num(part[4..], out ias);
            else if (part.StartsWith("agl=", StringComparison.Ordinal)) Num(part[4..], out agl);
            else if (part.StartsWith("aoa=", StringComparison.Ordinal)) Num(part[4..], out aoa);
        }
        if (hasG)
        {
            lock (_telLock) _tel = new FlightTelemetry(true, gx, gy, gz, ias, agl, aoa);
            Interlocked.Exchange(ref _lastTelTicks, Stopwatch.GetTimestamp());
        }
        if (!double.IsNaN(fov)) _fovReason = null;
        Volatile.Write(ref _camDist, dist);
        long now = Stopwatch.GetTimestamp();
        if (!double.IsNaN(fov) && fov > 1 && fov < 179)
        {
            Volatile.Write(ref _fov, fov);
            Interlocked.Exchange(ref _lastFovTicks, now);
        }
        _cam = cam;
        Packets++;
        Interlocked.Exchange(ref _lastTicks, now);
    }

    public void Stop()
    {
        _stop = true;
        _socket?.Dispose();
        _socket = null;
        _thread?.Join(1000);
        _thread = null;
    }

    public void Dispose() => Stop();
}
