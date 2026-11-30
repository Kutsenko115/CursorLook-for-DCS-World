namespace CursorLook.Core;

public enum CalAxis { Yaw, Pitch }

/// <summary>Одна отметка мастера: модельный поворот камеры от исходной позы и где на экране оказалась та же точка.</summary>
public readonly record struct CalMark(double DeltaDeg, double U, double V);

public readonly record struct CalResult(double Focal, double Factor, double RmsPx, bool Ok);

public readonly record struct TrackSolveResult(
    double Focal, double Factor, double Pitch0, double RmsPx, int Points, int Tracks, bool Ok);

public readonly record struct JointSolveResult(
    double Focal, double YawFactor, double PitchFactor, double Pitch0, double RmsPx, int Points, bool Ok);

/// <summary>
/// Мастер «три клика». Пользователь наводит курсор на одну и ту же точку кабины при
/// нескольких поворотах камеры. Неизвестные: фокусное расстояние f и множитель c —
/// во сколько раз реальный поворот камеры в игре больше модельного (со знаком).
/// Подбираются так, чтобы модель предсказала отмеченные пиксели.
/// </summary>
public static class CalibrationSolver
{
    public static CalResult Solve(IReadOnlyList<CalMark> marks, CalAxis axis, double yaw0, double pitch0)
    {
        if (marks.Count < 3)
            return new CalResult(0, 0, double.NaN, false);

        double Cost(double f, double c)
        {
            var m0 = marks[0];
            var dW = ViewMath.CamToWorld(ViewMath.Unproject(m0.U, m0.V, f), yaw0, pitch0);
            double sum = 0;
            for (int i = 1; i < marks.Count; i++)
            {
                var m = marks[i];
                double y = axis == CalAxis.Yaw ? yaw0 + c * m.DeltaDeg : yaw0;
                double p = axis == CalAxis.Pitch ? pitch0 + c * m.DeltaDeg : pitch0;
                if (!ViewMath.Project(ViewMath.WorldToCam(dW, y, p), f, out double u, out double v))
                    return double.MaxValue;
                sum += (u - m.U) * (u - m.U) + (v - m.V) * (v - m.V);
            }
            return sum;
        }

        // Грубый перебор: f логарифмически, c по обе стороны от нуля.
        double bestF = 0, bestC = 0, best = double.MaxValue;
        const int nf = 160, nc = 240;
        double lfMin = Math.Log(150), lfMax = Math.Log(10000);
        for (int i = 0; i <= nf; i++)
        {
            double f = Math.Exp(lfMin + (lfMax - lfMin) * i / nf);
            for (int j = 0; j <= nc; j++)
            {
                double c = -3.0 + 6.0 * j / nc;
                if (Math.Abs(c) < 0.15) continue;
                double e = Cost(f, c);
                if (e < best) { best = e; bestF = f; bestC = c; }
            }
        }

        // Уточнение: Нелдер–Мид в координатах (ln f, c) — f и c сильно связаны (узкая «долина»).
        double CostL(double lf, double c) => Cost(Math.Exp(lf), c);
        var (lfBest, cBest, eBest) = NelderMead(CostL, Math.Log(bestF), bestC, 0.05, 0.05);
        (lfBest, cBest, eBest) = NelderMead(CostL, lfBest, cBest, 0.01, 0.01);
        if (eBest < best) { best = eBest; bestF = Math.Exp(lfBest); bestC = cBest; }

        double rms = Math.Sqrt(best / Math.Max(1, marks.Count - 1));
        return new CalResult(bestF, bestC, rms, rms < 25);
    }

    private static (double X, double Y, double F) NelderMead(Func<double, double, double> fn, double x0, double y0, double sx, double sy)
    {
        var p = new (double X, double Y, double F)[3];
        p[0] = (x0, y0, fn(x0, y0));
        p[1] = (x0 + sx, y0, fn(x0 + sx, y0));
        p[2] = (x0, y0 + sy, fn(x0, y0 + sy));

        for (int iter = 0; iter < 4000; iter++)
        {
            Array.Sort(p, (a, b) => a.F.CompareTo(b.F));
            if (Math.Abs(p[2].F - p[0].F) < 1e-12 && Math.Abs(p[2].X - p[0].X) + Math.Abs(p[2].Y - p[0].Y) < 1e-12)
                break;

            double cx = (p[0].X + p[1].X) / 2, cy = (p[0].Y + p[1].Y) / 2;
            double rx = cx + (cx - p[2].X), ry = cy + (cy - p[2].Y);
            double fr = fn(rx, ry);
            if (fr < p[0].F)
            {
                double ex = cx + 2 * (cx - p[2].X), ey = cy + 2 * (cy - p[2].Y);
                double fe = fn(ex, ey);
                p[2] = fe < fr ? (ex, ey, fe) : (rx, ry, fr);
            }
            else if (fr < p[1].F)
            {
                p[2] = (rx, ry, fr);
            }
            else
            {
                double kx = cx + 0.5 * (p[2].X - cx), ky = cy + 0.5 * (p[2].Y - cy);
                double fk = fn(kx, ky);
                if (fk < p[2].F)
                {
                    p[2] = (kx, ky, fk);
                }
                else
                {
                    for (int i = 1; i < 3; i++)
                    {
                        double nx = p[0].X + 0.5 * (p[i].X - p[0].X), ny = p[0].Y + 0.5 * (p[i].Y - p[0].Y);
                        p[i] = (nx, ny, fn(nx, ny));
                    }
                }
            }
        }
        Array.Sort(p, (a, b) => a.F.CompareTo(b.F));
        return p[0];
    }

    /// <summary>
    /// Автокалибровка: несколько деталей кабины отслежены по кадрам при пошаговом повороте камеры.
    /// Каждый трек — отметки одной детали (первая — при нулевом повороте).
    /// Неизвестные: f, c и, по желанию, реальный наклон камеры pitch0 в исходной позе
    /// (при повороте по yaw наклонённой камеры детали смещаются ещё и по вертикали — по этому он и находится).
    /// </summary>
    public static TrackSolveResult SolveTracks(IReadOnlyList<IReadOnlyList<CalMark>> tracks, CalAxis axis,
        double yaw0, double pitch0, bool fitPitch0)
    {
        var usable = tracks.Where(t => t.Count >= 3).ToList();
        int points = usable.Sum(t => t.Count - 1);
        if (usable.Count == 0 || points < 4)
            return new TrackSolveResult(0, 0, pitch0, double.NaN, points, usable.Count, false);

        double Cost(double f, double c, double p0)
        {
            double sum = 0;
            foreach (var t in usable)
            {
                var m0 = t[0];
                var dW = ViewMath.CamToWorld(ViewMath.Unproject(m0.U, m0.V, f), yaw0, p0);
                for (int i = 1; i < t.Count; i++)
                {
                    var m = t[i];
                    double y = axis == CalAxis.Yaw ? yaw0 + c * m.DeltaDeg : yaw0;
                    double p = axis == CalAxis.Pitch ? p0 + c * m.DeltaDeg : p0;
                    if (!ViewMath.Project(ViewMath.WorldToCam(dW, y, p), f, out double u, out double v))
                        return double.MaxValue;
                    sum += (u - m.U) * (u - m.U) + (v - m.V) * (v - m.V);
                }
            }
            return sum;
        }

        double bestF = 0, bestC = 0, best = double.MaxValue;
        const int nf = 120, nc = 160;
        double lfMin = Math.Log(150), lfMax = Math.Log(10000);
        for (int i = 0; i <= nf; i++)
        {
            double f = Math.Exp(lfMin + (lfMax - lfMin) * i / nf);
            for (int j = 0; j <= nc; j++)
            {
                double c = -3.0 + 6.0 * j / nc;
                if (Math.Abs(c) < 0.15) continue;
                double e = Cost(f, c, pitch0);
                if (e < best) { best = e; bestF = f; bestC = c; }
            }
        }

        double bestP = pitch0;
        if (fitPitch0)
        {
            double Fn(double[] x) => Cost(Math.Exp(x[0]), x[1], Math.Clamp(x[2], -45, 45));
            var x0 = new[] { Math.Log(bestF), bestC, pitch0 };
            var (x, e) = NelderMeadN(Fn, x0, new[] { 0.05, 0.05, 3.0 });
            (x, e) = NelderMeadN(Fn, x, new[] { 0.01, 0.01, 0.5 });
            if (e < best) { best = e; bestF = Math.Exp(x[0]); bestC = x[1]; bestP = Math.Clamp(x[2], -45, 45); }
        }
        else
        {
            double Fn(double[] x) => Cost(Math.Exp(x[0]), x[1], pitch0);
            var (x, e) = NelderMeadN(Fn, new[] { Math.Log(bestF), bestC }, new[] { 0.05, 0.05 });
            (x, e) = NelderMeadN(Fn, x, new[] { 0.01, 0.01 });
            if (e < best) { best = e; bestF = Math.Exp(x[0]); bestC = x[1]; }
        }

        double rms = Math.Sqrt(best / points);
        return new TrackSolveResult(bestF, bestC, bestP, rms, points, usable.Count, rms < 4);
    }

    /// <summary>
    /// Совместное решение по обеим осям: одно фокусное расстояние (пиксели квадратные),
    /// свои множители для yaw и pitch и общий наклон pitch0. Начальное приближение — раздельные решения.
    /// </summary>
    public static JointSolveResult SolveJoint(IReadOnlyList<IReadOnlyList<CalMark>> yawTracks,
        IReadOnlyList<IReadOnlyList<CalMark>> pitchTracks, TrackSolveResult yawGuess, TrackSolveResult pitchGuess)
    {
        var yt = yawTracks.Where(t => t.Count >= 3).ToList();
        var pt = pitchTracks.Where(t => t.Count >= 3).ToList();
        int points = yt.Sum(t => t.Count - 1) + pt.Sum(t => t.Count - 1);

        double AxisCost(List<IReadOnlyList<CalMark>> tracks, CalAxis axis, double f, double c, double p0)
        {
            double sum = 0;
            foreach (var t in tracks)
            {
                var m0 = t[0];
                var dW = ViewMath.CamToWorld(ViewMath.Unproject(m0.U, m0.V, f), 0, p0);
                for (int i = 1; i < t.Count; i++)
                {
                    var m = t[i];
                    double y = axis == CalAxis.Yaw ? c * m.DeltaDeg : 0;
                    double p = axis == CalAxis.Pitch ? p0 + c * m.DeltaDeg : p0;
                    if (!ViewMath.Project(ViewMath.WorldToCam(dW, y, p), f, out double u, out double v))
                        return double.MaxValue / 4;
                    sum += (u - m.U) * (u - m.U) + (v - m.V) * (v - m.V);
                }
            }
            return sum;
        }

        double Fn(double[] x)
        {
            double f = Math.Exp(x[0]), p0 = Math.Clamp(x[3], -45, 45);
            return AxisCost(yt, CalAxis.Yaw, f, x[1], p0) + AxisCost(pt, CalAxis.Pitch, f, x[2], p0);
        }

        double f0 = Math.Sqrt(yawGuess.Focal * pitchGuess.Focal);
        var start = new[] { Math.Log(f0), yawGuess.Factor, pitchGuess.Factor, yawGuess.Pitch0 };
        var (xb, e) = NelderMeadN(Fn, start, new[] { 0.05, 0.05, 0.05, 2.0 });
        (xb, e) = NelderMeadN(Fn, xb, new[] { 0.01, 0.01, 0.01, 0.5 });
        double rms = Math.Sqrt(e / Math.Max(1, points));
        return new JointSolveResult(Math.Exp(xb[0]), xb[1], xb[2], Math.Clamp(xb[3], -45, 45), rms, points, rms < 4);
    }

    /// <summary>Нелдер–Мид для N переменных.</summary>
    public static (double[] X, double F) NelderMeadN(Func<double[], double> fn, double[] start, double[] step, int maxIter = 6000)
    {
        int n = start.Length;
        var pts = new double[n + 1][];
        var val = new double[n + 1];
        for (int i = 0; i <= n; i++)
        {
            pts[i] = (double[])start.Clone();
            if (i > 0) pts[i][i - 1] += step[i - 1];
            val[i] = fn(pts[i]);
        }

        var idx = Enumerable.Range(0, n + 1).ToArray();
        for (int iter = 0; iter < maxIter; iter++)
        {
            Array.Sort(idx, (a, b) => val[a].CompareTo(val[b]));
            int best = idx[0], worst = idx[n], second = idx[n - 1];
            double spread = 0;
            for (int i = 1; i <= n; i++)
                for (int k = 0; k < n; k++)
                    spread = Math.Max(spread, Math.Abs(pts[idx[i]][k] - pts[best][k]));
            if (spread < 1e-10 && Math.Abs(val[worst] - val[best]) < 1e-12)
                break;

            var centroid = new double[n];
            for (int i = 0; i < n; i++)
                for (int k = 0; k < n; k++)
                    centroid[k] += pts[idx[i]][k] / n;

            double[] Along(double t)
            {
                var r = new double[n];
                for (int k = 0; k < n; k++) r[k] = centroid[k] + t * (pts[worst][k] - centroid[k]);
                return r;
            }

            var xr = Along(-1); double fr = fn(xr);
            if (fr < val[best])
            {
                var xe = Along(-2); double fe = fn(xe);
                if (fe < fr) { pts[worst] = xe; val[worst] = fe; } else { pts[worst] = xr; val[worst] = fr; }
            }
            else if (fr < val[second])
            {
                pts[worst] = xr; val[worst] = fr;
            }
            else
            {
                var xc = Along(0.5); double fc = fn(xc);
                if (fc < val[worst])
                {
                    pts[worst] = xc; val[worst] = fc;
                }
                else
                {
                    for (int i = 1; i <= n; i++)
                    {
                        int j = idx[i];
                        for (int k = 0; k < n; k++) pts[j][k] = pts[best][k] + 0.5 * (pts[j][k] - pts[best][k]);
                        val[j] = fn(pts[j]);
                    }
                }
            }
        }
        int b = 0;
        for (int i = 1; i <= n; i++) if (val[i] < val[b]) b = i;
        return (pts[b], val[b]);
    }

    /// <summary>
    /// Модельный поворот для последней отметки (со знаком): точка из <paramref name="offset"/>
    /// уходит примерно на 80% к противоположному краю экрана. Больше угол — точнее
    /// разделяются f и c. Поворот в сторону точки (положительный offset → положительный угол).
    /// </summary>
    public static double SuggestSpan(double offset, double halfExtent, double focal)
    {
        double from = Math.Abs(Math.Atan(offset / focal)) / ViewMath.Deg;
        double to = Math.Atan(0.8 * halfExtent / focal) / ViewMath.Deg;
        return (offset < 0 ? -1 : 1) * (from + to);
    }
}
