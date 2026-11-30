using System.Globalization;
using CursorLook.Core;
using Xunit.Abstractions;

namespace CursorLook.Tests;

/// <summary>Разбор сырых треков автокалибровки (файл задаётся переменной CURSORLOOK_TRACKS). Без файла — пропуск.</summary>
public class TrackDumpAnalysis
{
    private readonly ITestOutputHelper _out;
    public TrackDumpAnalysis(ITestOutputHelper o) => _out = o;

    [Fact]
    public void Analyze()
    {
        var path = Environment.GetEnvironmentVariable("CURSORLOOK_TRACKS");
        if (string.IsNullOrEmpty(path) || !File.Exists(path)) return;
        var inv = CultureInfo.InvariantCulture;
        var lines = File.ReadAllLines(path);
        var head = lines[0].Split(' ');
        double width = double.Parse(head[1], inv), pitchRef = double.Parse(head[4], inv);
        var eye = new Vec3(0, double.Parse(head[7], inv), double.Parse(head[6], inv));
        var tracks = new SortedDictionary<int, List<CalSample>>();
        foreach (var l in lines.Skip(1))
        {
            var p = l.Split(' ');
            int i = int.Parse(p[0], inv);
            if (!tracks.TryGetValue(i, out var list)) tracks[i] = list = new List<CalSample>();
            list.Add(new CalSample(double.Parse(p[1], inv), double.Parse(p[2], inv), double.Parse(p[3], inv), double.Parse(p[4], inv), p.Length > 5 ? double.Parse(p[5], inv) : 0));
        }
        double fovEnv = double.TryParse(Environment.GetEnvironmentVariable("CURSORLOOK_SIMFOV"), NumberStyles.Float, inv, out var fv) ? fv : 78;
        double f = ViewMath.FocalFromFov(width, fovEnv);
        _out.WriteLine($"width {width}, f(true) {f:F1}, pitchRef {pitchRef}, eye {eye}");
        foreach (var (i, t) in tracks)
        {
            if (t.Count < 3) { _out.WriteLine($"{i}: {t.Count} pts"); continue; }
            var (w, c) = ParallaxSolver.BestW(t, f, 1, 1, 0, pitchRef, eye);
            double c0 = ParallaxSolver.TrackCost(t, f, 1, 1, 0, pitchRef, eye, 0);
            _out.WriteLine($"{i,3}: n={t.Count,2} start=({t[0].U,7:F1},{t[0].V,7:F1}) pose0=({t[0].YawM:F1},{t[0].PitchM:F1})  w={w:F2} rms={Math.Sqrt(c / (t.Count - 1)):F2}  rms(w=0)={Math.Sqrt(c0 / (t.Count - 1)):F2}");
        }
        var all = tracks.Values.Select(v => (IReadOnlyList<CalSample>)v).ToList();
        var r = ParallaxSolver.Solve(all, pitchRef, eye, f * 0.9, 1.0, 0);
        _out.WriteLine($"solve from near-truth: f={r.Focal:F1} cY={r.YawFactor:F3} cP={r.PitchFactor:F3} p0={r.Pitch0:F2} rms={r.RmsPx:F2} flat={r.RmsNoParallaxPx:F2}");
    }
}
