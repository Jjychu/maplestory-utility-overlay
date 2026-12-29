using MapleOverlay.Core.Detection;

namespace MapleOverlay.Vision.Charges;

/// <summary>
/// Reads the small white count in the bottom-right corner of a skill icon: the charges of a quickslot skill or the
/// stacks of a buff. It looks only at that corner, so it works on any skill. The game draws the number in one of two
/// pixel fonts (<see cref="ChargeGlyphs"/>); both are tried. A digit is matched by how well its pixels stand out from
/// the ring of outline or shadow around them, so the icon art behind doesn't matter. Null when no number is there.
/// </summary>
public static class ChargeCountReader
{
    /// <summary>Icon size the glyphs are drawn at; bigger icons are sampled down to it.</summary>
    public const int BaseIconSize = 32;

    /// <summary>Lowest match score (normalized cross-correlation) a digit is accepted at.</summary>
    private const double MinScore = 0.82;

    /// <summary>A read at least this good is a clean copy of the digit, trusted from one look.</summary>
    private const double SureScore = 0.97;

    /// <summary>A digit's dimmest fill pixel is at least this bright: low enough for a count dimmed with its icon during a use.</summary>
    private const int MinFill = 80;

    /// <summary>Lowest brightness step from the outline around a digit up to its fill.</summary>
    private const int MinContrast = 30;

    // Where the last digit's right and bottom pixels can be, in base pixels from the icon's top-left.
    private const int RightFrom = 22, RightTo = 29, BottomFrom = 25, BottomTo = 29;

    /// <summary>
    /// How much dimmer than the last digit the one before it may be: both are the same white, while a box or edge of the
    /// icon art beside a single digit (which can be shaped like a 1) is greyer.
    /// </summary>
    private const double DimmerAllowed = 30;

    /// <summary>
    /// Some icons have a box in the corner for the count (and a letter in it when there is none). Its left edge is as long as
    /// a 1 and lies here, but gets darker downwards: 0.75 and less from its brightest to its dimmest pixel, a digit's 0.84 and more.
    /// </summary>
    private const int BoxEdgeFrom = 21, BoxEdgeTo = 23;

    private const double DigitEvenness = 0.8;

    private const int MaxDigits = 2;

    /// <summary>
    /// How white the darkest channel of an icon's pixels is on average when it is washed out by the flash after a use: no
    /// count can be seen then. Icons at rest are well below it (about 130 for a pale one), the flash well above (240).
    /// </summary>
    private const int WashedOut = 180;

    /// <summary>True while the flash after a use hides the icon.</summary>
    public static bool IsWashedOut(CapturedFrame frame, int iconX, int iconY, int iconSize)
    {
        ArgumentNullException.ThrowIfNull(frame);
        if (iconSize <= 0 || iconX < 0 || iconY < 0 || iconX + iconSize > frame.Width || iconY + iconSize > frame.Height)
        {
            return false;
        }
        var pixels = frame.Pixels.Span;
        long sum = 0;
        for (var y = iconY; y < iconY + iconSize; y++)
        {
            for (var x = iconX; x < iconX + iconSize; x++)
            {
                var i = y * frame.Stride + x * CapturedFrame.BytesPerPixel;
                sum += Math.Min(pixels[i], Math.Min(pixels[i + 1], pixels[i + 2]));
            }
        }
        return sum > (long)WashedOut * iconSize * iconSize;
    }

    /// <summary>Reads the count of the icon whose top-left corner is at (<paramref name="iconX"/>, <paramref name="iconY"/>).</summary>
    public static int? Read(CapturedFrame frame, int iconX, int iconY, int iconSize) =>
        Read(frame, iconX, iconY, iconSize, out _);

    /// <summary>As the other overload, also saying whether the match is clean enough to believe without a second look.</summary>
    public static int? Read(CapturedFrame frame, int iconX, int iconY, int iconSize, out bool sure)
    {
        sure = false;
        ArgumentNullException.ThrowIfNull(frame);
        if (iconSize <= 0 || iconX < 0 || iconY < 0 || iconX + iconSize > frame.Width || iconY + iconSize > frame.Height)
        {
            return null;
        }

        // The icon at the glyphs' size, each pixel as its brightest channel (the fill is white to orange).
        Span<byte> icon = stackalloc byte[BaseIconSize * BaseIconSize];
        var pixels = frame.Pixels.Span;
        for (var y = 0; y < BaseIconSize; y++)
        {
            var row = (iconY + (2 * y + 1) * iconSize / (2 * BaseIconSize)) * frame.Stride;
            for (var x = 0; x < BaseIconSize; x++)
            {
                var i = row + (iconX + (2 * x + 1) * iconSize / (2 * BaseIconSize)) * CapturedFrame.BytesPerPixel;
                icon[y * BaseIconSize + x] = Math.Max(pixels[i], Math.Max(pixels[i + 1], pixels[i + 2]));
            }
        }

        var best = default(Reading);
        foreach (var font in ChargeGlyphs.Fonts)
        {
            var reading = ReadFont(icon, font);
            if (reading.Score > best.Score)
            {
                best = reading;
            }
        }
        sure = best.Score >= SureScore;
        return best.Score > 0 ? best.Value : null;
    }

    private readonly record struct Reading(int Value, double Score);

    private static Reading ReadFont(ReadOnlySpan<byte> icon, IReadOnlyList<ChargeGlyph> font)
    {
        var last = Find(icon, font, RightFrom, RightTo, BottomFrom, BottomTo);
        if (last.Score <= 0)
        {
            return default;
        }

        var value = last.Digit;
        var score = last.Score;
        var place = 10;
        var left = last.Left;
        for (var digits = 1; digits < MaxDigits; digits++)
        {
            // The next digit is a few pixels to the left on the same baseline; a narrow "1" leaves a wider gap.
            var next = Find(icon, font, left - 5, left - 2, last.Bottom, last.Bottom);
            if (next.Score <= 0 || next.Fill < last.Fill - DimmerAllowed)
            {
                break;
            }
            value += next.Digit * place;
            place *= 10;
            left = next.Left;
            score = Math.Min(score, next.Score);
        }
        return new Reading(value, score);
    }

    private readonly record struct Match(int Digit, int Left, int Bottom, double Score, double Fill);

    private static Match Find(
        ReadOnlySpan<byte> icon, IReadOnlyList<ChargeGlyph> font, int rightFrom, int rightTo, int bottomFrom, int bottomTo)
    {
        var best = default(Match);
        foreach (var glyph in font)
        {
            for (var bottom = bottomFrom; bottom <= bottomTo; bottom++)
            {
                for (var right = rightFrom; right <= rightTo; right++)
                {
                    var left = right - glyph.Width + 1;
                    var (score, fill) = Score(icon, glyph, left, bottom - glyph.Height + 1);
                    if (score >= MinScore && score > best.Score)
                    {
                        best = new Match(glyph.Digit, left, bottom, score, fill);
                    }
                }
            }
        }
        return best;
    }

    // Correlation of the pixels with "fill bright, ring dark"; 0 when the fill or the contrast is too weak.
    private static (double Score, double Fill) Score(ReadOnlySpan<byte> icon, ChargeGlyph glyph, int left, int top)
    {
        if (left < 1 || top < 1 || left + glyph.Width >= BaseIconSize || top + glyph.Height >= BaseIconSize)
        {
            return default;
        }

        double fill = 0, ring = 0, fillSquares = 0, ringSquares = 0;
        int dimmest = byte.MaxValue, brightest = 0;
        foreach (var (dx, dy) in glyph.Fill)
        {
            var v = icon[(top + dy) * BaseIconSize + left + dx];
            if (v < MinFill)
            {
                return default;
            }
            (dimmest, brightest) = (Math.Min(dimmest, v), Math.Max(brightest, v));
            fill += v;
            fillSquares += v * v;
        }
        if (glyph.Digit == 1 && left is >= BoxEdgeFrom and <= BoxEdgeTo && dimmest < DigitEvenness * brightest)
        {
            return default;
        }
        foreach (var (dx, dy) in glyph.Ring)
        {
            var v = icon[(top + dy) * BaseIconSize + left + dx];
            ring += v;
            ringSquares += v * v;
        }

        double nf = glyph.Fill.Count, nr = glyph.Ring.Count, n = nf + nr;
        var contrast = fill / nf - ring / nr;
        if (contrast < MinContrast)
        {
            return default;
        }
        var mean = (fill + ring) / n;
        var variance = (fillSquares + ringSquares) / n - mean * mean;
        return (contrast * Math.Sqrt(nf * nr) / n / Math.Sqrt(variance), fill / nf);
    }
}
