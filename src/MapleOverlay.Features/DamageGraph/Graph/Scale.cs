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
        foreach (var factor in new[] { 1, 1.5, 2, 2.5, 3, 4, 5, 6, 8 })
        {
            if (raw <= factor * power * 1.000001)
            {
                return factor * power;
            }
        }
        return 10 * power;
    }
}
