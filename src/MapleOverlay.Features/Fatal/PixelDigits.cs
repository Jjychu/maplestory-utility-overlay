namespace MapleOverlay.Features.Fatal;

/// <summary>A tiny bitmap: <see cref="Cells"/> holds 0 (empty), 1 (outline) or 2 (fill), row by row.</summary>
public sealed record PixelImage(int Width, int Height, byte[] Cells)
{
    public byte this[int x, int y] => Cells[y * Width + x];

    /// <summary>32-bit BGRA pixels for the given colors (0xAARRGGBB); empty cells are transparent.</summary>
    public byte[] ToBgra(uint fill, uint outline)
    {
        var bgra = new byte[Width * Height * 4];
        for (var i = 0; i < Cells.Length; i++)
        {
            var c = Cells[i] == 2 ? fill : Cells[i] == 1 ? outline : 0u;
            bgra[i * 4] = (byte)c;
            bgra[i * 4 + 1] = (byte)(c >> 8);
            bgra[i * 4 + 2] = (byte)(c >> 16);
            bgra[i * 4 + 3] = (byte)(c >> 24);
        }
        return bgra;
    }
}

/// <summary>A built-in 5x7 bitmap font for 0-9 with a 1-pixel outline, like the blocky digits of the game's buff timers.</summary>
public static class PixelDigits
{
    public const int GlyphWidth = 5;
    public const int GlyphHeight = 7;
    public const int Spacing = 1;
    public const int Outline = 1;

    /// <summary>Golden yellow fill.</summary>
    public const uint FillColor = 0xFFFFD01E;

    /// <summary>Dark outline.</summary>
    public const uint OutlineColor = 0xFF1A1208;

    private static readonly string[][] Glyphs =
    [
        ["01110", "10001", "10011", "10101", "11001", "10001", "01110"],
        ["00100", "01100", "00100", "00100", "00100", "00100", "01110"],
        ["01110", "10001", "00001", "00010", "00100", "01000", "11111"],
        ["11110", "00001", "00001", "01110", "00001", "00001", "11110"],
        ["00010", "00110", "01010", "10010", "11111", "00010", "00010"],
        ["11111", "10000", "11110", "00001", "00001", "10001", "01110"],
        ["00110", "01000", "10000", "11110", "10001", "10001", "01110"],
        ["11111", "00001", "00010", "00100", "01000", "01000", "01000"],
        ["01110", "10001", "10001", "01110", "10001", "10001", "01110"],
        ["01110", "10001", "10001", "01111", "00001", "00010", "01100"],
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
                        cells[(Outline + y) * width + ox + x] = 2;
                    }
                }
            }
        }
        return new PixelImage(width, height, cells);
    }
}
