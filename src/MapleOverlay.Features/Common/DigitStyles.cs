using MapleOverlay.Core.Alerts;

namespace MapleOverlay.Features.Common;

/// <summary>Rendered digits: 32-bit BGRA pixels at <see cref="PixelDigits.Supersample"/>x the glyph grid, transparent outside the ink.</summary>
public sealed record DigitImage(int Width, int Height, byte[] Bgra);

/// <summary>
/// A colour for the widgets' numbers, chosen apart from their <see cref="DigitStyle"/>: a fill (top to bottom; the same
/// value twice is flat) and an outline. It is saved as <see cref="Hex"/>, what the app's colour picker gives. The
/// <see cref="Presets"/> are drawn as designed; any other colour is flat with an outline made to stand out from it.
/// </summary>
public sealed record DigitColor(string Hex, uint FillTop, uint FillBottom, uint Outline)
{
    public static DigitColor Gold { get; } = new("#FFE23A", PixelDigits.FillColor, PixelDigits.FillColor, PixelDigits.OutlineColor);

    public static DigitColor White { get; } = new("#FFFFFF", 0xFFFFFFFF, 0xFFFFFFFF, 0xFF000000);

    /// <summary>A yellow-to-red fade, shown in the picker as orange.</summary>
    public static DigitColor Flame { get; } = new("#FF7A1F", 0xFFFFF07A, 0xFFFF3D1F, 0xFF2A0505);

    public static DigitColor Cyan { get; } = new("#6BF3FF", 0xFF6BF3FF, 0xFF6BF3FF, 0xFF04122E);

    public static DigitColor Mint { get; } = new("#4FE39A", 0xFFB8FFC9, 0xFF4FE39A, 0xFF0B3324);

    public static IReadOnlyList<DigitColor> Presets { get; } = [Gold, White, Flame, Cyan, Mint];

    /// <summary>The colour saved as <paramref name="hex"/> (<c>#RRGGBB</c>); <see cref="Gold"/> when it isn't one.</summary>
    public static DigitColor Find(string? hex)
    {
        if (!AlertColor.TryParse(hex, out var color))
        {
            return Gold;
        }
        var clean = color.ToHex();
        if (Presets.FirstOrDefault(p => p.Hex == clean) is { } preset)
        {
            return preset;
        }
        var fill = 0xFF000000 | (uint)(color.R << 16 | color.G << 8 | color.B);
        // A tenth as bright as the fill; white around a colour too dark for that to show.
        var dark = 0.299 * color.R + 0.587 * color.G + 0.114 * color.B < 64;
        var outline = dark ? 0xFFFFFFFF : 0xFF000000 | (uint)(color.R / 10 << 16 | color.G / 10 << 8 | color.B / 10);
        return new DigitColor(clean, fill, fill, outline);
    }
}

/// <summary>
/// A shape for the widgets' numbers: a 0-9 bitmap font and how it is drawn (smoothing, outline thickness, drop shadow,
/// squeeze). <see cref="Classic"/> is the default; in <see cref="DigitColor.Gold"/> it is exactly what
/// <see cref="PixelDigits"/> draws.
/// </summary>
public sealed class DigitStyle
{
    private const uint ShadowArgb = 0xB0000000;

    private readonly string[][]? _glyphs; // null: PixelDigits' own

    private DigitStyle(string id, string name, string[][]? glyphs)
    {
        Id = id;
        Name = name;
        _glyphs = glyphs;
    }

    /// <summary>Stable key to save in settings.</summary>
    public string Id { get; }

    public string Name { get; }

    /// <summary>Horizontal squeeze to apply when the image is drawn.</summary>
    public double WidthScale { get; private init; } = PixelDigits.WidthScale;

    /// <summary>Outline thickness in image pixels.</summary>
    private int OutlineReach { get; init; } = PixelDigits.OutlineReach;

    /// <summary>Whether diagonal steps are smoothed (Scale2x); off keeps square corners.</summary>
    private bool Smooth { get; init; } = true;

    private bool HasShadow { get; init; }

    public static DigitStyle Classic { get; } = new("classic", "Classic", null);

    /// <summary>Heavy square digits, two grid pixels per stroke.</summary>
    public static DigitStyle Block { get; } = new(
        "block", "Block",
        [
            ["011110", "110011", "110011", "110011", "110011", "110011", "011110"],
            ["001100", "011100", "001100", "001100", "001100", "001100", "111111"],
            ["011110", "110011", "000011", "000110", "001100", "011000", "111111"],
            ["111110", "000011", "000011", "011110", "000011", "000011", "111110"],
            ["000110", "001110", "011110", "110110", "111111", "000110", "000110"],
            ["111111", "110000", "111110", "000011", "000011", "110011", "011110"],
            ["011110", "110000", "110000", "111110", "110011", "110011", "011110"],
            ["111111", "000011", "000110", "001100", "011000", "011000", "011000"],
            ["011110", "110011", "110011", "011110", "110011", "110011", "011110"],
            ["011110", "110011", "110011", "011111", "000011", "000011", "011110"],
        ])
    { Smooth = false };

    /// <summary>Tall narrow digits.</summary>
    public static DigitStyle Tall { get; } = new(
        "tall", "Tall",
        [
            ["0110", "1001", "1001", "1001", "1001", "1001", "1001", "1001", "0110"],
            ["0010", "0110", "1010", "0010", "0010", "0010", "0010", "0010", "0111"],
            ["0110", "1001", "0001", "0001", "0010", "0100", "1000", "1000", "1111"],
            ["1110", "0001", "0001", "0001", "0110", "0001", "0001", "0001", "1110"],
            ["0001", "0011", "0101", "0101", "1001", "1111", "0001", "0001", "0001"],
            ["1111", "1000", "1000", "1110", "0001", "0001", "0001", "1001", "0110"],
            ["0011", "0100", "1000", "1110", "1001", "1001", "1001", "1001", "0110"],
            ["1111", "0001", "0001", "0010", "0010", "0100", "0100", "0100", "0100"],
            ["0110", "1001", "1001", "1001", "0110", "1001", "1001", "1001", "0110"],
            ["0110", "1001", "1001", "1001", "0111", "0001", "0001", "0010", "1100"],
        ])
    { WidthScale = 1.0 };

    /// <summary>Seven-segment timer digits.</summary>
    public static DigitStyle Digital { get; } = new(
        "digital", "Digital",
        SevenSegment(["abcdef", "bc", "abged", "abgcd", "fgbc", "afgcd", "afgedc", "abc", "abcdefg", "abcdfg"]))
    { Smooth = false };

    /// <summary>Soft rounded digits with a thinner outline and a drop shadow.</summary>
    public static DigitStyle Rounded { get; } = new(
        "rounded", "Rounded",
        [
            ["01110", "11011", "10001", "10001", "10001", "11011", "01110"],
            ["00100", "01100", "10100", "00100", "00100", "00100", "00100"],
            ["01110", "10001", "00001", "00110", "01000", "10000", "11111"],
            ["11111", "00010", "00100", "00110", "00001", "10001", "01110"],
            ["00010", "00110", "01010", "10010", "11111", "00010", "00010"],
            ["11111", "10000", "11110", "00001", "00001", "10001", "01110"],
            ["00010", "00100", "01000", "11110", "10001", "10001", "01110"],
            ["11111", "00001", "00010", "00100", "00100", "00100", "00100"],
            ["01110", "10001", "01010", "01110", "10001", "10001", "01110"],
            ["01110", "10001", "10001", "01111", "00010", "00100", "01000"],
        ])
    { HasShadow = true, OutlineReach = 2 };

    public static IReadOnlyList<DigitStyle> All { get; } = [Classic, Block, Tall, Digital, Rounded];

    /// <summary>The style saved as <paramref name="id"/>; <see cref="Classic"/> when unknown or missing.</summary>
    public static DigitStyle Find(string? id) => All.FirstOrDefault(s => s.Id == id) ?? Classic;

    /// <summary>Renders the digits of <paramref name="text"/> (other characters are ignored) in <paramref name="color"/>; width 0 when there are none.</summary>
    public DigitImage Render(string? text, DigitColor color)
    {
        ArgumentNullException.ThrowIfNull(color);
        var cells = _glyphs is null ? PixelDigits.Render(text) : Shape(_glyphs, text);
        if (cells.Width == 0)
        {
            return new DigitImage(0, cells.Height, []);
        }
        return Paint(cells, color);
    }

    /// <summary>The outlined digits of <paramref name="glyphs"/>, with room for the shadow.</summary>
    private PixelImage Shape(string[][] glyphs, string? text)
    {
        var digits = (text ?? string.Empty).Where(c => c is >= '0' and <= '9').Select(c => c - '0').ToArray();
        int glyphWidth = glyphs[0][0].Length, glyphHeight = glyphs[0].Length;
        const int S = PixelDigits.Supersample;
        if (digits.Length == 0)
        {
            return new PixelImage(0, (glyphHeight + 2 * PixelDigits.Outline) * S, []);
        }

        // One empty grid pixel around the digits, so smoothing sees every edge.
        int gw = digits.Length * glyphWidth + (digits.Length - 1) * PixelDigits.Spacing + 2;
        var gh = glyphHeight + 2;
        var grid = new bool[gw * gh];
        for (var n = 0; n < digits.Length; n++)
        {
            var ox = 1 + n * (glyphWidth + PixelDigits.Spacing);
            for (var y = 0; y < glyphHeight; y++)
            {
                for (var x = 0; x < glyphWidth; x++)
                {
                    grid[(1 + y) * gw + ox + x] = glyphs[digits[n]][y][x] == '1';
                }
            }
        }

        var scaled = Double(grid, gw, gh, Smooth);
        var pad = OutlineReach + (HasShadow ? S : 0);
        int sw = gw * S, sh = gh * S, w = sw + 2 * pad, h = sh + 2 * pad;
        var cells = new byte[w * h];
        for (var y = 0; y < sh; y++)
        {
            for (var x = 0; x < sw; x++)
            {
                if (!scaled[y * sw + x])
                {
                    continue;
                }
                for (var dy = -OutlineReach; dy <= OutlineReach; dy++)
                {
                    for (var dx = -OutlineReach; dx <= OutlineReach; dx++)
                    {
                        if (dx * dx + dy * dy <= OutlineReach * OutlineReach + 1)
                        {
                            var i = (y + pad + dy) * w + x + pad + dx;
                            cells[i] = Math.Max(cells[i], (byte)1);
                        }
                    }
                }
                cells[(y + pad) * w + x + pad] = 2;
            }
        }
        return new PixelImage(w, h, cells);
    }

    /// <summary>Colours the cells (the fill fading from its first row to its last), adds the shadow and cuts to the ink.</summary>
    private DigitImage Paint(PixelImage image, DigitColor color)
    {
        int w = image.Width, h = image.Height;
        int firstRow = h, lastRow = 0;
        for (var i = 0; i < image.Cells.Length; i++)
        {
            if (image.Cells[i] == 2)
            {
                firstRow = Math.Min(firstRow, i / w);
                lastRow = Math.Max(lastRow, i / w);
            }
        }
        var shadow = HasShadow ? PixelDigits.Supersample : 0;
        var argb = new uint[w * h];
        for (var y = 0; y < h; y++)
        {
            var fill = Mix(color.FillTop, color.FillBottom, Math.Clamp((y - firstRow) / (double)Math.Max(1, lastRow - firstRow), 0, 1));
            for (var x = 0; x < w; x++)
            {
                var i = y * w + x;
                argb[i] = image.Cells[i] switch
                {
                    2 => fill,
                    1 => color.Outline,
                    _ => shadow > 0 && x >= shadow && y >= shadow && image.Cells[i - shadow * w - shadow] != 0 ? ShadowArgb : 0u,
                };
            }
        }
        return CropToInk(argb, w, h);
    }

    private static uint Mix(uint a, uint b, double t)
    {
        uint result = 0;
        for (var shift = 0; shift < 32; shift += 8)
        {
            double from = (a >> shift) & 0xFF, to = (b >> shift) & 0xFF;
            result |= (uint)Math.Round(from + (to - from) * t) << shift;
        }
        return result;
    }

    private static DigitImage CropToInk(uint[] argb, int w, int h)
    {
        int left = w, top = h, right = -1, bottom = -1;
        for (var i = 0; i < argb.Length; i++)
        {
            if (argb[i] != 0)
            {
                left = Math.Min(left, i % w);
                right = Math.Max(right, i % w);
                top = Math.Min(top, i / w);
                bottom = Math.Max(bottom, i / w);
            }
        }
        int width = right - left + 1, height = bottom - top + 1;
        var bgra = new byte[width * height * 4];
        for (var y = 0; y < height; y++)
        {
            for (var x = 0; x < width; x++)
            {
                // Little-endian 0xAARRGGBB is B, G, R, A in memory.
                BitConverter.TryWriteBytes(bgra.AsSpan((y * width + x) * 4), argb[(top + y) * w + left + x]);
            }
        }
        return new DigitImage(width, height, bgra);
    }

    /// <summary>Doubles the grid; with <paramref name="smooth"/>, by the Scale2x rule that <see cref="PixelDigits"/> uses.</summary>
    private static bool[] Double(bool[] src, int w, int h, bool smooth)
    {
        bool At(int x, int y) => x >= 0 && y >= 0 && x < w && y < h && src[y * w + x];
        var dst = new bool[w * 2 * h * 2];
        for (var y = 0; y < h; y++)
        {
            for (var x = 0; x < w; x++)
            {
                bool p = At(x, y), a = At(x, y - 1), b = At(x + 1, y), c = At(x - 1, y), d = At(x, y + 1);
                var i = y * 2 * (w * 2) + x * 2;
                dst[i] = smooth && c == a && c != d && a != b ? a : p;
                dst[i + 1] = smooth && a == b && a != c && b != d ? b : p;
                dst[i + w * 2] = smooth && d == c && d != b && c != a ? c : p;
                dst[i + w * 2 + 1] = smooth && b == d && b != a && d != c ? d : p;
            }
        }
        return dst;
    }

    /// <summary>5x9 glyphs from seven-segment names (a top, b and c right, d bottom, e and f left, g middle), with gaps between segments.</summary>
    private static string[][] SevenSegment(string[] digits) =>
    [
        .. digits.Select(on => Enumerable.Range(0, 9).Select(y => new string(Enumerable.Range(0, 5).Select(x =>
        {
            var across = x is >= 1 and <= 3;
            var lit = (across && y == 0 && on.Contains('a'))
                || (across && y == 4 && on.Contains('g'))
                || (across && y == 8 && on.Contains('d'))
                || (x == 4 && y is >= 1 and <= 3 && on.Contains('b'))
                || (x == 4 && y is >= 5 and <= 7 && on.Contains('c'))
                || (x == 0 && y is >= 5 and <= 7 && on.Contains('e'))
                || (x == 0 && y is >= 1 and <= 3 && on.Contains('f'));
            return lit ? '1' : '0';
        }).ToArray())).ToArray()),
    ];
}
