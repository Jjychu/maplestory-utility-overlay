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

/// <summary>Where the pictures of the skill uses go, so that none covers another.</summary>
internal static class MarkerStack
{
    /// <summary>
    /// The first picture at a place sits on the line; one that would cover it goes above, touching it, and so on up. Where
    /// the top edge is reached, they go below the line instead. Sizes are in pixels, with y growing downwards.
    /// </summary>
    /// <param name="marks">Where each use is on the line, in the order of time.</param>
    /// <returns>The middle of each picture's height, in the same order.</returns>
    public static double[] Place(IReadOnlyList<(double X, double Y)> marks, double size, double top, double bottom)
    {
        var placed = new double[marks.Count];
        var highest = top + (size / 2);
        var lowest = Math.Max(highest, bottom - (size / 2));
        for (var i = 0; i < marks.Count; i++)
        {
            var x = marks[i].X;
            var start = Math.Clamp(marks[i].Y, highest, lowest);
            // Marks come in order of time, so the near ones are the last placed.
            var near = new List<(double Y, double Room)>();
            for (var j = i - 1; j >= 0 && x - marks[j].X < size; j--)
            {
                var dx = x - marks[j].X;
                near.Add((placed[j], Math.Sqrt((size * size) - (dx * dx))));
            }
            bool Free(double y) => near.TrueForAll(n => Math.Abs(n.Y - y) >= n.Room - 0.01);
            var up = near.Select(n => n.Y - n.Room).Where(y => y <= start && y >= highest);
            var down = near.Select(n => n.Y + n.Room).Where(y => y >= start && y <= lowest);
            placed[i] = Free(start) ? start : up.OrderDescending().Concat(down.Order()).Where(Free).Append(start).First();
        }
        return placed;
    }
}
