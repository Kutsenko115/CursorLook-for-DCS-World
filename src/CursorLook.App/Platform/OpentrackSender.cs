using System.Net;
using System.Net.Sockets;

namespace CursorLook.App.Platform;

/// <summary>
/// Отправка позы во вход opentrack «UDP over network»: double[6] little-endian,
/// порядок TX, TY, TZ (см), Yaw, Pitch, Roll (°).
/// </summary>
internal sealed class OpentrackSender : IDisposable
{
    private Socket? _socket;
    private string _host = "";
    private int _port;
    private readonly byte[] _buf = new byte[48];

    public long Sent { get; private set; }
    public string? Error { get; private set; }

    public void Send(string host, int port, double yaw, double pitch, double roll = 0)
    {
        if (_socket == null || host != _host || port != _port)
            Open(host, port);
        if (_socket == null)
            return;

        var span = _buf.AsSpan();
        BitConverter.TryWriteBytes(span[0..], 0.0);
        BitConverter.TryWriteBytes(span[8..], 0.0);
        BitConverter.TryWriteBytes(span[16..], 0.0);
        BitConverter.TryWriteBytes(span[24..], yaw);
        BitConverter.TryWriteBytes(span[32..], pitch);
        BitConverter.TryWriteBytes(span[40..], roll);
        try
        {
            _socket.Send(_buf);
            Sent++;
            Error = null;
        }
        catch (SocketException ex)
        {
            // Нет слушателя на порту (opentrack не запущен) — ICMP «port unreachable». Не страшно.
            Error = ex.SocketErrorCode == SocketError.ConnectionReset ? null : ex.Message;
        }
    }

    private void Open(string host, int port)
    {
        _socket?.Dispose();
        _socket = null;
        _host = host;
        _port = port;
        try
        {
            var s = new Socket(AddressFamily.InterNetwork, SocketType.Dgram, ProtocolType.Udp);
            // Не получать ICMP-ошибки «порт недоступен» как исключения на следующей отправке.
            const int SIO_UDP_CONNRESET = -1744830452;
            s.IOControl(SIO_UDP_CONNRESET, new byte[] { 0 }, null);
            s.Connect(IPAddress.Parse(host), port);
            _socket = s;
            Error = null;
        }
        catch (Exception ex)
        {
            Error = ex.Message;
        }
    }

    public void Dispose() => _socket?.Dispose();
}
