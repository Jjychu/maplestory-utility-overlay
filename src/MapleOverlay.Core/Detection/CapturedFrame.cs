namespace MapleOverlay.Core.Detection;

/// <summary>
/// One captured image of the game's client area, as 32-bit BGRA pixels (the Windows Graphics Capture
/// format). Detectors must treat the pixels as read-only and must not keep the frame after processing.
/// </summary>
public sealed class CapturedFrame
{
    public const int BytesPerPixel = 4;

    public CapturedFrame(
        int width, int height, int stride, ReadOnlyMemory<byte> pixels, TimeSpan timestamp,
        IReadOnlyList<ClientRect>? readRegions = null, ReadOnlyMemory<byte> luma = default)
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

        if (!luma.IsEmpty && luma.Length < (long)width * height)
        {
            throw new ArgumentException("The brightness needs a byte for every pixel.", nameof(luma));
        }

        Width = width;
        Height = height;
        Stride = stride;
        Pixels = pixels;
        Timestamp = timestamp;
        ReadRegions = readRegions;
        Luma = luma;
    }

    /// <summary>
    /// Only for a frame of a video: how bright each pixel is (0 to 255), row by row without gaps. A video keeps colour at half
    /// the resolution, which smears the colour of small text in <see cref="Pixels"/>, but brightness at the full one. Empty
    /// for a frame of the screen.
    /// </summary>
    public ReadOnlyMemory<byte> Luma { get; }

    /// <summary>True for a frame of a video, whose small text has to be read by <see cref="Luma"/>.</summary>
    public bool IsVideo => !Luma.IsEmpty;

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

    /// <summary>
    /// The only rectangles of this frame that were read from the screen, or null when the whole frame was. Pixels
    /// outside them are not valid. The size, stride and coordinates are those of the whole client area either way.
    /// </summary>
    public IReadOnlyList<ClientRect>? ReadRegions { get; }

    /// <summary>
    /// True if the frame holds valid pixels for what was asked of the source: it was read whole, or read for exactly
    /// the <paramref name="requested"/> list (the same instance). A frame read for an older list is not.
    /// </summary>
    public bool IsReadFor(IReadOnlyList<ClientRect>? requested) =>
        ReadRegions is null || ReferenceEquals(ReadRegions, requested);
}
