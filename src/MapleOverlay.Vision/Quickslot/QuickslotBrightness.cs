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
        ArgumentNullException.ThrowIfNull(frame);
        if (!box.FitsInside(frame.Width, frame.Height))
        {
            throw new ArgumentOutOfRangeException(nameof(box), box, "The box must lie inside the frame.");
        }

        var pixels = frame.Pixels.Span;
        long sum = 0;
        for (var y = box.Y; y < box.Y + box.Height; y++)
        {
            var row = pixels.Slice(y * frame.Stride + box.X * CapturedFrame.BytesPerPixel, box.Width * CapturedFrame.BytesPerPixel);
            for (var i = 0; i < row.Length; i += CapturedFrame.BytesPerPixel)
            {
                // BGRA; weights 0.114 / 0.587 / 0.299 scaled by 1000.
                sum += row[i] * 114 + row[i + 1] * 587 + row[i + 2] * 299;
            }
        }
        return sum / 1000.0 / ((long)box.Width * box.Height);
    }

    /// <summary>
    /// Mean of each pixel's brightest channel (HSV "value", 0–255) inside <paramref name="box"/>. Unlike luma it
    /// doesn't rate saturated red or blue icons as dark, so the grey cooldown overlay darkening them shows clearly.
    /// The box must fit inside the frame.
    /// </summary>
    public static double MeanValue(CapturedFrame frame, QuickslotBox box)
    {
        ArgumentNullException.ThrowIfNull(frame);
        if (!box.FitsInside(frame.Width, frame.Height))
        {
            throw new ArgumentOutOfRangeException(nameof(box), box, "The box must lie inside the frame.");
        }

        var pixels = frame.Pixels.Span;
        long sum = 0;
        for (var y = box.Y; y < box.Y + box.Height; y++)
        {
            var row = pixels.Slice(y * frame.Stride + box.X * CapturedFrame.BytesPerPixel, box.Width * CapturedFrame.BytesPerPixel);
            for (var i = 0; i < row.Length; i += CapturedFrame.BytesPerPixel)
            {
                sum += Math.Max(row[i], Math.Max(row[i + 1], row[i + 2]));
            }
        }
        return (double)sum / ((long)box.Width * box.Height);
    }
}
