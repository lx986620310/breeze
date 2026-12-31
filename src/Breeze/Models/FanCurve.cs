namespace Breeze.Models;

public sealed record CurvePoint(double TemperatureC, double Percent);

/// <summary>
/// Piecewise-linear temperature-to-duty curve with guaranteed monotonic temperature knots.
/// Temperature axis is fixed to 30–100 °C; duty axis to 0–100 %.
/// </summary>
public sealed class FanCurve
{
    public const double MinTemp = 30;
    public const double MaxTemp = 100;
    public const double MinPercent = 0;
    public const double MaxPercent = 100;

    public List<CurvePoint> Points { get; set; } = new();

    public static FanCurve Balanced() => new()
    {
        Points = new List<CurvePoint>
        {
            new(30, 25), new(45, 35), new(60, 52), new(75, 76), new(90, 100)
        }
    };

    public static FanCurve Quiet() => new()
    {
        Points = new List<CurvePoint>
        {
            new(30, 20), new(45, 25), new(60, 35), new(75, 58), new(90, 90), new(100, 100)
        }
    };

    public static FanCurve Performance() => new()
    {
        Points = new List<CurvePoint>
        {
            new(30, 45), new(45, 60), new(60, 78), new(75, 95), new(90, 100)
        }
    };

    public static FanCurve PumpDefault() => new()
    {
        Points = new List<CurvePoint>
        {
            new(30, 60), new(50, 68), new(70, 85), new(85, 100)
        }
    };

    public double Evaluate(double temperatureC)
    {
        var pts = ValidatedPoints();
        if (pts.Count == 0) return 100; // Fail safe: no curve means full speed.
        if (temperatureC <= pts[0].TemperatureC) return Clamp(pts[0].Percent);
        if (temperatureC >= pts[^1].TemperatureC) return Clamp(pts[^1].Percent);

        for (int i = 0; i < pts.Count - 1; i++)
        {
            var a = pts[i];
            var b = pts[i + 1];
            if (temperatureC <= b.TemperatureC)
            {
                double span = b.TemperatureC - a.TemperatureC;
                if (span <= 0) return Clamp(b.Percent);
                double t = (temperatureC - a.TemperatureC) / span;
                return Clamp(a.Percent + (b.Percent - a.Percent) * t);
            }
        }
        return Clamp(pts[^1].Percent);
    }

    /// <summary>
    /// Moves a point while preserving strictly increasing temperature order.
    /// Returns the updated index (points may be re-sorted).
    /// </summary>
    public int MovePoint(int index, double temperatureC, double percent)
    {
        var pts = ValidatedPoints();
        if (index < 0 || index >= pts.Count) return index;

        double minT = index == 0 ? MinTemp : pts[index - 1].TemperatureC + 2;
        double maxT = index == pts.Count - 1 ? MaxTemp : pts[index + 1].TemperatureC - 2;
        double newT = Math.Clamp(temperatureC, minT, maxT);
        double newP = Math.Clamp(percent, MinPercent, MaxPercent);
        pts[index] = new CurvePoint(Math.Round(newT, 1), Math.Round(newP, 1));
        Points = pts;
        return index;
    }

    public FanCurve Clone() => new()
    {
        Points = ValidatedPoints().Select(p => new CurvePoint(p.TemperatureC, p.Percent)).ToList()
    };

    private List<CurvePoint> ValidatedPoints()
    {
        if (Points is null || Points.Count == 0)
            return new List<CurvePoint> { new(MinTemp, 25), new(MaxTemp, 100) };

        return Points
            .OrderBy(p => p.TemperatureC)
            .Select(p => new CurvePoint(
                Math.Clamp(p.TemperatureC, MinTemp, MaxTemp),
                Clamp(p.Percent)))
            .ToList();
    }

    private static double Clamp(double percent) => Math.Clamp(percent, MinPercent, MaxPercent);
}
