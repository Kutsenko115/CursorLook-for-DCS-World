using CursorLook.Core;

namespace CursorLook.Tests;

public class AutoCalibrationTests
{
    /// <summary>Гладкая «текстура» — сумма синусоид; можно сдвигать на доли пикселя.</summary>
    private static GrayImage Texture(int w, int h, double shiftX, double shiftY, int seed, Func<int, int, bool>? flat = null)
    {
        var rnd = new Random(seed);
        var waves = Enumerable.Range(0, 24).Select(_ => (
            Fx: (rnd.NextDouble() - 0.5) * 0.5, Fy: (rnd.NextDouble() - 0.5) * 0.5,
            Ph: rnd.NextDouble() * Math.PI * 2, A: rnd.NextDouble())).ToArray();
        var img = new GrayImage(w, h);
        for (int y = 0; y < h; y++)
        {
            for (int x = 0; x < w; x++)
            {
                if (flat != null && flat(x, y)) { img.Pixels[y * w + x] = 100; continue; }
                double xs = x - shiftX, ys = y - shiftY, s = 0;
                foreach (var wv in waves) s += wv.A * Math.Sin(wv.Fx * xs + wv.Fy * ys + wv.Ph);
                img.Pixels[y * w + x] = (byte)Math.Clamp(128 + s * 12, 0, 255);
            }
        }
        return img;
    }

    [Theory]
    [InlineData(17.3, -4.6)]
    [InlineData(-40.8, 9.25)]
    [InlineData(0.4, 0.0)]
    public void Match_FindsSubpixelShift(double dx, double dy)
    {
        var a = Texture(300, 200, 0, 0, 7);
        var b = Texture(300, 200, dx, dy, 7);
        const int half = 16;
        var t = ImageTracker.Template(a, 150, 100, half);
        Assert.True(ImageTracker.Match(t, half, b, 150, 100, 60, 30, out double mx, out double my, out double score));
        Assert.True(score > 0.98, $"score {score}");
        Assert.InRange(mx - 150, dx - 0.12, dx + 0.12);
        Assert.InRange(my - 100, dy - 0.12, dy + 0.12);
    }

    [Fact]
    public void PickFeatures_AvoidsFlatAreas()
    {
        var img = Texture(400, 300, 0, 0, 3, (x, y) => x < 200);
        var f = ImageTracker.PickFeatures(img, 0, 0, 399, 299, 16, 5, 40);
        Assert.Equal(5, f.Count);
        Assert.All(f, p => Assert.True(p.X >= 200, $"feature at {p.X}"));
    }

    private static List<List<CalMark>> SynthTracks(CalAxis axis, double f, double c, double p0, IEnumerable<(double U, double V)> starts, double[] deltas, double noise, int seed)
    {
        var rnd = new Random(seed);
        var tracks = new List<List<CalMark>>();
        foreach (var (u0, v0) in starts)
        {
            var dW = ViewMath.CamToWorld(ViewMath.Unproject(u0, v0, f), 0, p0);
            var t = new List<CalMark>();
            foreach (var d in deltas)
            {
                double y = axis == CalAxis.Yaw ? c * d : 0;
                double p = axis == CalAxis.Pitch ? p0 + c * d : p0;
                ViewMath.Project(ViewMath.WorldToCam(dW, y, p), f, out double u, out double v);
                t.Add(new CalMark(d, u + (rnd.NextDouble() - 0.5) * 2 * noise, v + (rnd.NextDouble() - 0.5) * 2 * noise));
            }
            tracks.Add(t);
        }
        return tracks;
    }

    [Fact]
    public void SolveTracks_Yaw_RecoversFocalFactorAndPitchOffset()
    {
        double fTrue = 1186, cTrue = 2.05, p0True = -15.7;
        var starts = new[] { (300.0, 150.0), (420.0, -60.0), (200.0, -200.0), (520.0, 220.0), (350.0, 0.0) };
        var deltas = Enumerable.Range(0, 11).Select(i => i * 2.0 / cTrue).ToArray(); // до ~20° реального поворота
        var tracks = SynthTracks(CalAxis.Yaw, fTrue, cTrue, p0True, starts, deltas, 0.4, 1);
        var r = CalibrationSolver.SolveTracks(tracks, CalAxis.Yaw, 0, 0, fitPitch0: true);
        Assert.True(r.Ok, $"rms {r.RmsPx}");
        Assert.InRange(r.Focal / fTrue, 0.97, 1.03);
        Assert.InRange(r.Factor / cTrue, 0.97, 1.03);
        Assert.InRange(r.Pitch0, p0True - 2, p0True + 2);
    }

    [Fact]
    public void SolveJoint_RecoversAllParameters()
    {
        double f = 1186, cy = 1.9, cp = 0.85, p0 = -15.7;
        var yaw = SynthTracks(CalAxis.Yaw, f, cy, p0, new[] { (300.0, 150.0), (420.0, -60.0), (200.0, -200.0), (520.0, 220.0) },
            Enumerable.Range(0, 11).Select(i => i * 2.0 / cy).ToArray(), 0.5, 3);
        var pitch = SynthTracks(CalAxis.Pitch, f, cp, p0, new[] { (-200.0, 250.0), (100.0, 180.0), (300.0, 300.0) },
            Enumerable.Range(0, 8).Select(i => i * 2.0 / cp).ToArray(), 0.5, 4);
        var ry = CalibrationSolver.SolveTracks(yaw, CalAxis.Yaw, 0, 0, true);
        var rp = CalibrationSolver.SolveTracks(pitch, CalAxis.Pitch, 0, ry.Pitch0, false);
        var j = CalibrationSolver.SolveJoint(yaw, pitch, ry, rp);
        Assert.True(j.Ok, $"rms {j.RmsPx}");
        Assert.InRange(j.Focal / f, 0.985, 1.015);
        Assert.InRange(j.YawFactor / cy, 0.985, 1.015);
        Assert.InRange(j.PitchFactor / cp, 0.985, 1.015);
        Assert.InRange(j.Pitch0, p0 - 1, p0 + 1);
    }

    [Fact]
    public void SolveTracks_Pitch_RecoversFocalAndFactor()
    {
        double fTrue = 1300, cTrue = 0.9, p0 = -15.7;
        var starts = new[] { (-200.0, 250.0), (100.0, 180.0), (300.0, 300.0), (0.0, 120.0) };
        var deltas = Enumerable.Range(0, 8).Select(i => i * 2.0).ToArray();
        var tracks = SynthTracks(CalAxis.Pitch, fTrue, cTrue, p0, starts, deltas, 0.4, 2);
        var r = CalibrationSolver.SolveTracks(tracks, CalAxis.Pitch, 0, p0, fitPitch0: false);
        Assert.True(r.Ok, $"rms {r.RmsPx}");
        Assert.InRange(r.Focal / fTrue, 0.96, 1.04);
        Assert.InRange(r.Factor / cTrue, 0.97, 1.03);
    }
}
