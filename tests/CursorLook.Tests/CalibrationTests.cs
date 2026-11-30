using CursorLook.Core;

namespace CursorLook.Tests;

public class CalibrationTests
{
    /// <summary>Синтетика: «игра» с истинными f и c; отметки — где окажется точка (с округлением до пикселя).</summary>
    private static List<CalMark> Synth(CalAxis axis, double fTrue, double cTrue, double u0, double v0, double[] deltas, double pitch0 = 0)
    {
        var dW = ViewMath.CamToWorld(ViewMath.Unproject(u0, v0, fTrue), 0, pitch0);
        var list = new List<CalMark>();
        foreach (var d in deltas)
        {
            double y = axis == CalAxis.Yaw ? cTrue * d : 0;
            double p = axis == CalAxis.Pitch ? pitch0 + cTrue * d : pitch0;
            Assert.True(ViewMath.Project(ViewMath.WorldToCam(dW, y, p), fTrue, out double u, out double v));
            list.Add(new CalMark(d, Math.Round(u), Math.Round(v)));
        }
        return list;
    }

    [Theory]
    [InlineData(1567.0, 1.0)]
    [InlineData(1100.0, 0.8)]
    [InlineData(2200.0, -1.25)]
    public void Yaw_RecoversFocalAndFactor(double fTrue, double cTrue)
    {
        double u0 = 500, v0 = 40;
        double span = CalibrationSolver.SuggestSpan(u0, 960, fTrue) / Math.Abs(cTrue) * Math.Sign(cTrue);
        var marks = Synth(CalAxis.Yaw, fTrue, cTrue, u0, v0, new[] { 0, span * 0.4, span });
        var r = CalibrationSolver.Solve(marks, CalAxis.Yaw, 0, 0);
        Assert.True(r.Ok);
        Assert.InRange(r.Focal / fTrue, 0.95, 1.05);
        Assert.InRange(r.Factor / cTrue, 0.95, 1.05);
    }

    [Fact]
    public void Pitch_RecoversFocalAndFactor()
    {
        double fTrue = 1400, cTrue = 1.1;
        double v0 = 380;
        double span = CalibrationSolver.SuggestSpan(v0, 540, fTrue) / cTrue;
        var marks = Synth(CalAxis.Pitch, fTrue, cTrue, -60, v0, new[] { 0, span * 0.4, span });
        var r = CalibrationSolver.Solve(marks, CalAxis.Pitch, 0, 0);
        Assert.True(r.Ok);
        Assert.InRange(r.Focal / fTrue, 0.93, 1.07);
        Assert.InRange(r.Factor / cTrue, 0.95, 1.05);
    }
}
