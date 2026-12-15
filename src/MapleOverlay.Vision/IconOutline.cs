namespace MapleOverlay.Vision;

/// <summary>
/// The frame the game draws round every quickslot and buff icon: a black outline with a lighter border inside it.
/// A window or screen effect over the HUD removes it, whatever the icon itself shows, so it tells a covered icon
/// from one that changed. Pixels are BGRA.
/// </summary>
internal static class IconOutline
{
    /// <summary>Outline pixels at or above this grey level aren't black.</summary>
    private const int DarkLevel = 60;

    /// <summary>Share of the outline that must be black.</summary>
    private const double DarkShare = 0.8;

    /// <summary>
    /// How much lighter the border must be than the outline, so a black screen isn't taken for icons. A relative
    /// level, because a cooldown or an expiring buff darkens the border.
    /// </summary>
    private const int Contrast = 25;

    /// <summary>True if the square at (x, y) shows an icon's frame. It must lie inside the picture.</summary>
    public static bool IsAt(ReadOnlySpan<byte> bgra, int stride, int x, int y, int size)
    {
        var corner = Math.Max(2, size / 8); // the corners are rounded
        var inset = size > 40 ? 2 : 1;
        var far = size - 1;
        int count = 0, dark = 0;
        long outline = 0, border = 0;
        for (var i = corner; i < size - corner; i++)
        {
            Sample(bgra, stride, x + i, y, ref count, ref dark, ref outline);
            Sample(bgra, stride, x + i, y + far, ref count, ref dark, ref outline);
            Sample(bgra, stride, x, y + i, ref count, ref dark, ref outline);
            Sample(bgra, stride, x + far, y + i, ref count, ref dark, ref outline);
            border += Grey(bgra, stride, x + i, y + inset) + Grey(bgra, stride, x + i, y + far - inset)
                + Grey(bgra, stride, x + inset, y + i) + Grey(bgra, stride, x + far - inset, y + i);
        }
        return count > 0 && dark >= count * DarkShare && border - outline >= (long)Contrast * count;
    }

    /// <summary>
    /// True if an icon's frame shows at (x, y) or one pixel from it. A computed or boxed cell can be a pixel off the
    /// game's own, and then one side of an exact check reads the scene beside the icon: black enough against a dark
    /// map, not against a bright effect. Positions that leave the picture are skipped.
    /// </summary>
    public static bool IsNear(ReadOnlySpan<byte> bgra, int stride, int width, int height, int x, int y, int size)
    {
        for (var step = 0; step < Nearby.Length; step++)
        {
            var (dx, dy) = Nearby[step];
            if (x + dx >= 0 && y + dy >= 0 && x + dx + size <= width && y + dy + size <= height
                && IsAt(bgra, stride, x + dx, y + dy, size))
            {
                return true;
            }
        }
        return false;
    }

    // The given position first: it is right far more often than not.
    private static readonly (int X, int Y)[] Nearby =
        [(0, 0), (1, 0), (-1, 0), (0, 1), (0, -1), (1, 1), (-1, -1), (1, -1), (-1, 1)];

    /// <summary>How many icon frames of this size show in the area. Frames that overlap count once.</summary>
    public static int Count(ReadOnlySpan<byte> bgra, int stride, int left, int top, int width, int height, int size)
    {
        var found = new List<(int X, int Y)>();
        var apart = size * 4 / 5;
        for (var y = top; y <= top + height - size; y++)
        {
            for (var x = left; x <= left + width - size; x++)
            {
                // Cheap rejection first: the middle of the top edge has to be black.
                if (Grey(bgra, stride, x + size / 2, y) >= DarkLevel || Overlaps(found, x, y, apart)
                    || !IsAt(bgra, stride, x, y, size))
                {
                    continue;
                }
                found.Add((x, y));
            }
        }
        return found.Count;
    }

    private static bool Overlaps(List<(int X, int Y)> found, int x, int y, int apart)
    {
        foreach (var (fx, fy) in found)
        {
            if (Math.Abs(fx - x) < apart && Math.Abs(fy - y) < apart)
            {
                return true;
            }
        }
        return false;
    }

    private static void Sample(ReadOnlySpan<byte> bgra, int stride, int x, int y, ref int count, ref int dark, ref long sum)
    {
        var grey = Grey(bgra, stride, x, y);
        count++;
        sum += grey;
        if (grey < DarkLevel)
        {
            dark++;
        }
    }

    private static int Grey(ReadOnlySpan<byte> bgra, int stride, int x, int y)
    {
        var i = y * stride + x * 4;
        return (bgra[i] * 114 + bgra[i + 1] * 587 + bgra[i + 2] * 299) / 1000;
    }
}
