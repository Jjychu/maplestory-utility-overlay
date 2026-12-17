namespace MapleOverlay.Core.Detection;

/// <summary>One rectangle of a <see cref="ReadLayout"/>: where it is in the client area and where it sits in the packed image.</summary>
/// <param name="Source">The rectangle in client-area pixels.</param>
/// <param name="AtlasY">The row of the packed image its first row goes to (it starts at column 0).</param>
public readonly record struct ReadSlice(ClientRect Source, int AtlasY);

/// <summary>The rectangles stacked one under the other into one image, so one copy and one wait read them all.</summary>
public sealed record ReadLayout(int Width, int Height, IReadOnlyList<ReadSlice> Slices);

/// <summary>
/// Works out which parts of the game's client area capture has to read back. The detectors read only small areas
/// (the buff bar, the quickslot cells), while a whole frame at 1440p is about 15 MB every frame.
/// </summary>
public static class ReadRegions
{
    /// <summary>Pixels added around every rectangle, on top of the room a detector asks for itself.</summary>
    public const int DefaultMargin = 2;

    /// <summary>Over this share of the client area, reading the whole frame is as good, and simpler.</summary>
    public const double MaxShare = 0.5;

    /// <summary>
    /// What to read for the given detectors' rectangles: null for the whole frame (a detector that reads anywhere,
    /// or the rectangles come to over <see cref="MaxShare"/> of it), else the rectangles grown by
    /// <paramref name="margin"/>, clamped to the client area and merged where they overlap or touch. Same input,
    /// same output order (top to bottom, then left to right).
    /// </summary>
    /// <param name="perDetector">One entry per active detector: its rectangles, or null for "anywhere".</param>
    public static IReadOnlyList<ClientRect>? Union(
        IEnumerable<IReadOnlyList<ClientRect>?> perDetector, int clientWidth, int clientHeight, int margin = DefaultMargin)
    {
        ArgumentNullException.ThrowIfNull(perDetector);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(clientWidth);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(clientHeight);
        ArgumentOutOfRangeException.ThrowIfNegative(margin);

        var rects = new List<ClientRect>();
        foreach (var list in perDetector)
        {
            if (list is null)
            {
                return null;
            }
            foreach (var rect in list)
            {
                var grown = Clamp(new ClientRect(rect.X - margin, rect.Y - margin, rect.Width + 2 * margin, rect.Height + 2 * margin), clientWidth, clientHeight);
                if (!grown.IsEmpty)
                {
                    rects.Add(grown);
                }
            }
        }

        var merged = Merge(rects);
        long area = 0;
        foreach (var rect in merged)
        {
            area += (long)rect.Width * rect.Height;
        }
        return area > MaxShare * clientWidth * clientHeight ? null : merged;
    }

    /// <summary>Stacks the rectangles one under the other (each at column 0), in the order given.</summary>
    public static ReadLayout Pack(IReadOnlyList<ClientRect> rects)
    {
        ArgumentNullException.ThrowIfNull(rects);
        var slices = new List<ReadSlice>(rects.Count);
        var width = 0;
        var y = 0;
        foreach (var rect in rects)
        {
            slices.Add(new ReadSlice(rect, y));
            width = Math.Max(width, rect.Width);
            y += rect.Height;
        }
        return new ReadLayout(width, y, slices);
    }

    /// <summary>True if <paramref name="inner"/> lies completely inside one of <paramref name="regions"/>.</summary>
    public static bool Covers(IReadOnlyList<ClientRect> regions, ClientRect inner)
    {
        ArgumentNullException.ThrowIfNull(regions);
        foreach (var region in regions)
        {
            if (inner.X >= region.X && inner.Y >= region.Y && inner.Right <= region.Right && inner.Bottom <= region.Bottom)
            {
                return true;
            }
        }
        return false;
    }

    private static ClientRect Clamp(ClientRect rect, int width, int height)
    {
        var left = Math.Max(0, rect.X);
        var top = Math.Max(0, rect.Y);
        var right = Math.Min(width, rect.Right);
        var bottom = Math.Min(height, rect.Bottom);
        return right <= left || bottom <= top ? default : new ClientRect(left, top, right - left, bottom - top);
    }

    // Overlapping or touching rectangles become their bounding box, until none do.
    private static List<ClientRect> Merge(List<ClientRect> rects)
    {
        var merged = true;
        while (merged)
        {
            merged = false;
            for (var i = 0; i < rects.Count && !merged; i++)
            {
                for (var j = i + 1; j < rects.Count; j++)
                {
                    if (!Touches(rects[i], rects[j]))
                    {
                        continue;
                    }
                    var a = rects[i];
                    var b = rects[j];
                    var left = Math.Min(a.X, b.X);
                    var top = Math.Min(a.Y, b.Y);
                    rects[i] = new ClientRect(left, top, Math.Max(a.Right, b.Right) - left, Math.Max(a.Bottom, b.Bottom) - top);
                    rects.RemoveAt(j);
                    merged = true;
                    break;
                }
            }
        }
        rects.Sort(static (a, b) => a.Y != b.Y ? a.Y.CompareTo(b.Y) : a.X.CompareTo(b.X));
        return rects;
    }

    private static bool Touches(ClientRect a, ClientRect b) =>
        a.X <= b.Right && b.X <= a.Right && a.Y <= b.Bottom && b.Y <= a.Bottom;
}
