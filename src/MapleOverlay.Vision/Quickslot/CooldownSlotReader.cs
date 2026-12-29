using MapleOverlay.Core.Detection;

namespace MapleOverlay.Vision.Quickslot;

/// <summary>What one quickslot cell of a "sequence" button shows (see <see cref="CooldownSlotReader"/>).</summary>
/// <param name="HasNumber">The yellow cooldown number is showing.</param>
/// <param name="StripDark">A dark strip runs along the bottom edge (the last seconds of the cooldown).</param>
/// <param name="HasLine">A white line runs corner to corner over the button: the sequence can't be used.</param>
/// <param name="Level">The mean brightest channel of the cell, not counting the number's pixels.</param>
public readonly record struct CooldownSlotReading(bool HasNumber, bool StripDark, bool HasLine, double Level)
{
    /// <summary>The cooldown is still showing: a number or the dark strip.</summary>
    public bool OnCooldown => HasNumber || StripDark;
}

/// <summary>
/// Reads the look of a cell whose skill gives no white ready flash (the burst and mini burst buttons): on cooldown it
/// is dimmed with a yellow number in the middle, in the last seconds it is bright again with the number and a dark strip
/// along the bottom edge, and when ready it is plainly bright with neither. A white line from the bottom-left to the
/// top-right corner marks a sequence that can't be used. Everything is measured against the cell itself (its size,
/// its own bottom against its own middle), so it holds at any UI size.
/// </summary>
public static class CooldownSlotReader
{
    /// <summary>Yellow pixels needed for a number, as a share of the cell (a lone "1" is about 1.2 %).</summary>
    public const double NumberShare = 0.005;

    /// <summary>
    /// Yellow this close to the cell's edge, as a share of its size, is no number: the button's corners are round and what
    /// is behind them shows (seen in game: a yellow boss effect was read as a cooldown on a ready button). A number is in the middle.
    /// </summary>
    public const double Rim = 0.1;

    /// <summary>The bottom edge is a strip when its level is under this share of the middle's.</summary>
    public const double StripRatio = 0.9;

    /// <summary>Share of the diagonal that must be white to count as the line (the button's white text reaches about 0.3).</summary>
    public const double LineShare = 0.7;

    public static CooldownSlotReading Read(CapturedFrame frame, QuickslotBox box)
    {
        ArgumentNullException.ThrowIfNull(frame);
        if (!box.FitsInside(frame.Width, frame.Height))
        {
            throw new ArgumentOutOfRangeException(nameof(box), box, "The box must lie inside the frame.");
        }

        var pixels = frame.Pixels.Span;
        var w = box.Width;
        var h = box.Height;
        var left = (int)(w * 0.12);
        var right = w - left;
        var midFrom = (int)(h * 0.25);
        var midTo = (int)(h * 0.65);
        var botFrom = (int)(h * 0.78);
        var botTo = Math.Max(botFrom + 1, (int)(h * 0.94));

        var (rimX, rimY) = ((int)Math.Ceiling(w * Rim), (int)Math.Ceiling(h * Rim));

        long yellow = 0;
        long sum = 0;
        long counted = 0;
        long midSum = 0, midCount = 0, botSum = 0, botCount = 0;
        for (var y = 0; y < h; y++)
        {
            var row = pixels.Slice((box.Y + y) * frame.Stride + box.X * CapturedFrame.BytesPerPixel, w * CapturedFrame.BytesPerPixel);
            for (var x = 0; x < w; x++)
            {
                byte b = row[x * 4], g = row[x * 4 + 1], r = row[x * 4 + 2];
                if (r > 180 && g > 150 && b < 90)
                {
                    if (x >= rimX && x < w - rimX && y >= rimY && y < h - rimY)
                    {
                        yellow++;
                    }
                    continue;
                }
                var v = Math.Max(r, Math.Max(g, b));
                sum += v;
                counted++;
                if (x >= left && x < right)
                {
                    if (y >= midFrom && y < midTo)
                    {
                        midSum += v;
                        midCount++;
                    }
                    else if (y >= botFrom && y < botTo)
                    {
                        botSum += v;
                        botCount++;
                    }
                }
            }
        }

        var hasNumber = yellow >= Math.Max(4, w * h * NumberShare);
        var stripDark = midCount > 0 && botCount > 0 && (double)botSum / botCount < StripRatio * midSum / midCount;
        var level = counted == 0 ? 0 : (double)sum / counted;
        return new CooldownSlotReading(hasNumber, stripDark, HasWhiteLine(pixels, frame.Stride, box), level);
    }

    // The bottom-left to top-right diagonal, each point looked at with its neighbours so a 1 px line is found.
    private static bool HasWhiteLine(ReadOnlySpan<byte> pixels, int stride, QuickslotBox box)
    {
        var n = Math.Min(box.Width, box.Height);
        var from = (int)(n * 0.12);
        var to = n - from;
        var white = 0;
        var total = 0;
        for (var k = from; k < to; k++)
        {
            total++;
            if (IsWhiteAround(pixels, stride, box, k, n - 1 - k))
            {
                white++;
            }
        }
        return total > 0 && white >= total * LineShare;
    }

    private static bool IsWhiteAround(ReadOnlySpan<byte> pixels, int stride, QuickslotBox box, int cx, int cy)
    {
        for (var dy = -1; dy <= 1; dy++)
        {
            for (var dx = -1; dx <= 1; dx++)
            {
                int x = cx + dx, y = cy + dy;
                if (x < 0 || y < 0 || x >= box.Width || y >= box.Height)
                {
                    continue;
                }
                var i = (box.Y + y) * stride + (box.X + x) * CapturedFrame.BytesPerPixel;
                if (Math.Min(pixels[i], Math.Min(pixels[i + 1], pixels[i + 2])) > 225)
                {
                    return true;
                }
            }
        }
        return false;
    }
}
