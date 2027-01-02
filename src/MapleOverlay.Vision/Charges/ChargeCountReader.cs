using MapleOverlay.Core.Detection;

namespace MapleOverlay.Vision.Charges;

/// <summary>A count read on an icon.</summary>
/// <param name="Value">The number; null when none is there.</param>
/// <param name="IsSure">The match is clean enough to believe without a second look.</param>
/// <param name="AtLeft">It is in the bottom-left corner instead of the bottom-right one.</param>
internal readonly record struct CountReading(int? Value, bool IsSure, bool AtLeft);

/// <summary>
/// Reads the small white count in a bottom corner of a skill icon: the charges of a quickslot skill or the stacks of a
/// buff. It looks only at those corners, so it works on any skill. The game draws the number in one of two
/// pixel fonts (<see cref="ChargeGlyphs"/>); both are tried. A digit is matched by how well its pixels stand out from
/// the ring of outline or shadow around them, so the icon art behind doesn't matter. Null when no number is there.
/// </summary>
/// <remarks>
/// Most counts are at the right, so that corner goes first and a clean number there ends the search. At the left the
/// game also draws the time left on a buff, whole minutes and the quantity of an item, in larger fonts; a digit there has
/// to be a cleaner match (<see cref="IsClear"/>).
/// </remarks>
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

    // At the left: where a digit's left pixels can be, and what sets it apart from the other numbers the game draws there.
    private const int LeftFrom = 2, LeftTo = 10;

    /// <summary>Lowest match score at the left. Nothing else there reached 0.82 on the fixtures, but for a 1.</summary>
    private const double LeftMinScore = 0.88;

    /// <summary>The same for a 1, which any upright line looks like: up to 0.93 on the fixtures.</summary>
    private const double LeftMinScoreOfOne = 0.94;

    /// <summary>How much darker than a digit's dimmest pixel each one around it is. Lines that go on past the digit aren't.</summary>
    private const int ClearBy = 10;

    /// <summary>
    /// The least a digit's bottom row has of its weakest colour, as a share of the strongest: counts are white there (0.74
    /// and more), the time left on a buff is orange to red and a bind's number orange (under 0.4).
    /// </summary>
    private const double WhiteAtBottom = 0.6;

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
    public static int? Read(CapturedFrame frame, int iconX, int iconY, int iconSize) => Look(frame, iconX, iconY, iconSize).Value;

    /// <summary>As the other overload, also saying how clean the match is and which corner it is in.</summary>
    /// <param name="knownAtLeft">The icon's count was seen at the left: only a clean number at the right is believed.</param>
    internal static CountReading Look(CapturedFrame frame, int iconX, int iconY, int iconSize, bool knownAtLeft = false)
    {
        ArgumentNullException.ThrowIfNull(frame);
        if (iconSize <= 0 || iconX < 0 || iconY < 0 || iconX + iconSize > frame.Width || iconY + iconSize > frame.Height)
        {
            return default;
        }

        // The icon at the glyphs' size, each pixel as its brightest channel (the fill is white to orange).
        Span<byte> icon = stackalloc byte[BaseIconSize * BaseIconSize];
        Span<byte> weakest = stackalloc byte[BaseIconSize * BaseIconSize];
        var pixels = frame.Pixels.Span;
        for (var y = 0; y < BaseIconSize; y++)
        {
            var row = (iconY + (2 * y + 1) * iconSize / (2 * BaseIconSize)) * frame.Stride;
            for (var x = 0; x < BaseIconSize; x++)
            {
                var i = row + (iconX + (2 * x + 1) * iconSize / (2 * BaseIconSize)) * CapturedFrame.BytesPerPixel;
                icon[y * BaseIconSize + x] = Math.Max(pixels[i], Math.Max(pixels[i + 1], pixels[i + 2]));
                weakest[y * BaseIconSize + x] = Math.Min(pixels[i], Math.Min(pixels[i + 1], pixels[i + 2]));
            }
        }

        var right = default(Reading);
        foreach (var font in ChargeGlyphs.Fonts)
        {
            right = Better(right, ReadAtRight(icon, font));
        }
        if (right.Score >= SureScore)
        {
            return new CountReading(right.Value, true, false);
        }
        var left = default(Reading);
        foreach (var font in ChargeGlyphs.Fonts)
        {
            left = Better(left, ReadAtLeft(icon, weakest, font));
        }
        // A poor match at the right beside a number at the left is icon art.
        return left.Score > 0 ? new CountReading(left.Value, left.Score >= SureScore, true)
            : right.Score > 0 && !knownAtLeft ? new CountReading(right.Value, false, false)
            : default;
    }

    private static Reading Better(Reading a, Reading b) => b.Score > a.Score ? b : a;

    private readonly record struct Reading(int Value, double Score);

    private static Reading ReadAtRight(ReadOnlySpan<byte> icon, IReadOnlyList<ChargeGlyph> font)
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

    private static Reading ReadAtLeft(ReadOnlySpan<byte> icon, ReadOnlySpan<byte> weakest, IReadOnlyList<ChargeGlyph> font)
    {
        // Any of its digits may be the one found first, so the others are looked for on both sides of it.
        var found = FindAtLeft(icon, weakest, font, LeftFrom, LeftTo, BottomFrom, BottomTo);
        if (found.Score <= 0)
        {
            return default;
        }

        var value = found.Digit;
        var score = found.Score;
        var place = 10;
        for (var first = found; ; place *= 10)
        {
            var next = default(Match);
            foreach (var glyph in font)
            {
                // Its right pixels are 2 to 5 before the next digit, as at the right.
                var match = FindAtLeft(icon, weakest, [glyph], first.Left - 4 - glyph.Width, first.Left - 1 - glyph.Width, first.Bottom, first.Bottom);
                next = match.Score > next.Score ? match : next;
            }
            if (next.Score <= 0 || next.Fill < first.Fill - DimmerAllowed)
            {
                break;
            }
            value += next.Digit * place;
            score = Math.Min(score, next.Score);
            first = next;
        }
        for (var last = found; ;)
        {
            var end = last.Left + font.First(g => g.Digit == last.Digit).Width - 1;
            var next = FindAtLeft(icon, weakest, font, end + 2, end + 5, last.Bottom, last.Bottom);
            if (next.Score <= 0 || next.Fill < last.Fill - DimmerAllowed)
            {
                break;
            }
            value = value * 10 + next.Digit;
            score = Math.Min(score, next.Score);
            last = next;
        }
        return new Reading(value, score);
    }

    private static Match FindAtLeft(
        ReadOnlySpan<byte> icon, ReadOnlySpan<byte> weakest, IReadOnlyList<ChargeGlyph> font, int leftFrom, int leftTo, int bottomFrom, int bottomTo)
    {
        var best = default(Match);
        foreach (var glyph in font)
        {
            var least = glyph.Digit == 1 ? LeftMinScoreOfOne : LeftMinScore;
            for (var bottom = bottomFrom; bottom <= bottomTo; bottom++)
            {
                for (var left = leftFrom; left <= leftTo; left++)
                {
                    var top = bottom - glyph.Height + 1;
                    if (!IsClear(icon, weakest, glyph, left, top))
                    {
                        continue; // nearly all places, and sooner told than scored
                    }
                    var (score, fill) = Score(icon, glyph, left, top);
                    if (score >= least && score > best.Score)
                    {
                        best = new Match(glyph.Digit, left, bottom, score, fill);
                    }
                }
            }
        }
        return best;
    }

    /// <summary>
    /// Whether a digit stands by itself and is white at its bottom. Part of a digit of a larger font, or of a line of the
    /// icon art, goes on in a pixel beside it; what is left of one (the side of a large 0) only across a corner.
    /// </summary>
    private static bool IsClear(ReadOnlySpan<byte> icon, ReadOnlySpan<byte> weakest, ChargeGlyph glyph, int left, int top)
    {
        if (left < 1 || top < 1 || left + glyph.Width >= BaseIconSize || top + glyph.Height >= BaseIconSize)
        {
            return false;
        }
        int dimmest = byte.MaxValue;
        foreach (var (dx, dy) in glyph.Fill)
        {
            var i = (top + dy) * BaseIconSize + left + dx;
            dimmest = Math.Min(dimmest, icon[i]);
            if (dimmest < MinFill)
            {
                return false;
            }
            if (dy == glyph.Height - 1 && weakest[i] < WhiteAtBottom * icon[i])
            {
                return false;
            }
        }
        foreach (var (dx, dy) in glyph.Ring)
        {
            if (icon[(top + dy) * BaseIconSize + left + dx] > dimmest - ClearBy)
            {
                return false;
            }
        }
        if (glyph.Width > 1)
        {
            return true;
        }
        foreach (var dy in (ReadOnlySpan<int>)[-1, glyph.Height])
        {
            var row = (top + dy) * BaseIconSize + left;
            if (Math.Max(icon[row - 1], icon[row + 1]) > dimmest - ClearBy)
            {
                return false;
            }
        }
        return true;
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
