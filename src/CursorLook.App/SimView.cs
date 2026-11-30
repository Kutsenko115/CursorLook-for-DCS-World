using System.Globalization;
using System.Windows;
using System.Windows.Media;
using CursorLook.Core;

namespace CursorLook.App;

/// <summary>
/// «Игра» для проверки без DCS: рисует неподвижные в мире точки и линии
/// с той же проекцией, что и движок, и с позой движка, задержанной на <see cref="DelaySeconds"/>.
/// Если всё верно, системный курсор «прилипает» к точкам сетки, пока камера доворачивает.
/// </summary>
public sealed class SimView : FrameworkElement
{
    public PoseHistory? History { get; set; }
    public double Fov { get; set; } = 78;
    public double DelaySeconds { get; set; } = 0.02;

    private static readonly Brush Sky = new LinearGradientBrush(Color.FromRgb(0x1d, 0x2b, 0x3c), Color.FromRgb(0x0e, 0x14, 0x1c), 90);
    private static readonly Pen GridPen = new(new SolidColorBrush(Color.FromArgb(0x70, 0x9f, 0xc8, 0xff)), 1);
    private static readonly Pen HorizonPen = new(new SolidColorBrush(Color.FromArgb(0xd0, 0xff, 0xc0, 0x60)), 2);
    private static readonly Brush DotBrush = new SolidColorBrush(Color.FromArgb(0xc0, 0xd0, 0xe8, 0xff));
    private static readonly Pen CrossPen = new(new SolidColorBrush(Color.FromArgb(0x90, 0xff, 0xff, 0xff)), 1);
    private static readonly Typeface Face = new("Segoe UI");

    private static readonly (double Yaw, double Pitch, string Name, Color Color)[] Buttons =
    {
        (0, -25, "Sim_B_Center", Colors.Orange), (-30, -30, "Sim_B_L", Colors.LimeGreen), (30, -30, "Sim_B_R", Colors.DeepSkyBlue),
        (-60, -35, "Sim_B_LP", Colors.Gold), (60, -35, "Sim_B_RP", Colors.Violet), (0, 15, "", Colors.Lime),
        (-100, -10, "Sim_B_LB", Colors.Tomato), (100, -10, "Sim_B_RB", Colors.Tomato), (0, -50, "Sim_B_Down", Colors.Cyan),
    };

    /// <summary>Неповторяющиеся «детали» мира — чтобы было за что зацепиться автокалибровке.</summary>
    private static readonly (double Yaw, double Pitch, double SizeDeg, Brush Brush)[] Specks = MakeSpecks();

    private static (double, double, double, Brush)[] MakeSpecks()
    {
        var rnd = new Random(12345);
        var list = new (double, double, double, Brush)[1500];
        for (int i = 0; i < list.Length; i++)
        {
            byte g = (byte)rnd.Next(40, 255);
            var b = new SolidColorBrush(Color.FromRgb(g, (byte)(g * 0.9), (byte)(255 - g / 2)));
            b.Freeze();
            list[i] = (rnd.NextDouble() * 360 - 180, rnd.NextDouble() * 140 - 70, 0.15 + rnd.NextDouble() * 0.9, b);
        }
        return list;
    }

    // ---- «кабина»: глаз на шее как у F/A-18C, панель в 0.7 м ниже горизонта ----
    private static readonly Vec3 SimEye = new(0, 0.10, 0.05);
    private const double PanelDistance = 0.7, PanelTop = -12, PanelBottom = -72, PanelHalfWidth = 75;
    private static readonly Brush PanelBrush = new SolidColorBrush(Color.FromRgb(0x2a, 0x2d, 0x30));

    /// <summary>Точка панели (метры от центра вращения головы) в направлении (yaw, pitch) от глаза в покое.</summary>
    private static Vec3 PanelPoint(double yaw, double pitch) => SimEye + PanelDistance * ViewMath.AnglesToDir(yaw, pitch);

    private static readonly (Vec3 P, double Size, Brush Brush)[] PanelSpecks = MakePanelSpecks();

    private static (Vec3, double, Brush)[] MakePanelSpecks()
    {
        var rnd = new Random(777);
        var list = new (Vec3, double, Brush)[700];
        for (int i = 0; i < list.Length; i++)
        {
            byte g = (byte)rnd.Next(60, 255);
            var b = new SolidColorBrush(Color.FromRgb((byte)(255 - g / 3), g, (byte)(g / 2)));
            b.Freeze();
            double yaw = rnd.NextDouble() * 2 * PanelHalfWidth - PanelHalfWidth;
            double pitch = PanelBottom + 2 + rnd.NextDouble() * (PanelTop - PanelBottom - 4);
            list[i] = (PanelPoint(yaw, pitch), 0.002 + rnd.NextDouble() * 0.008, b);
        }
        return list;
    }

    static SimView()
    {
        PanelBrush.Freeze();
        Sky.Freeze(); GridPen.Freeze(); HorizonPen.Freeze(); DotBrush.Freeze(); CrossPen.Freeze();
    }

    protected override void OnRender(DrawingContext dc)
    {
        double w = ActualWidth, h = ActualHeight;
        if (w < 10 || h < 10) return;
        dc.PushClip(new RectangleGeometry(new Rect(0, 0, w, h)));
        dc.DrawRectangle(Sky, null, new Rect(0, 0, w, h));

        var (yaw, pitch, roll) = History?.Sample(DelaySeconds) ?? (0.0, 0.0, 0.0);
        double f = ViewMath.FocalFromFov(w, Fov);
        double cx = w / 2, cy = h / 2;

        bool ToScreen(double wy, double wp, out Point pt)
        {
            var d = ViewMath.WorldToCam(ViewMath.AnglesToDir(wy, wp), yaw, pitch, roll);
            if (d.Z < 0.05 || !ViewMath.Project(d, f, out double u, out double v)) { pt = default; return false; }
            pt = new Point(cx + u, cy - v);
            return Math.Abs(u) < 4 * w && Math.Abs(v) < 4 * h;
        }

        // Близкая точка «кабины»: голова вращается вокруг шеи, глаз смещён на SimEye — как в DCS.
        var eyeNow = ViewMath.CamToWorld(SimEye, yaw, pitch, roll);
        bool NearToScreen(Vec3 P, out Point pt)
        {
            var d = ViewMath.WorldToCam(P - eyeNow, yaw, pitch, roll);
            if (d.Z < 0.05 || !ViewMath.Project(d, f, out double u, out double v)) { pt = default; return false; }
            pt = new Point(cx + u, cy - v);
            return Math.Abs(u) < 4 * w && Math.Abs(v) < 4 * h;
        }

        void Polyline(Func<double, (double, double)> at, double from, double to, double step, Pen pen)
        {
            var geo = new StreamGeometry();
            using (var g = geo.Open())
            {
                bool open = false;
                for (double t = from; t <= to + 1e-9; t += step)
                {
                    var (a, b) = at(t);
                    if (ToScreen(a, b, out var p))
                    {
                        if (!open) { g.BeginFigure(p, false, false); open = true; }
                        else g.LineTo(p, true, false);
                    }
                    else open = false;
                }
            }
            geo.Freeze();
            dc.DrawGeometry(null, pen, geo);
        }

        for (int py = -75; py <= 75; py += 15)
            Polyline(t => (t, py), -180, 180, 2, py == 0 ? HorizonPen : GridPen);
        for (int yy = -180; yy < 180; yy += 15)
            Polyline(t => (yy, t), -80, 80, 2, GridPen);

        for (int yy = -180; yy < 180; yy += 5)
            for (int py = -75; py <= 75; py += 5)
                if (ToScreen(yy, py, out var p))
                    dc.DrawEllipse(DotBrush, null, p, 1.6, 1.6);

        foreach (var sp in Specks)
        {
            if (!ToScreen(sp.Yaw, sp.Pitch, out var p) || p.X < -20 || p.Y < -20 || p.X > w + 20 || p.Y > h + 20) continue;
            double r = f * Math.Tan(sp.SizeDeg * ViewMath.Deg);
            dc.DrawRectangle(sp.Brush, null, new Rect(p.X - r, p.Y - r * 0.6, 2 * r, 1.2 * r));
        }

        // Приборная панель в 0.7 м: подложка ячейками 5°×5° и детали на ней.
        var panelGeo = new StreamGeometry();
        using (var g = panelGeo.Open())
        {
            for (double py = PanelTop; py > PanelBottom; py -= 5)
            {
                for (double yy = -PanelHalfWidth; yy < PanelHalfWidth; yy += 5)
                {
                    if (!NearToScreen(PanelPoint(yy, py), out var a) || !NearToScreen(PanelPoint(yy + 5, py), out var b2) ||
                        !NearToScreen(PanelPoint(yy + 5, py - 5), out var c2) || !NearToScreen(PanelPoint(yy, py - 5), out var d2))
                        continue;
                    g.BeginFigure(a, true, true);
                    g.PolyLineTo(new[] { b2, c2, d2 }, false, false);
                }
            }
        }
        panelGeo.Freeze();
        dc.DrawGeometry(PanelBrush, null, panelGeo);
        foreach (var sp in PanelSpecks)
        {
            if (!NearToScreen(sp.P, out var p) || p.X < -40 || p.Y < -40 || p.X > w + 40 || p.Y > h + 40) continue;
            double dist = (sp.P - eyeNow).Length;
            double r = f * sp.Size / dist;
            dc.DrawRectangle(sp.Brush, null, new Rect(p.X - r, p.Y - r * 0.6, 2 * r, 1.2 * r));
        }

        double dpi = VisualTreeHelper.GetDpi(this).PixelsPerDip;
        foreach (var b in Buttons)
        {
            Point p;
            if (b.Pitch < PanelTop ? !NearToScreen(PanelPoint(b.Yaw, b.Pitch), out p) : !ToScreen(b.Yaw, b.Pitch, out p)) continue;
            var brush = new SolidColorBrush(b.Color);
            dc.DrawEllipse(null, new Pen(brush, 2), p, 14, 14);
            dc.DrawEllipse(brush, null, p, 3, 3);
            var ft = new FormattedText(b.Name == "" ? "HUD" : Loc.T(b.Name), CultureInfo.CurrentCulture, FlowDirection.LeftToRight, Face, 13, brush, dpi);
            dc.DrawText(ft, new Point(p.X - ft.Width / 2, p.Y + 16));
        }

        dc.DrawLine(CrossPen, new Point(cx - 10, cy), new Point(cx + 10, cy));
        dc.DrawLine(CrossPen, new Point(cx, cy - 10), new Point(cx, cy + 10));

        var info = new FormattedText($"yaw {yaw,7:F1}°   pitch {pitch,6:F1}°   roll {roll,5:F1}°   FOV {Fov:F0}°   {Loc.F("Sim_Info", DelaySeconds * 1000)}",
            CultureInfo.CurrentCulture, FlowDirection.LeftToRight, new Typeface("Consolas"), 13, Brushes.White, dpi);
        dc.DrawText(info, new Point(8, h - 22));
        dc.Pop();
    }
}
