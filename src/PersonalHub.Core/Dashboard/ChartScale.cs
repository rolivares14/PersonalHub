namespace PersonalHub.Core.Dashboard;

public static class ChartScale
{
    /// <summary>The smallest round number (1, 2, 4, 5, 6, 8 times a power of ten) at or above the value.</summary>
    public static double NiceCeiling(double value)
    {
        if (value <= 0) return 1;
        var power = Math.Pow(10, Math.Floor(Math.Log10(value)));
        foreach (var step in (double[])[1, 2, 4, 5, 6, 8])
        {
            if (value <= step * power) return step * power;
        }

        return 10 * power;
    }

    /// <summary>A two-step axis that starts near the lowest value, for lines whose changes would vanish from zero.</summary>
    public static (double Low, double High) NiceRange(double min, double max)
    {
        var step = NiceCeiling(Math.Max((max - min) / 2, Math.Abs(max) * 0.001));
        while (true)
        {
            var low = Math.Floor(min / step) * step;
            if (low + (2 * step) >= max) return (low, low + (2 * step));
            step = NiceCeiling(step * 1.01);
        }
    }
}
