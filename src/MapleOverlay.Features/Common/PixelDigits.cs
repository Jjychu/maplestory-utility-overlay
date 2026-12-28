namespace MapleOverlay.Features.Common;

/// <summary>A tiny bitmap: <see cref="Cells"/> holds 0 (empty), 1 (outline) or 2 (fill), row by row.</summary>
public sealed record PixelImage(int Width, int Height, byte[] Cells)
{
    public byte this[int x, int y] => Cells[y * Width + x];

    /// <summary>The bounds of the non-empty cells (fill or outline), or null for an empty image. Right and Bottom are exclusive.</summary>
    public (int Left, int Top, int Right, int Bottom)? InkBounds()
    {
        int left = Width, top = Height, right = -1, bottom = -1;
        for (var y = 0; y < Height; y++)
        {
            for (var x = 0; x < Width; x++)
            {
                if (Cells[y * Width + x] != 0)
                {
                    left = Math.Min(left, x);
                    right = Math.Max(right, x);
                    top = Math.Min(top, y);
                    bottom = Math.Max(bottom, y);
                }
            }
        }
        return right < 0 ? null : (left, top, right + 1, bottom + 1);
    }

    /// <summary>The image cut to its ink (outline included), so that centering the image centers the visible digits; unchanged when already tight or empty.</summary>
    public PixelImage CropToInk()
    {
        if (InkBounds() is not { } b || (b.Left == 0 && b.Top == 0 && b.Right == Width && b.Bottom == Height))
        {
            return this;
        }
        int w = b.Right - b.Left, h = b.Bottom - b.Top;
        var cells = new byte[w * h];
        for (var y = 0; y < h; y++)
        {
            Array.Copy(Cells, (b.Top + y) * Width + b.Left, cells, y * w, w);
        }
        return new PixelImage(w, h, cells);
    }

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

/// <summary>
/// A built-in 5x7 bitmap font for 0-9 (the blocky glyphs of the first pixel look) with a golden fill and a 1-pixel
/// dark outline, drawn a little smoother: the glyphs are rendered on a <see cref="Supersample"/>x grid. Diagonal steps
/// are smoothed with the Scale2x rule (a pixel's corner is cut where two neighbouring edges meet at a diagonal), and
/// the outline (1.5 glyph pixels thick) is a rounded dilation of the result, so steps are half as coarse as the 5x7 grid but edges stay crisp.
/// The widget scales the image with mild linear smoothing.
/// </summary>
public static class PixelDigits
{
    /// <summary>
    /// The on-screen size of a digit image for a given icon size: whole units, about <paramref name="percent"/>% of the
    /// icon height, never smaller than the glyph grid (the bitmap is supersampled). The width and height are nudged by at
    /// most one unit so that the space left on each side of the icon is a whole number (even difference), which puts the
    /// ink exactly in the icon's middle instead of half a unit off.
    /// </summary>
    public static (double Width, double Height) DisplaySize(
        double imageWidth, double imageHeight, double iconHeight, int percent, double? iconWidth = null)
    {
        var scale = Math.Max(1, percent / 100.0 * iconHeight / imageHeight);
        var width = Math.Round(imageWidth * scale);
        var height = Math.Round(imageHeight * scale);
        return (MatchParity(width, iconWidth ?? iconHeight), MatchParity(height, iconHeight));
    }

    private static double MatchParity(double size, double iconSize)
    {
        var diff = Math.Round(iconSize) - size;
        return Math.Abs(diff % 2) > 0.5 ? size + 1 : size;
    }

    public const int GlyphWidth = 5;
    public const int GlyphHeight = 7;
    public const int Spacing = 1;
    public const int Outline = 1;

    /// <summary>Thickness of the dark outline in image pixels (1.5 glyph pixels at 2x supersampling).</summary>
    public const int OutlineReach = 3;

    /// <summary>Resolution multiplier of the rendered image relative to the glyph grid (the outline is this many image pixels thick).</summary>
    public const int Supersample = 2;

    /// <summary>Horizontal squeeze applied when the digit image is drawn (the game's digits are narrower than the 5x7 grid's proportions).</summary>
    public const double WidthScale = 0.85;

    /// <summary>Bright yellow fill (#FFE23A).</summary>
    public const uint FillColor = 0xFFFFE23A;

    /// <summary>Dark outline.</summary>
    public const uint OutlineColor = 0xFF1A1208;

    private static readonly string[][] Glyphs =
    [
        ["01110", "10001", "10001", "10001", "10001", "10001", "01110"],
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

    /// <summary>Width, in glyph-grid units, of <paramref name="digitCount"/> digits including the outline.</summary>
    public static int WidthFor(int digitCount) =>
        digitCount <= 0 ? 0 : digitCount * GlyphWidth + (digitCount - 1) * Spacing + 2 * Outline;

    /// <summary>Height in glyph-grid units including the outline.</summary>
    public static int Height => GlyphHeight + 2 * Outline;

    /// <summary>Renders the digits of <paramref name="text"/> (other characters are ignored) at <see cref="Supersample"/>x the glyph grid; width 0 when there are none.</summary>
    public static PixelImage Render(string? text)
    {
        var digits = (text ?? string.Empty).Where(c => c is >= '0' and <= '9').Select(c => c - '0').ToArray();
        if (digits.Length == 0)
        {
            return new PixelImage(0, Height * Supersample, []);
        }
        int gw = WidthFor(digits.Length), gh = Height;
        var grid = new bool[gw * gh];
        for (var n = 0; n < digits.Length; n++)
        {
            var ox = Outline + n * (GlyphWidth + Spacing);
            for (var y = 0; y < GlyphHeight; y++)
            {
                for (var x = 0; x < GlyphWidth; x++)
                {
                    if (Glyphs[digits[n]][y][x] == '1')
                    {
                        grid[(Outline + y) * gw + ox + x] = true;
                    }
                }
            }
        }

        var scaled = Scale2x(grid, gw, gh);
        // Outline: every pixel within a disc of OutlineReach image pixels of the fill (rounded corners). The canvas gets
        // a margin so a reach larger than the glyph grid's own outline margin isn't cut off (the image is cropped to its ink below).
        var reach = OutlineReach;
        var pad = Math.Max(0, reach - Outline * Supersample);
        int sw = gw * 2, w = sw + 2 * pad, h = gh * 2 + 2 * pad;
        var fill = new bool[w * h];
        for (var y = 0; y < gh * 2; y++)
        {
            Array.Copy(scaled, y * sw, fill, (y + pad) * w + pad, sw);
        }
        var cells = new byte[w * h];
        for (var y = 0; y < h; y++)
        {
            for (var x = 0; x < w; x++)
            {
                if (fill[y * w + x])
                {
                    cells[y * w + x] = 2;
                    continue;
                }
                if (NearFill(fill, w, h, x, y, reach))
                {
                    cells[y * w + x] = 1;
                }
            }
        }
        return new PixelImage(w, h, cells).CropToInk();
    }

    private static bool NearFill(bool[] fill, int w, int h, int x, int y, int reach)
    {
        for (var dy = -reach; dy <= reach; dy++)
        {
            for (var dx = -reach; dx <= reach; dx++)
            {
                if (dx * dx + dy * dy > reach * reach + 1)
                {
                    continue; // rounds the corners of the outline
                }
                int nx = x + dx, ny = y + dy;
                if (nx >= 0 && ny >= 0 && nx < w && ny < h && fill[ny * w + nx])
                {
                    return true;
                }
            }
        }
        return false;
    }

    /// <summary>Scale2x (EPX): doubles the grid, cutting a pixel's corner where the two neighbours on that corner agree and differ from the other two, which smooths diagonal steps.</summary>
    private static bool[] Scale2x(bool[] src, int w, int h)
    {
        bool At(int x, int y) => x >= 0 && y >= 0 && x < w && y < h && src[y * w + x];
        var dst = new bool[w * 2 * h * 2];
        for (var y = 0; y < h; y++)
        {
            for (var x = 0; x < w; x++)
            {
                bool p = At(x, y), a = At(x, y - 1), b = At(x + 1, y), c = At(x - 1, y), d = At(x, y + 1);
                var p1 = c == a && c != d && a != b ? a : p;
                var p2 = a == b && a != c && b != d ? b : p;
                var p3 = d == c && d != b && c != a ? c : p;
                var p4 = b == d && b != a && d != c ? d : p;
                int i = (y * 2) * (w * 2) + x * 2;
                dst[i] = p1;
                dst[i + 1] = p2;
                dst[i + w * 2] = p3;
                dst[i + w * 2 + 1] = p4;
            }
        }
        return dst;
    }
}
