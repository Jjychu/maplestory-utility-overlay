using MapleOverlay.Core.Detection;

namespace MapleOverlay.Vision.Quickslot;

/// <summary>Brightness measurement for quickslot cells. Plain managed code; no image library.</summary>
public static class QuickslotBrightness
{
    /// <summary>
    /// Mean grey level (0–255, Rec. 601 luma) of the pixels inside <paramref name="box"/>. The box must fit
    /// inside the frame.
    /// </summary>
    public static double MeanGrey(CapturedFrame frame, QuickslotBox box)
    {
        CheckBox(frame, box);
        return Mean(frame.Pixels.Span, frame.Stride, box, Grey) / 1000.0;
    }

    /// <summary>
    /// Mean of each pixel's brightest channel (HSV "value", 0–255) inside <paramref name="box"/>. Unlike luma it
    /// doesn't rate saturated red or blue icons as dark, so the grey cooldown overlay darkening them shows clearly.
    /// The box must fit inside the frame.
    /// </summary>
    public static double MeanValue(CapturedFrame frame, QuickslotBox box)
    {
        CheckBox(frame, box);
        return Mean(frame.Pixels.Span, frame.Stride, box, Value);
    }

    /// <summary>
    /// The ready level (<see cref="WatchedQuickslotCell.ReadyLevel"/>) measured on a calibration template of the cell:
    /// its mean brightest channel. Null when the template can't be a ready icon at rest: nearly black (an empty or
    /// failed crop), or as bright in grey as the ready flash (at or above <paramref name="flashLevel"/>), because a
    /// reference that high would make the icon at rest look used.
    /// </summary>
    /// <remarks>
    /// The re-arm level (the threshold less the re-arm margin) isn't the limit: a very bright icon rests above it (seen
    /// in game: grey 171 with the default 180 threshold), and with no known level such a cell is never re-armed while
    /// ready, so its ready level was never measured and no use of it was seen.
    /// </remarks>
    /// <param name="bgra">The template's pixels, BGRA, rows packed (stride = width * 4).</param>
    /// <param name="flashLevel">The cell's ready threshold, as a mean grey level.</param>
    public static double? ReadyLevelOfTemplate(ReadOnlySpan<byte> bgra, int width, int height, double flashLevel)
    {
        if (width <= 0 || height <= 0 || bgra.Length < width * height * CapturedFrame.BytesPerPixel)
        {
            return null;
        }
        var box = new QuickslotBox(0, 0, width, height);
        var stride = width * CapturedFrame.BytesPerPixel;
        var grey = Mean(bgra, stride, box, Grey) / 1000.0;
        var value = Mean(bgra, stride, box, Value);
        return value < MinReadyLevel || grey >= flashLevel ? null : value;
    }

    /// <summary>Templates darker than this (mean brightest channel) aren't used as a ready level.</summary>
    public const double MinReadyLevel = 16;

    private static void CheckBox(CapturedFrame frame, QuickslotBox box)
    {
        ArgumentNullException.ThrowIfNull(frame);
        if (!box.FitsInside(frame.Width, frame.Height))
        {
            throw new ArgumentOutOfRangeException(nameof(box), box, "The box must lie inside the frame.");
        }
    }

    // BGRA; luma weights 0.114 / 0.587 / 0.299 scaled by 1000.
    private static int Grey(byte b, byte g, byte r) => b * 114 + g * 587 + r * 299;

    private static int Value(byte b, byte g, byte r) => Math.Max(b, Math.Max(g, r));

    private static double Mean(ReadOnlySpan<byte> pixels, int stride, QuickslotBox box, Func<byte, byte, byte, int> measure)
    {
        long sum = 0;
        for (var y = box.Y; y < box.Y + box.Height; y++)
        {
            var row = pixels.Slice(y * stride + box.X * CapturedFrame.BytesPerPixel, box.Width * CapturedFrame.BytesPerPixel);
            for (var i = 0; i < row.Length; i += CapturedFrame.BytesPerPixel)
            {
                sum += measure(row[i], row[i + 1], row[i + 2]);
            }
        }
        return (double)sum / ((long)box.Width * box.Height);
    }
}
