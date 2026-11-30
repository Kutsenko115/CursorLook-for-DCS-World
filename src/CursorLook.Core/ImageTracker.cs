namespace CursorLook.Core;

/// <summary>Полутоновое изображение, 1 байт на пиксель, построчно.</summary>
public sealed class GrayImage
{
    public int Width { get; }
    public int Height { get; }
    public byte[] Pixels { get; }

    public GrayImage(int width, int height, byte[]? pixels = null)
    {
        Width = width;
        Height = height;
        Pixels = pixels ?? new byte[width * height];
    }

    public byte this[int x, int y] => Pixels[y * Width + x];
}

/// <summary>
/// Слежение за деталями картинки между кадрами: выбор контрастных участков (критерий Ши–Томаси)
/// и поиск участка нормированной кросс-корреляцией с субпиксельным уточнением.
/// </summary>
public static class ImageTracker
{
    /// <summary>
    /// Выбрать до <paramref name="count"/> участков с выраженной текстурой по обеим осям
    /// (углы, винты, надписи — не ровные края и не однотонные области) в прямоугольнике поиска.
    /// </summary>
    public static List<(int X, int Y, double Score)> PickFeatures(GrayImage img, int x0, int y0, int x1, int y1,
        int half, int count, int minDistance)
    {
        var cand = new List<(int X, int Y, double Score)>();
        int step = Math.Max(4, half / 2);
        x0 = Math.Max(x0, half + 2); y0 = Math.Max(y0, half + 2);
        x1 = Math.Min(x1, img.Width - half - 3); y1 = Math.Min(y1, img.Height - half - 3);

        for (int cy = y0; cy <= y1; cy += step)
        {
            for (int cx = x0; cx <= x1; cx += step)
            {
                double sxx = 0, syy = 0, sxy = 0;
                for (int y = cy - half; y <= cy + half; y += 2)
                {
                    for (int x = cx - half; x <= cx + half; x += 2)
                    {
                        double gx = img[x + 1, y] - img[x - 1, y];
                        double gy = img[x, y + 1] - img[x, y - 1];
                        sxx += gx * gx; syy += gy * gy; sxy += gx * gy;
                    }
                }
                // Меньшее собственное значение структурного тензора.
                double tr = sxx + syy, det = sxx * syy - sxy * sxy;
                double minEig = tr / 2 - Math.Sqrt(Math.Max(0, tr * tr / 4 - det));
                cand.Add((cx, cy, minEig));
            }
        }

        cand.Sort((a, b) => b.Score.CompareTo(a.Score));
        var picked = new List<(int X, int Y, double Score)>();
        double d2 = (double)minDistance * minDistance;
        foreach (var c in cand)
        {
            if (picked.Count >= count) break;
            if (c.Score <= 0) break;
            if (picked.All(p => (p.X - c.X) * (p.X - c.X) + (p.Y - c.Y) * (p.Y - c.Y) >= d2))
                picked.Add(c);
        }
        return picked;
    }

    /// <summary>Вырезать шаблон (2·half+1)² с центром в (cx, cy).</summary>
    public static float[] Template(GrayImage img, int cx, int cy, int half)
    {
        int n = 2 * half + 1;
        var t = new float[n * n];
        for (int y = 0; y < n; y++)
            for (int x = 0; x < n; x++)
                t[y * n + x] = img[cx - half + x, cy - half + y];
        return t;
    }

    /// <summary>
    /// Найти шаблон в <paramref name="img"/> вблизи (px, py) в пределах ±rx, ±ry.
    /// Возвращает субпиксельный центр и коэффициент корреляции (1 — идеально).
    /// </summary>
    public static bool Match(float[] template, int half, GrayImage img, int px, int py, int rx, int ry,
        out double mx, out double my, out double score)
    {
        int n = 2 * half + 1, nn = n * n;
        double tMean = 0;
        for (int i = 0; i < nn; i++) tMean += template[i];
        tMean /= nn;
        double tVar = 0;
        var tc = new float[nn];
        for (int i = 0; i < nn; i++) { tc[i] = (float)(template[i] - tMean); tVar += tc[i] * tc[i]; }

        mx = my = score = 0;
        if (tVar < 1e-6) return false;

        int xMin = Math.Max(half, px - rx), xMax = Math.Min(img.Width - half - 1, px + rx);
        int yMin = Math.Max(half, py - ry), yMax = Math.Min(img.Height - half - 1, py + ry);
        if (xMin > xMax || yMin > yMax) return false;

        int w = xMax - xMin + 1, h = yMax - yMin + 1;
        var map = new double[w * h];
        double best = double.MinValue;
        int bx = 0, by = 0;
        var p = img.Pixels;
        int stride = img.Width;

        for (int cy = yMin; cy <= yMax; cy++)
        {
            for (int cx = xMin; cx <= xMax; cx++)
            {
                double sum = 0, sum2 = 0, cross = 0;
                int ti = 0;
                for (int y = 0; y < n; y++)
                {
                    int row = (cy - half + y) * stride + (cx - half);
                    for (int x = 0; x < n; x++, ti++)
                    {
                        double v = p[row + x];
                        sum += v; sum2 += v * v; cross += v * tc[ti];
                    }
                }
                double var = sum2 - sum * sum / nn;
                double ncc = var > 1e-6 ? cross / Math.Sqrt(var * tVar) : 0;
                map[(cy - yMin) * w + (cx - xMin)] = ncc;
                if (ncc > best) { best = ncc; bx = cx; by = cy; }
            }
        }

        // Пик на границе окна поиска — настоящий максимум может быть дальше.
        if (bx == xMin || bx == xMax || by == yMin || by == yMax)
        {
            score = best;
            mx = bx; my = by;
            return false;
        }

        // Субпиксельное уточнение: корреляция на сетке смещений 0.05 пикс с билинейной интерполяцией.
        double bestSub = best, ox = 0, oy = 0;
        if (bx - half - 2 >= 0 && by - half - 2 >= 0 && bx + half + 2 < img.Width && by + half + 2 < img.Height)
        {
            for (int pass = 0; pass < 2; pass++)
            {
                double stepS = pass == 0 ? 0.1 : 0.02, range = pass == 0 ? 0.6 : 0.1;
                double cx0 = ox, cy0 = oy;
                for (double dy = -range; dy <= range + 1e-9; dy += stepS)
                {
                    for (double dx = -range; dx <= range + 1e-9; dx += stepS)
                    {
                        double v = NccAt(tc, tVar, half, img, bx + cx0 + dx, by + cy0 + dy);
                        if (v > bestSub) { bestSub = v; ox = cx0 + dx; oy = cy0 + dy; }
                    }
                }
            }
        }

        mx = bx + ox;
        my = by + oy;
        score = bestSub;
        return true;
    }

    private static double NccAt(float[] tc, double tVar, int half, GrayImage img, double cx, double cy)
    {
        int n = 2 * half + 1, nn = n * n;
        double x0 = cx - half, y0 = cy - half;
        int ix = (int)Math.Floor(x0), iy = (int)Math.Floor(y0);
        double fx = x0 - ix, fy = y0 - iy;
        double w00 = (1 - fx) * (1 - fy), w10 = fx * (1 - fy), w01 = (1 - fx) * fy, w11 = fx * fy;
        var p = img.Pixels;
        int stride = img.Width;
        double sum = 0, sum2 = 0, cross = 0;
        int ti = 0;
        for (int y = 0; y < n; y++)
        {
            int r0 = (iy + y) * stride + ix, r1 = r0 + stride;
            for (int x = 0; x < n; x++, ti++)
            {
                double v = w00 * p[r0 + x] + w10 * p[r0 + x + 1] + w01 * p[r1 + x] + w11 * p[r1 + x + 1];
                sum += v; sum2 += v * v; cross += v * tc[ti];
            }
        }
        double var = sum2 - sum * sum / nn;
        return var > 1e-6 ? cross / Math.Sqrt(var * tVar) : 0;
    }
}
