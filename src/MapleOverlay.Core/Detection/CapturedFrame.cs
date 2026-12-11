namespace MapleOverlay.Core.Detection;

/// <summary>
/// One captured image of the game's client area, as 32-bit BGRA pixels (the Windows Graphics Capture
/// format). Detectors must treat the pixels as read-only and must not keep the frame after processing.
/// </summary>
public sealed class CapturedFrame
{
    public const int BytesPerPixel = 4;

    public CapturedFrame(int width, int height, int stride, ReadOnlyMemory<byte> pixels, TimeSpan timestamp)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(width);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(height);
        if (stride < width * BytesPerPixel)
        {
            throw new ArgumentOutOfRangeException(nameof(stride), stride, "Stride must be at least width * 4 bytes.");
        }
        if (pixels.Length < (long)stride * (height - 1) + width * BytesPerPixel)
        {
            throw new ArgumentException("Pixel buffer is too small for the given size and stride.", nameof(pixels));
        }

        Width = width;
        Height = height;
        Stride = stride;
        Pixels = pixels;
        Timestamp = timestamp;
    }

    /// <summary>Width in pixels.</summary>
    public int Width { get; }

    /// <summary>Height in pixels.</summary>
    public int Height { get; }

    /// <summary>Bytes from the start of one row to the start of the next.</summary>
    public int Stride { get; }

    /// <summary>BGRA pixels, row by row from the top-left.</summary>
    public ReadOnlyMemory<byte> Pixels { get; }

    /// <summary>Capture time on the <see cref="IClock.Now"/> timeline.</summary>
    public TimeSpan Timestamp { get; }
}
