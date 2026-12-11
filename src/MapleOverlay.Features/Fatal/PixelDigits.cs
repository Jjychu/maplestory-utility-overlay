namespace MapleOverlay.Features.Fatal;

/// <summary>A tiny bitmap: <see cref="Cells"/> holds 0 (empty), 1 (outline), 2 (fill) or 3 (lighter highlight on the fill's top rows), row by row.</summary>
public sealed record PixelImage(int Width, int Height, byte[] Cells)
{
    public byte this[int x, int y] => Cells[y * Width + x];

    /// <summary>32-bit BGRA pixels for the given colors (0xAARRGGBB); empty cells are transparent.</summary>
    public byte[] ToBgra(uint fill, uint outline, uint? highlight = null)
    {
        var light = highlight ?? fill;
        var bgra = new byte[Width * Height * 4];
        for (var i = 0; i < Cells.Length; i++)
        {
            var c = Cells[i] switch { 2 => fill, 3 => light, 1 => outline, _ => 0u };
            bgra[i * 4] = (byte)c;
            bgra[i * 4 + 1] = (byte)(c >> 8);
            bgra[i * 4 + 2] = (byte)(c >> 16);
            bgra[i * 4 + 3] = (byte)(c >> 24);
        }
        return bgra;
    }
}

/// <summary>
/// A built-in 6x8 bitmap font for 0-9 in the style of the game's buff-timer numbers: chunky bold strokes (2 cells
/// thick), a golden fill with a lighter highlight on its top rows, and a dark outline. The digits sit tight
/// together (one shared outline cell between them).
/// </summary>
public static class PixelDigits
{
    public const int GlyphWidth = 6;
    public const int GlyphHeight = 8;
    public const int Spacing = 1;
    public const int Outline = 1;

    /// <summary>Number of top fill rows drawn in the lighter highlight colour.</summary>
    public const int HighlightRows = 2;

    /// <summary>Golden yellow fill.</summary>
    public const uint FillColor = 0xFFFFC81E;

    /// <summary>Lighter yellow on the top rows of each glyph.</summary>
    public const uint HighlightColor = 0xFFFFE87A;

    /// <summary>Dark brown outline.</summary>
    public const uint OutlineColor = 0xFF2A1408;

    private static readonly string[][] Glyphs =
    [
        ["011110", "111111", "110011", "110011", "110011", "110011", "111111", "011110"],
        ["001100", "011100", "111100", "001100", "001100", "001100", "001100", "111111"],
        ["011110", "111111", "110011", "000111", "001110", "011100", "111111", "111111"],
        ["111110", "111111", "000011", "011110", "011110", "000011", "111111", "111110"],
        ["000110", "001110", "011110", "110110", "111111", "111111", "000110", "000110"],
        ["111111", "111111", "110000", "111110", "111111", "000011", "111111", "111110"],
        ["011110", "111111", "110000", "111110", "111111", "110011", "111111", "011110"],
        ["111111", "111111", "000011", "000110", "001100", "001100", "011000", "011000"],
        ["011110", "111111", "110011", "011110", "111111", "110011", "111111", "011110"],
        ["011110", "111111", "110011", "111111", "011111", "000011", "111111", "011110"],
    ];

    /// <summary>Width of <paramref name="digitCount"/> digits including the outline.</summary>
    public static int WidthFor(int digitCount) =>
        digitCount <= 0 ? 0 : digitCount * GlyphWidth + (digitCount - 1) * Spacing + 2 * Outline;

    public static int Height => GlyphHeight + 2 * Outline;

    /// <summary>Renders the digits of <paramref name="text"/> (other characters are ignored); width 0 when there are none.</summary>
    public static PixelImage Render(string? text)
    {
        var digits = (text ?? string.Empty).Where(c => c is >= '0' and <= '9').Select(c => c - '0').ToArray();
        var width = WidthFor(digits.Length);
        var height = Height;
        var cells = new byte[width * height];
        for (var n = 0; n < digits.Length; n++)
        {
            var ox = Outline + n * (GlyphWidth + Spacing);
            for (var y = 0; y < GlyphHeight; y++)
            {
                for (var x = 0; x < GlyphWidth; x++)
                {
                    if (Glyphs[digits[n]][y][x] != '1')
                    {
                        continue;
                    }
                    // Outline the 8 neighbours first; the fill is written over them below.
                    for (var dy = -1; dy <= 1; dy++)
                    {
                        for (var dx = -1; dx <= 1; dx++)
                        {
                            var idx = (Outline + y + dy) * width + ox + x + dx;
                            if (cells[idx] == 0) { cells[idx] = 1; }
                        }
                    }
                }
            }
            for (var y = 0; y < GlyphHeight; y++)
            {
                for (var x = 0; x < GlyphWidth; x++)
                {
                    if (Glyphs[digits[n]][y][x] == '1')
                    {
                        cells[(Outline + y) * width + ox + x] = (byte)(y < HighlightRows ? 3 : 2);
                    }
                }
            }
        }
        return new PixelImage(width, height, cells);
    }
}
