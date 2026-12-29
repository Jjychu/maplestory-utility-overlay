namespace MapleOverlay.Features.DamageGraph.Graph;

/// <summary>Round numbers for a scale.</summary>
internal static class Scale
{
    /// <summary>The smallest round step that divides <paramref name="max"/> into at most <paramref name="steps"/> parts.</summary>
    public static double Step(double max, int steps)
    {
        if (!(max > 0) || steps < 1)
        {
            return 1;
        }
        var raw = max / steps;
        var power = Math.Pow(10, Math.Floor(Math.Log10(raw)));
        foreach (var factor in new[] { 1, 2, 2.5, 5 })
        {
            if (raw <= factor * power * 1.000001)
            {
                return factor * power;
            }
        }
        return 10 * power;
    }

    /// <summary>The top of a scale that has room above <paramref name="peak"/> and ends on a round number.</summary>
    public static double Top(double peak, int steps, double room = 1.15)
    {
        var step = Step(peak * room, steps);
        return Math.Max(step, Math.Ceiling(peak * room / step) * step);
    }
}
