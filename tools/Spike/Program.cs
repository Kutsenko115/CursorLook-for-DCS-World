using System.Diagnostics;
using System.Globalization;
using System.Net;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Text;

namespace Spike;

/// <summary>
/// Фаза 0: проверки допущений перед написанием основной программы.
/// Каждая команда делает одну вещь и печатает, что пользователь должен увидеть.
/// </summary>
internal static class Program
{
    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    private static int Main(string[] args)
    {
        Console.OutputEncoding = Encoding.UTF8;
        if (args.Length == 0)
        {
            PrintHelp();
            return 0;
        }

        string cmd = args[0].ToLowerInvariant();
        double Arg(int i, double def) => args.Length > i ? double.Parse(args[i], Inv) : def;

        try
        {
            switch (cmd)
            {
                case "axes": return Axes();
                case "sine": return Sine(args.Length > 1 ? args[1] : "yaw", Arg(2, 20), Arg(3, 4), Arg(4, 30));
                case "hold": return Hold(Arg(1, 0), Arg(2, 0), Arg(3, 20));
                case "square": return Square(Arg(1, 20), Arg(2, 1.0), Arg(3, 20));
                case "cursor": return CursorCircle(Arg(1, 150), Arg(2, 2.0), Arg(3, 10));
                case "fov": return FovListen(Arg(1, 60));
                default:
                    PrintHelp();
                    return 1;
            }
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine("ОШИБКА: " + ex.Message);
            return 2;
        }
    }

    private static void PrintHelp()
    {
        Console.WriteLine("""
            CursorLookSpike — проверки фазы 0. Поза уходит в opentrack на 127.0.0.1:4242
            (вход opentrack: "UDP over network", фильтр: нет).

              axes                         порядок осей в UDP-пакете
              sine yaw|pitch [amp] [period] [sec]   качание камеры (по умолч. 20°, 4 с, 30 с)
              hold <yaw> <pitch> [sec]     держать позу (например: hold 90 0)
              square [amp] [period] [sec]  меандр по yaw — оценка задержки на глаз
              cursor [radius] [period] [sec]   водить системный курсор по кругу (5 с на переключение в DCS)
              fov [sec]                    слушать UDP 4243 и печатать то, что шлёт dcs\CursorLook.lua
            """);
    }

    // ---------------- UDP -> opentrack ----------------

    private static UdpClient NewSender()
    {
        var c = new UdpClient();
        c.Connect(IPAddress.Loopback, 4242);
        return c;
    }

    private static void Send(UdpClient c, double[] v)
    {
        var buf = new byte[48];
        for (int i = 0; i < 6; i++)
            BitConverter.TryWriteBytes(buf.AsSpan(i * 8, 8), v[i]);
        c.Send(buf, buf.Length);
    }

    /// <summary>Порядок по opentrack: TX, TY, TZ, Yaw, Pitch, Roll.</summary>
    private static double[] Pose(double yaw, double pitch) => new double[] { 0, 0, 0, yaw, pitch, 0 };

    private static void RunFor(double seconds, Func<double, double[]> poseAt, Action<double, double[]>? print = null)
    {
        using var c = NewSender();
        var sw = Stopwatch.StartNew();
        double lastPrint = -1;
        while (sw.Elapsed.TotalSeconds < seconds)
        {
            double t = sw.Elapsed.TotalSeconds;
            var p = poseAt(t);
            Send(c, p);
            if (print != null && t - lastPrint >= 0.25)
            {
                lastPrint = t;
                print(t, p);
            }
            Thread.Sleep(4);
        }
        Send(c, Pose(0, 0));
        Console.WriteLine();
        Console.WriteLine("Готово, отправлена нулевая поза.");
    }

    private static int Axes()
    {
        Console.WriteLine("Смотрите в окно opentrack на блок сырых данных трекера (raw / tracker input).");
        string[] names = { "TX", "TY", "TZ", "Yaw", "Pitch", "Roll" };
        for (int i = 0; i < 6; i++)
        {
            Console.WriteLine($"[{i + 1}/6] Шлю 10 только в элемент #{i}. Ожидается, что изменится ось {names[i]}. (5 с)");
            int idx = i;
            RunFor(5, _ => { var v = new double[6]; v[idx] = 10; return v; });
        }
        Console.WriteLine("Если оси совпали с подписями — порядок TX,TY,TZ,Yaw,Pitch,Roll подтверждён.");
        return 0;
    }

    private static int Sine(string axis, double amp, double period, double seconds)
    {
        bool yaw = !axis.StartsWith("p", StringComparison.OrdinalIgnoreCase);
        Console.WriteLine($"Качание по {(yaw ? "yaw" : "pitch")}: ±{amp}°, период {period} с, {seconds} с.");
        Console.WriteLine("Переключитесь в DCS (кабина). Запишите: при положительном значении камера смотрит " +
                          (yaw ? "ВПРАВО или ВЛЕВО?" : "ВВЕРХ или ВНИЗ?"));
        RunFor(seconds, t =>
        {
            double a = amp * Math.Sin(2 * Math.PI * t / period);
            return yaw ? Pose(a, 0) : Pose(0, a);
        }, (t, p) => Console.Write($"\r  t={t,5:F1}  yaw={p[3],7:F2}  pitch={p[4],7:F2}   "));
        return 0;
    }

    private static int Hold(double yaw, double pitch, double seconds)
    {
        Console.WriteLine($"Держу yaw={yaw}°, pitch={pitch}° в течение {seconds} с.");
        Console.WriteLine("Проверка масштаба: при yaw=90 камера должна смотреть точно вбок (на 90°).");
        Console.WriteLine("Проверка нуля: при 0 0 — камера смотрит на горизонт или вниз, как вид по умолчанию?");
        RunFor(seconds, _ => Pose(yaw, pitch), (t, _) => Console.Write($"\r  осталось {seconds - t,5:F1} с   "));
        return 0;
    }

    private static int Square(double amp, double period, double seconds)
    {
        Console.WriteLine($"Меандр по yaw: 0 ↔ {amp}°, период {period} с. Оцените на глаз задержку реакции камеры.");
        RunFor(seconds, t => Pose((t % period) < period / 2 ? amp : 0, 0));
        return 0;
    }

    // ---------------- курсор ----------------

    [StructLayout(LayoutKind.Sequential)]
    private struct POINT { public int X, Y; }

    [DllImport("user32.dll")] private static extern bool GetCursorPos(out POINT p);
    [DllImport("user32.dll")] private static extern bool SetCursorPos(int x, int y);

    private static int CursorCircle(double radius, double period, double seconds)
    {
        Console.WriteLine("Через 5 с курсор начнёт ходить по кругу вокруг текущей точки.");
        Console.WriteLine("Переключитесь в DCS, в кабину, режим кликабельного курсора (LAlt+C).");
        Console.WriteLine("Вопрос: курсор в кабине DCS ходит по кругу? (да / нет / дёргается)");
        for (int i = 5; i > 0; i--) { Console.Write($"\r  {i}..."); Thread.Sleep(1000); }
        GetCursorPos(out var c0);
        var sw = Stopwatch.StartNew();
        while (sw.Elapsed.TotalSeconds < seconds)
        {
            double a = 2 * Math.PI * sw.Elapsed.TotalSeconds / period;
            SetCursorPos(c0.X + (int)Math.Round(radius * Math.Cos(a)) - (int)radius, c0.Y + (int)Math.Round(radius * Math.Sin(a)));
            Thread.Sleep(4);
        }
        SetCursorPos(c0.X, c0.Y);
        Console.WriteLine("\rГотово.            ");
        return 0;
    }

    // ---------------- FOV из DCS ----------------

    private static int FovListen(double seconds)
    {
        using var u = new UdpClient(new IPEndPoint(IPAddress.Loopback, 4243));
        u.Client.ReceiveTimeout = 500;
        Console.WriteLine($"Слушаю 127.0.0.1:4243 {seconds} с. Зайдите в кабину и покрутите зум колесом.");
        var sw = Stopwatch.StartNew();
        string last = "";
        int count = 0;
        double min = double.MaxValue, max = double.MinValue;
        while (sw.Elapsed.TotalSeconds < seconds)
        {
            try
            {
                IPEndPoint? ep = null;
                var data = u.Receive(ref ep);
                count++;
                last = Encoding.ASCII.GetString(data).Trim();
                foreach (var part in last.Split(' ', ';'))
                {
                    if (part.StartsWith("fov=") && double.TryParse(part.AsSpan(4), NumberStyles.Float, Inv, out var f))
                    {
                        min = Math.Min(min, f);
                        max = Math.Max(max, f);
                    }
                }
                Console.Write($"\r  пакетов {count,6}  последний: {last,-60}");
            }
            catch (SocketException) { }
        }
        Console.WriteLine();
        Console.WriteLine(count == 0
            ? "Пакетов нет. Проверьте, что скрипт установлен и миссия запущена."
            : $"FOV менялся в пределах {min:F2} … {max:F2}");
        return 0;
    }
}
