namespace CursorLook.Core;

/// <summary>Точка карты глубины: направление из глаза (в системе кабины) и обратное расстояние w = 1/D, 1/м.</summary>
public sealed class DepthSample
{
    public double Yaw { get; set; }
    public double Pitch { get; set; }
    public double W { get; set; }

    public DepthSample() { }
    public DepthSample(double yaw, double pitch, double w) { Yaw = yaw; Pitch = pitch; W = w; }
}

/// <summary>
/// Карта глубины кабины: по направлению взгляда — насколько близко то, что там видно.
/// Строится автокалибровкой. Между точками — сглаженное среднее; вдали от точек
/// значение плавно уходит к 0 (бесконечность, чистый поворот — как без карты).
/// </summary>
public sealed class DepthMap
{
    private const double SigmaDeg = 8.0;
    private const double PriorWeight = 0.05;

    private readonly Vec3[] _dirs;
    private readonly double[] _w;
    private readonly double? _constant;

    public int Count => _w.Length;

    public DepthMap(IEnumerable<DepthSample> samples)
    {
        var list = samples.ToList();
        _dirs = list.Select(s => ViewMath.AnglesToDir(s.Yaw, s.Pitch)).ToArray();
        _w = list.Select(s => Math.Max(0, s.W)).ToArray();
    }

    private DepthMap(double w)
    {
        _dirs = Array.Empty<Vec3>();
        _w = Array.Empty<double>();
        _constant = w;
    }

    /// <summary>Одинаковая глубина во всех направлениях (для тестов и простых случаев).</summary>
    public static DepthMap Constant(double w) => new(w);

    /// <summary>Обратное расстояние (1/м) для направления <paramref name="dirWorld"/> (единичный вектор).</summary>
    public double Lookup(Vec3 dirWorld)
    {
        if (_constant.HasValue) return _constant.Value;
        double cosLimit = Math.Cos(4 * SigmaDeg * ViewMath.Deg);
        double inv2s2 = 1.0 / (2 * Math.Pow(SigmaDeg * ViewMath.Deg, 2));
        double sw = 0, swv = 0;
        for (int i = 0; i < _dirs.Length; i++)
        {
            double c = Vec3.Dot(_dirs[i], dirWorld);
            if (c < cosLimit) continue;
            double a = Math.Acos(Math.Min(1, c));
            double k = Math.Exp(-a * a * inv2s2);
            sw += k;
            swv += k * _w[i];
        }
        return swv / (sw + PriorWeight);
    }
}
