using System.Runtime.InteropServices;
using CursorLook.Core;

namespace CursorLook.App.Platform;

/// <summary>
/// Снимок области экрана в оттенках серого через GDI (BitBlt).
/// Аппаратный курсор (а жёлтый крестик DCS — это он) в снимок не попадает, что здесь и нужно.
/// </summary>
internal sealed class ScreenCapture : IDisposable
{
    [StructLayout(LayoutKind.Sequential)]
    private struct BITMAPINFOHEADER
    {
        public int biSize, biWidth, biHeight;
        public short biPlanes, biBitCount;
        public int biCompression, biSizeImage, biXPelsPerMeter, biYPelsPerMeter, biClrUsed, biClrImportant;
    }

    [DllImport("user32.dll")] private static extern IntPtr GetDC(IntPtr hwnd);
    [DllImport("user32.dll")] private static extern int ReleaseDC(IntPtr hwnd, IntPtr dc);
    [DllImport("gdi32.dll")] private static extern IntPtr CreateCompatibleDC(IntPtr dc);
    [DllImport("gdi32.dll")] private static extern bool DeleteDC(IntPtr dc);
    [DllImport("gdi32.dll")] private static extern IntPtr SelectObject(IntPtr dc, IntPtr obj);
    [DllImport("gdi32.dll")] private static extern bool DeleteObject(IntPtr obj);
    [DllImport("gdi32.dll")] private static extern bool BitBlt(IntPtr dst, int x, int y, int w, int h, IntPtr src, int sx, int sy, uint rop);
    [DllImport("gdi32.dll")]
    private static extern IntPtr CreateDIBSection(IntPtr dc, ref BITMAPINFOHEADER bmi, uint usage, out IntPtr bits, IntPtr section, uint offset);

    private const uint SRCCOPY = 0x00CC0020;

    private IntPtr _memDc, _bmp, _old, _bits;
    private int _w, _h;

    private void Ensure(int w, int h)
    {
        if (_bmp != IntPtr.Zero && w == _w && h == _h) return;
        Free();
        var screen = GetDC(IntPtr.Zero);
        _memDc = CreateCompatibleDC(screen);
        var bmi = new BITMAPINFOHEADER
        {
            biSize = Marshal.SizeOf<BITMAPINFOHEADER>(), biWidth = w, biHeight = -h, // сверху вниз
            biPlanes = 1, biBitCount = 32,
        };
        _bmp = CreateDIBSection(screen, ref bmi, 0, out _bits, IntPtr.Zero, 0);
        ReleaseDC(IntPtr.Zero, screen);
        _old = SelectObject(_memDc, _bmp);
        _w = w;
        _h = h;
    }

    /// <summary>Снимок прямоугольника экрана (физические пиксели) в оттенках серого.</summary>
    public GrayImage Capture(ScreenRect r)
    {
        Ensure(r.Width, r.Height);
        var screen = GetDC(IntPtr.Zero);
        BitBlt(_memDc, 0, 0, r.Width, r.Height, screen, r.Left, r.Top, SRCCOPY);
        ReleaseDC(IntPtr.Zero, screen);

        var img = new GrayImage(r.Width, r.Height);
        var row = new byte[r.Width * 4];
        for (int y = 0; y < r.Height; y++)
        {
            Marshal.Copy(_bits + y * r.Width * 4, row, 0, row.Length);
            int o = y * r.Width;
            for (int x = 0; x < r.Width; x++)
            {
                int i = x * 4; // BGRA
                img.Pixels[o + x] = (byte)((row[i] * 29 + row[i + 1] * 150 + row[i + 2] * 77) >> 8);
            }
        }
        return img;
    }

    private void Free()
    {
        if (_memDc != IntPtr.Zero)
        {
            SelectObject(_memDc, _old);
            DeleteDC(_memDc);
        }
        if (_bmp != IntPtr.Zero) DeleteObject(_bmp);
        _memDc = _bmp = _old = _bits = IntPtr.Zero;
    }

    public void Dispose() => Free();
}
