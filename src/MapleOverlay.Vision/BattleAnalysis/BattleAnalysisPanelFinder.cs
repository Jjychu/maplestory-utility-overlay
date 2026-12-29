using MapleOverlay.Core.Detection;

namespace MapleOverlay.Vision.BattleAnalysis;

/// <summary>The top left frame pixel of the T in the panel's "Total Damage" label.</summary>
internal readonly record struct PanelOrigin(int X, int Y);

/// <summary>
/// Finds the Battle Analysis panel, which the player can put anywhere, by its white "Total Damage" label. The search looks
/// for the T's stem first, in one pixel of each block that could hold part of it, so most of the frame is never read.
/// </summary>
internal static class BattleAnalysisPanelFinder
{
    /// <summary>
    /// The part of the label compared pixel by pixel, from the T's top left: '#' is always white, '.' never, '?' varies
    /// with what is behind it.
    /// </summary>
    internal static readonly string[] Label =
    [
        "#####.......#.........#.....###..",
        "..#.........#.........#.....#...#",
        "..#...?##..?##?.###...#.....#...#",
        "..#..#...#..#......#..#.....#....",
        "..#..#...#..#....###..#.....#....",
        "..#..#...#..#...#..#..#.....#....",
        "..#..#...#..?...#..#..#.....#...#",
        "..#..#...#..?...#..#..#.....#...#",
        "..#...?##....##.?#.#..#.....###..",
    ];

    /// <summary>The label's l has one more white pixel above the T's top row.</summary>
    internal const int TallColumn = 22;

    /// <summary>
    /// The rest of the label, from column <see cref="Label"/>'s end on: only its opaque white pixels, the same in every
    /// test image where the number leaves them free. '.' says nothing here.
    /// </summary>
    internal static readonly string[] LabelRest =
    [
        "",
        "",
        "...###...#.#..#....###....#......#",
        "#.....#..#..#.........#..#..#",
        "#...###..#..#.......###........#",
        "#.....#..#..#...#.....#..#.....#####",
        "..#...#..#..#...#.#...#..#..#..#",
        "......#..#..#...#.....#...#",
        "...##.#..#..#...#..##.#.....#....##",
        ".........................###",
    ];

    // The T and the o are compared on every panel. The number reaches over the rest from the right as it grows.
    internal const int AlwaysFree = 10;

    /// <summary>Left of the number by this much its outline ends (it is 1 pixel wide in the test images), so the label shows.</summary>
    internal const int OutlineReach = 3;

    internal const int StemColumn = 2;
    internal const int StemRows = 9;
    private const int NumberTop = BattleAnalysisTextReader.TotalTop;

    // By column: which rows (bit 0 is the one above the T) must be white, and which are compared.
    internal static readonly ushort[] White = new ushort[Label[0].Length];
    internal static readonly ushort[] Compared = new ushort[Label[0].Length];

    static BattleAnalysisPanelFinder()
    {
        for (var x = 0; x < White.Length; x++)
        {
            for (var y = 0; y < Label.Length; y++)
            {
                var bit = (ushort)(1 << (y + 1));
                White[x] |= Label[y][x] == '#' ? bit : (ushort)0;
                Compared[x] |= Label[y][x] != '?' ? bit : (ushort)0;
            }
        }
        White[TallColumn] |= 1;
        Compared[TallColumn] |= 1;
    }

    /// <summary>
    /// The panel if it is on this frame (which must have been read whole). A label whose numbers can be read is preferred,
    /// in case the same words are elsewhere on screen.
    /// </summary>
    public static PanelOrigin? Find(CapturedFrame frame, int scale)
    {
        PanelOrigin? unread = null;
        var pixels = frame.Pixels.Span;
        for (var y = scale / 2; y < frame.Height; y += StemRows * scale)
        {
            var row = pixels.Slice(y * frame.Stride, frame.Width * CapturedFrame.BytesPerPixel);
            for (var x = scale / 2; x < frame.Width; x += scale)
            {
                if (!PanelPixels.IsWhite(row.Slice(x * CapturedFrame.BytesPerPixel, 3)) || LabelAt(frame, x, y, scale) is not { } found)
                {
                    continue;
                }
                if (BattleAnalysisTextReader.TryRead(frame, found, scale, out _))
                {
                    return found;
                }
                unread ??= found;
            }
        }
        return unread;
    }

    /// <summary>True if the label is at <paramref name="origin"/>, as far as the number leaves it free.</summary>
    public static bool IsLabelAt(CapturedFrame frame, PanelOrigin origin, int scale) =>
        IsLabel(BattleAnalysisTextReader.Pixels(frame, origin, scale));

    /// <summary>
    /// False if a white pixel of the label is missing left of a number that starts at <paramref name="numberLeft"/>: then
    /// something lies over it, and may hide the number's first digits too.
    /// </summary>
    public static bool IsFreeUpTo(PanelPixels pixels, int numberLeft)
    {
        for (var y = 0; y < LabelRest.Length; y++)
        {
            var row = LabelRest[y];
            for (var i = 0; i < row.Length && White.Length + i < numberLeft - OutlineReach; i++)
            {
                if (row[i] == '#' && !pixels.IsWhite(White.Length + i, y))
                {
                    return false;
                }
            }
        }
        return true;
    }

    // The label if the white pixel at (x, y) is in its T's stem, at any height of it.
    private static PanelOrigin? LabelAt(CapturedFrame frame, int x, int y, int scale)
    {
        for (var up = 0; up < StemRows; up++)
        {
            var pixels = new PanelPixels(frame, x - StemColumn * scale, y - up * scale, scale);
            if (!pixels.IsWhite(StemColumn, 0))
            {
                return null; // above the stem, so any higher start is too
            }
            if (!IsLabel(pixels))
            {
                continue;
            }
            // Which pixel of a block was hit isn't known yet. Two edges of the T tell: left of the stem and under the bar
            // it is never white.
            var frameOne = new PanelPixels(frame, x, y - up * scale, 1);
            var left = 0;
            while (left < scale - 1 && frameOne.IsWhite(left - 1, scale))
            {
                left--;
            }
            var bar = new PanelPixels(frame, x - StemColumn * scale, y - up * scale, 1);
            var down = 0;
            while (down < scale - 1 && bar.IsWhite(0, down + 1))
            {
                down++;
            }
            return new PanelOrigin(x + left - StemColumn * scale, y - up * scale + down + 1 - scale);
        }
        return null;
    }

    private static bool IsLabel(PanelPixels pixels)
    {
        for (var x = 0; x < AlwaysFree; x++)
        {
            if (!ColumnMatches(pixels, x))
            {
                return false;
            }
        }
        for (var x = AlwaysFree; x < White.Length && !NumberStartsBy(pixels, x + OutlineReach); x++)
        {
            if (!ColumnMatches(pixels, x))
            {
                return false;
            }
        }
        return true;
    }

    private static bool ColumnMatches(PanelPixels pixels, int x)
    {
        for (var bit = 0; bit <= Label.Length; bit++)
        {
            if ((Compared[x] >> bit & 1) != 0 && pixels.IsWhite(x, bit - 1) != ((White[x] >> bit & 1) != 0))
            {
                return false;
            }
        }
        return true;
    }

    private static bool NumberStartsBy(PanelPixels pixels, int last)
    {
        for (var x = AlwaysFree; x <= last; x++)
        {
            for (var y = 0; y < BattleAnalysisGlyphs.Height; y++)
            {
                if (pixels.IsSolid(x, NumberTop + y))
                {
                    return true;
                }
            }
        }
        return false;
    }
}
