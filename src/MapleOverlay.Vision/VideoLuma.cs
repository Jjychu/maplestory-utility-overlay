namespace MapleOverlay.Vision;

/// <summary>Reads the brightness of a video's frame (<see cref="Core.Detection.CapturedFrame.Luma"/>).</summary>
internal static class VideoLuma
{
    /// <summary>
    /// The mean brightness of the pixels one 1x pixel covers at a whole UI scale, which evens out some of the compression.
    /// The block must lie in the frame.
    /// </summary>
    public static int Block(ReadOnlySpan<byte> luma, int width, int x, int y, int scale)
    {
        if (scale == 1)
        {
            return luma[y * width + x];
        }
        var sum = 0;
        for (var row = 0; row < scale; row++)
        {
            foreach (var value in luma.Slice((y + row) * width + x, scale))
            {
                sum += value;
            }
        }
        return (sum + scale * scale / 2) / (scale * scale);
    }
}
