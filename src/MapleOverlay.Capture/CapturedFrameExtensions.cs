using MapleOverlay.Core.Detection;

namespace MapleOverlay.Capture;

public static class CapturedFrameExtensions
{
    /// <summary>
    /// Copies the frame into its own tightly packed buffer, so it can be kept after the capture thread moves on
    /// (e.g. a screenshot for the calibration wizard). Keeps <see cref="CapturedFrame.ReadRegions"/>, so a copy of a frame
    /// read only in parts doesn't pass for a whole one.
    /// </summary>
    public static CapturedFrame Copy(this CapturedFrame frame)
    {
        ArgumentNullException.ThrowIfNull(frame);
        var rowBytes = frame.Width * CapturedFrame.BytesPerPixel;
        var pixels = new byte[rowBytes * frame.Height];
        var source = frame.Pixels.Span;
        for (var y = 0; y < frame.Height; y++)
        {
            source.Slice(y * frame.Stride, rowBytes).CopyTo(pixels.AsSpan(y * rowBytes, rowBytes));
        }
        return new CapturedFrame(frame.Width, frame.Height, rowBytes, pixels, frame.Timestamp, frame.ReadRegions);
    }
}
