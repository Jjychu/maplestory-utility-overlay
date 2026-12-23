using System.Text;
using System.Text.RegularExpressions;

namespace MapleOverlay.Vision.CharacterName;

/// <summary>Reads text from a small picture. The app's one is Windows' built-in OCR; tests use a fake.</summary>
public interface ITextRecognizer
{
    /// <summary>The lines of text found in a picture of tightly packed BGRA pixels (empty when there is none).</summary>
    IReadOnlyList<string> Recognize(int width, int height, byte[] bgra);
}

/// <summary>What one look at the screen read: every OCR line, and the guesses at the character's name.</summary>
public sealed record NameReading(IReadOnlyList<string> Lines, IReadOnlyList<string> Guesses)
{
    public static NameReading Empty { get; } = new([], []);

    /// <summary>The most common guess (ties: the longer one), or null when nothing name-like was read.</summary>
    public string? Consensus() => Guesses
        .GroupBy(g => g, StringComparer.Ordinal)
        .OrderByDescending(g => g.Count()).ThenByDescending(g => g.Key.Length)
        .Select(g => g.Key).FirstOrDefault();
}

/// <summary>
/// Reads the character's name from the game's bottom-left status bar ("Lv. 294  Name"). The name is drawn in one
/// light blue-grey over a translucent bar, so the picture is first reduced to just the pixels of that colour
/// (dark text on white), then enlarged smoothly and read at a few sizes. Windows' OCR reads the raw bar unreliably over bright
/// backgrounds; with the colour isolated it found the name in every frame measured (see docs/decisions.md).
/// Only runs when asked, never per frame.
/// </summary>
public sealed class CharacterNameReader(ITextRecognizer recognizer)
{
    /// <summary>The enlargements tried; the guesses of all of them are pooled.</summary>
    internal static readonly int[] Enlargements = [1, 2, 3];

    // The area is 1440p-based, scaled by height: the bar's left end to well past a long name, and a band tall
    // enough for every UI size.
    private const double RegionWidth1440 = 600;
    private const double BandTop1440 = 110;
    private const double BandBottom1440 = 20;

    private static readonly Regex LevelToken = new(@"^l[vw]\.?(?<level>\S{0,4})$", RegexOptions.IgnoreCase | RegexOptions.Compiled);

    /// <summary>The box (client pixels) the reader looks at for a frame of this size.</summary>
    public static (int X, int Y, int Width, int Height) Region(int width, int height)
    {
        var s = height / 1440.0;
        var w = Math.Min(width, (int)Math.Round(RegionWidth1440 * s));
        var top = Math.Max(0, height - (int)Math.Round(BandTop1440 * s));
        var bottom = Math.Max(top + 1, height - (int)Math.Round(BandBottom1440 * s));
        return (0, top, Math.Max(1, w), Math.Min(height, bottom) - top);
    }

    /// <param name="bgra">The game picture, tightly packed 32-bit BGRA, row by row from the top-left.</param>
    public NameReading Read(int width, int height, ReadOnlyMemory<byte> bgra)
    {
        if (width < 64 || height < 64 || bgra.Length != (long)width * height * 4)
        {
            return NameReading.Empty;
        }
        var (rx, ry, rw, rh) = Region(width, height);
        return ReadArea(width, bgra.Span, rx, ry, rw, rh);
    }

    /// <summary>Reads a picture of just the <see cref="Region"/> of a client of this size, tightly packed BGRA.</summary>
    public NameReading ReadRegion(int clientWidth, int clientHeight, byte[] area)
    {
        ArgumentNullException.ThrowIfNull(area);
        var (_, _, w, h) = Region(clientWidth, clientHeight);
        return area.Length == w * h * 4 ? ReadArea(w, area, 0, 0, w, h) : NameReading.Empty;
    }

    /// <summary>Which pixels of a tightly packed BGRA picture are the name's colour.</summary>
    internal static bool[] NamePixels(ReadOnlySpan<byte> bgra)
    {
        var result = new bool[bgra.Length / 4];
        for (var i = 0; i < result.Length; i++)
        {
            result[i] = IsNameColour(bgra[i * 4], bgra[i * 4 + 1], bgra[i * 4 + 2]);
        }
        return result;
    }

    private static bool IsNameColour(int b, int g, int r) =>
        Math.Abs(b - NameB) <= 10 && Math.Abs(g - NameG) <= 10 && Math.Abs(r - NameR) <= 10;

    private NameReading ReadArea(int stride, ReadOnlySpan<byte> bgra, int rx, int ry, int rw, int rh)
    {
        var lines = new List<string>();
        var guesses = new List<string>();
        // First only the name's exact colour (the bar's other text and the map's bluish stones drop out); if that finds
        // nothing, the looser tint test, which survives a different shade.
        foreach (var exact in new[] { true, false })
        {
            var mask = Mask(stride, bgra, rx, ry, rw, rh, exact);
            foreach (var factor in Enlargements)
            {
                var picture = Enlarge(mask, rw, rh, factor, out var pw, out var ph);
                foreach (var line in recognizer.Recognize(pw, ph, picture))
                {
                    lines.Add(line);
                    if (Guess(line) is { } name)
                    {
                        guesses.Add(name);
                    }
                }
            }
            if (guesses.Count > 0)
            {
                break;
            }
        }
        return new NameReading(lines, guesses);
    }

    /// <summary>
    /// The name in one OCR line: the longest word with at least two letters, the later one on a tie. A "Lv.294" word
    /// (the level, when it was kept in the picture) doesn't count, and the level's misread pieces ("Zl", "I") are too
    /// short to win. Null when there is no such word.
    /// </summary>
    internal static string? Guess(string line)
    {
        string? best = null;
        foreach (var token in line.Split([' ', '\t', '|'], StringSplitOptions.RemoveEmptyEntries))
        {
            if (LevelToken.IsMatch(token))
            {
                continue;
            }
            var word = Clean(token);
            if (word.Count(char.IsLetter) >= 2 && (best is null || word.Length >= best.Length))
            {
                best = word;
            }
        }
        return best;
    }

    private static string Clean(string token)
    {
        var text = new StringBuilder();
        foreach (var c in token)
        {
            if (char.IsLetterOrDigit(c))
            {
                text.Append(c);
            }
        }
        return text.ToString();
    }

    // The name's colour in the game's status bar (a flat light blue-grey at every size seen).
    private const int NameR = 196, NameG = 218, NameB = 225;

    // Dark pixels on white where the source is the name's colour. Exact: pixels within a few levels of it, plus the darker
    // blended pixels of the letters' edges that touch such a pixel (a thin font loses its strokes without them, while
    // bluish stones in the map have hardly any exact pixels to attach to). Loose: any light pixel whose blue and green
    // clearly exceed its red.
    private static byte[] Mask(int stride, ReadOnlySpan<byte> bgra, int rx, int ry, int rw, int rh, bool exact)
    {
        var mask = new byte[rw * rh];
        var core = new bool[rw * rh];
        var edge = new bool[rw * rh];
        for (var y = 0; y < rh; y++)
        {
            var row = ((ry + y) * stride + rx) * 4;
            for (var x = 0; x < rw; x++)
            {
                int b = bgra[row + x * 4], g = bgra[row + x * 4 + 1], r = bgra[row + x * 4 + 2];
                var i = y * rw + x;
                if (exact)
                {
                    core[i] = IsNameColour(b, g, r);
                    edge[i] = !core[i] && Math.Abs(b - NameB) <= 60 && Math.Abs(g - NameG) <= 60 && Math.Abs(r - NameR) <= 60;
                }
                else
                {
                    core[i] = b - r >= 10 && g - r >= 8 && (r + g + b) / 3 >= 125;
                }
            }
        }
        for (var y = 0; y < rh; y++)
        {
            for (var x = 0; x < rw; x++)
            {
                var i = y * rw + x;
                var text = core[i] || (edge[i] && Touches(core, rw, rh, x, y));
                mask[i] = text ? (byte)0 : (byte)255;
            }
        }
        return mask;
    }

    private static bool Touches(bool[] core, int w, int h, int x, int y)
    {
        for (var dy = -1; dy <= 1; dy++)
        {
            for (var dx = -1; dx <= 1; dx++)
            {
                int nx = x + dx, ny = y + dy;
                if (nx >= 0 && ny >= 0 && nx < w && ny < h && core[ny * w + nx])
                {
                    return true;
                }
            }
        }
        return false;
    }

    // Smooth (bilinear) enlargement with a white margin, as BGRA. Blocky enlargement read worse, "rn" for "m" above all.
    private static byte[] Enlarge(byte[] mask, int w, int h, int factor, out int pw, out int ph)
    {
        const int margin = 8;
        pw = w * factor + 2 * margin;
        ph = h * factor + 2 * margin;
        var picture = new byte[pw * ph * 4];
        Array.Fill(picture, (byte)255);
        for (var y = 0; y < h * factor; y++)
        {
            var sy = Math.Clamp((y + 0.5) / factor - 0.5, 0, h - 1);
            var (y0, fy) = ((int)sy, sy - (int)sy);
            var (top, bottom) = (y0 * w, Math.Min(h - 1, y0 + 1) * w);
            var row = ((y + margin) * pw + margin) * 4;
            for (var x = 0; x < w * factor; x++)
            {
                var sx = Math.Clamp((x + 0.5) / factor - 0.5, 0, w - 1);
                var (x0, fx) = ((int)sx, sx - (int)sx);
                var x1 = Math.Min(w - 1, x0 + 1);
                var v = (byte)Math.Round(
                    (mask[top + x0] * (1 - fx) + mask[top + x1] * fx) * (1 - fy)
                    + (mask[bottom + x0] * (1 - fx) + mask[bottom + x1] * fx) * fy);
                var i = row + x * 4;
                picture[i] = picture[i + 1] = picture[i + 2] = v;
            }
        }
        return picture;
    }
}
