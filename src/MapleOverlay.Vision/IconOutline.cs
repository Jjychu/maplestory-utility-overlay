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
    /// <remarks>
    /// Gives exactly what <see cref="IsAt"/> at every position would, but from running sums along rows and columns,
    /// so each position costs a few lookups instead of reading its whole frame. A dark or black area passes the
    /// first test almost everywhere, and reading every frame there took up to 70 ms over a 1440p buff bar.
    /// </remarks>
    /// <summary>
    /// Four running-sum tables as big as the area (about 3 MB for a whole 1440p buff bar). A caller that counts again and
    /// again keeps one of these so they aren't allocated, and collected from the large object heap, on every count.
    /// </summary>
    internal sealed class Scratch
    {
        public int[] RowGrey = [];
        public int[] RowDark = [];
        public int[] ColumnGrey = [];
        public int[] ColumnDark = [];

        public void Fit(int width, int height)
        {
            Grow(ref RowGrey, height * (width + 1));
            Grow(ref RowDark, height * (width + 1));
            Grow(ref ColumnGrey, (height + 1) * width);
            Grow(ref ColumnDark, (height + 1) * width);
        }

        private static void Grow(ref int[] array, int length)
        {
            if (array.Length < length)
            {
                array = new int[length];
            }
        }
    }

    public static int Count(ReadOnlySpan<byte> bgra, int stride, int left, int top, int width, int height, int size, Scratch? scratch = null)
    {
        var found = new List<(int X, int Y)>();
        if (width < size || height < size)
        {
            return 0;
        }
        var apart = size * 4 / 5;
        var corner = Math.Max(2, size / 8);
        var inset = size > 40 ? 2 : 1;
        var far = size - 1;
        var span = size - 2 * corner; // samples per edge
        var count = 4 * span;

        // Running sums of grey and of dark pixels along each row (the first x pixels of row y at [y, x]) and each
        // column (the first y pixels of column x at [y, x]), both stored row by row.
        // A reused table holds the last count's sums: every cell is written below except the first of each row and the
        // first row of each column, which are the zeros the sums start from.
        scratch ??= new Scratch();
        scratch.Fit(width, height);
        var rowGrey = scratch.RowGrey;
        var rowDark = scratch.RowDark;
        var columnGrey = scratch.ColumnGrey;
        var columnDark = scratch.ColumnDark;
        Array.Clear(columnGrey, 0, width);
        Array.Clear(columnDark, 0, width);
        for (var y = 0; y < height; y++)
        {
            var source = bgra.Slice((top + y) * stride + left * 4, width * 4);
            var r = y * (width + 1);
            var c = y * width;
            rowGrey[r] = 0;
            rowDark[r] = 0;
            for (var x = 0; x < width; x++)
            {
                var grey = (source[x * 4] * 114 + source[x * 4 + 1] * 587 + source[x * 4 + 2] * 299) / 1000;
                var dark = grey < DarkLevel ? 1 : 0;
                rowGrey[r + x + 1] = rowGrey[r + x] + grey;
                rowDark[r + x + 1] = rowDark[r + x] + dark;
                columnGrey[c + width + x] = columnGrey[c + x] + grey;
                columnDark[c + width + x] = columnDark[c + x] + dark;
            }
        }
        var rowStride = width + 1;
        int Row(int[] sums, int y, int x) => sums[y * rowStride + x + span] - sums[y * rowStride + x];
        int Column(int[] sums, int x, int y) => sums[(y + span) * width + x] - sums[y * width + x];

        for (var y = 0; y <= height - size; y++)
        {
            for (var x = 0; x <= width - size; x++)
            {
                // Cheap rejection first: the middle of the top edge has to be black.
                if (Grey(bgra, stride, left + x + size / 2, top + y) >= DarkLevel || Overlaps(found, left + x, top + y, apart))
                {
                    continue;
                }
                long outline = Row(rowGrey, y, x + corner) + Row(rowGrey, y + far, x + corner)
                    + Column(columnGrey, x, y + corner) + Column(columnGrey, x + far, y + corner);
                var dark = Row(rowDark, y, x + corner) + Row(rowDark, y + far, x + corner)
                    + Column(columnDark, x, y + corner) + Column(columnDark, x + far, y + corner);
                long border = Row(rowGrey, y + inset, x + corner) + Row(rowGrey, y + far - inset, x + corner)
                    + Column(columnGrey, x + inset, y + corner) + Column(columnGrey, x + far - inset, y + corner);
                if (count > 0 && dark >= count * DarkShare && border - outline >= (long)Contrast * count)
                {
                    found.Add((left + x, top + y));
                }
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
