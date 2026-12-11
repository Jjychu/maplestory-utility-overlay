using MapleOverlay.Core.Detection;
using StbImageSharp;
using StbImageWriteSharp;

namespace MapleOverlay.Calibration;

/// <summary>
/// An image held in memory as tightly packed 32-bit BGRA pixels (the same layout as
/// <see cref="CapturedFrame"/>), with PNG load/save and cropping. Used for icon templates and for the
/// screenshots they are cropped from.
/// </summary>
public sealed class TemplateImage
{
    public const int BytesPerPixel = 4;

    private readonly byte[] _bgra;

    /// <param name="bgra">Pixels row by row from the top-left; length must be width * height * 4. Not copied.</param>
    public TemplateImage(int width, int height, byte[] bgra)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(width);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(height);
        ArgumentNullException.ThrowIfNull(bgra);
        if (bgra.Length != (long)width * height * BytesPerPixel)
        {
            throw new ArgumentException("Pixel buffer must be exactly width * height * 4 bytes.", nameof(bgra));
        }
        Width = width;
        Height = height;
        _bgra = bgra;
    }

    public int Width { get; }

    public int Height { get; }

    public PixelSize Size => new(Width, Height);

    /// <summary>BGRA pixels, row by row from the top-left; the stride is <c>Width * 4</c>.</summary>
    public ReadOnlyMemory<byte> Pixels => _bgra;

    /// <summary>Copies the pixels inside <paramref name="rect"/> into a new image.</summary>
    public TemplateImage Crop(PixelRect rect)
    {
        if (!rect.FitsInside(Size))
        {
            throw new ArgumentOutOfRangeException(nameof(rect), rect, $"Crop rectangle must lie inside the {Size} image.");
        }
        return new TemplateImage(rect.Width, rect.Height, CopyRect(_bgra, Width * BytesPerPixel, rect));
    }

    /// <summary>Copies the pixels of <paramref name="frame"/> inside <paramref name="rect"/> into a new image.</summary>
    public static TemplateImage FromFrame(CapturedFrame frame, PixelRect rect)
    {
        ArgumentNullException.ThrowIfNull(frame);
        if (!rect.FitsInside(new PixelSize(frame.Width, frame.Height)))
        {
            throw new ArgumentOutOfRangeException(nameof(rect), rect, $"Crop rectangle must lie inside the {frame.Width}x{frame.Height} frame.");
        }
        return new TemplateImage(rect.Width, rect.Height, CopyRect(frame.Pixels.Span, frame.Stride, rect));
    }

    /// <summary>True if both images have the same size and identical pixels.</summary>
    public bool PixelsEqual(TemplateImage other)
    {
        ArgumentNullException.ThrowIfNull(other);
        return Width == other.Width && Height == other.Height && _bgra.AsSpan().SequenceEqual(other._bgra);
    }

    public static TemplateImage LoadPng(string path)
    {
        using var stream = File.OpenRead(path);
        return LoadPng(stream);
    }

    public static TemplateImage LoadPng(Stream stream)
    {
        ArgumentNullException.ThrowIfNull(stream);
        var result = ImageResult.FromStream(stream, StbImageSharp.ColorComponents.RedGreenBlueAlpha);
        var pixels = result.Data;
        SwapRedBlue(pixels);
        return new TemplateImage(result.Width, result.Height, pixels);
    }

    public void SavePng(string path)
    {
        using var stream = File.Create(path);
        SavePng(stream);
    }

    public void SavePng(Stream stream)
    {
        ArgumentNullException.ThrowIfNull(stream);
        var rgba = (byte[])_bgra.Clone();
        SwapRedBlue(rgba);
        new ImageWriter().WritePng(rgba, Width, Height, StbImageWriteSharp.ColorComponents.RedGreenBlueAlpha, stream);
    }

    private static byte[] CopyRect(ReadOnlySpan<byte> source, int sourceStride, PixelRect rect)
    {
        var rowBytes = rect.Width * BytesPerPixel;
        var result = new byte[rowBytes * rect.Height];
        for (var row = 0; row < rect.Height; row++)
        {
            source.Slice((rect.Y + row) * sourceStride + rect.X * BytesPerPixel, rowBytes)
                .CopyTo(result.AsSpan(row * rowBytes, rowBytes));
        }
        return result;
    }

    // RGBA <-> BGRA: the same swap both ways.
    private static void SwapRedBlue(byte[] pixels)
    {
        for (var i = 0; i < pixels.Length; i += BytesPerPixel)
        {
            (pixels[i], pixels[i + 2]) = (pixels[i + 2], pixels[i]);
        }
    }
}
