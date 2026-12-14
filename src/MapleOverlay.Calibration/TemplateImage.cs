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

    /// <summary>
    /// A copy scaled to <paramref name="width"/> x <paramref name="height"/> in plain managed code: area averaging on an axis
    /// that shrinks (every source pixel counts, so no aliasing) and bilinear interpolation on an axis that grows.
    /// Returns an unscaled copy when the size is already right.
    /// </summary>
    public TemplateImage Resize(int width, int height)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(width);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(height);
        if (width == Width && height == Height)
        {
            return new TemplateImage(Width, Height, (byte[])_bgra.Clone());
        }

        var xWeights = AxisWeights(Width, width);
        var yWeights = AxisWeights(Height, height);

        // Horizontal pass into floats, then vertical pass.
        var horizontal = new float[width * Height * BytesPerPixel];
        for (var y = 0; y < Height; y++)
        {
            for (var x = 0; x < width; x++)
            {
                foreach (var (src, weight) in xWeights[x])
                {
                    var s = (y * Width + src) * BytesPerPixel;
                    var d = (y * width + x) * BytesPerPixel;
                    for (var c = 0; c < BytesPerPixel; c++)
                    {
                        horizontal[d + c] += _bgra[s + c] * weight;
                    }
                }
            }
        }
        var result = new byte[width * height * BytesPerPixel];
        var acc = new float[BytesPerPixel];
        for (var y = 0; y < height; y++)
        {
            for (var x = 0; x < width; x++)
            {
                Array.Clear(acc);
                foreach (var (src, weight) in yWeights[y])
                {
                    var s = (src * width + x) * BytesPerPixel;
                    for (var c = 0; c < BytesPerPixel; c++)
                    {
                        acc[c] += horizontal[s + c] * weight;
                    }
                }
                var d = (y * width + x) * BytesPerPixel;
                for (var c = 0; c < BytesPerPixel; c++)
                {
                    result[d + c] = (byte)Math.Clamp((int)MathF.Round(acc[c]), 0, 255);
                }
            }
        }
        return new TemplateImage(width, height, result);
    }

    // For each destination index, the source indices and weights (summing to 1) that make it up.
    private static (int Source, float Weight)[][] AxisWeights(int sourceLength, int destLength)
    {
        var result = new (int, float)[destLength][];
        var scale = (double)sourceLength / destLength; // source pixels per destination pixel
        for (var i = 0; i < destLength; i++)
        {
            if (scale > 1)
            {
                // Area: the destination pixel covers [i*scale, (i+1)*scale) of the source.
                var start = i * scale;
                var end = Math.Min((i + 1) * scale, sourceLength);
                var list = new List<(int, float)>();
                for (var s = (int)Math.Floor(start); s < end && s < sourceLength; s++)
                {
                    var overlap = Math.Min(end, s + 1) - Math.Max(start, s);
                    if (overlap > 1e-9)
                    {
                        list.Add((s, (float)(overlap / scale)));
                    }
                }
                result[i] = [.. list];
            }
            else
            {
                // Bilinear between the two nearest source pixel centres.
                var centre = Math.Clamp((i + 0.5) * scale - 0.5, 0, sourceLength - 1);
                var lo = (int)Math.Floor(centre);
                var hi = Math.Min(lo + 1, sourceLength - 1);
                var frac = (float)(centre - lo);
                result[i] = lo == hi ? [(lo, 1f)] : [(lo, 1f - frac), (hi, frac)];
            }
        }
        return result;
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

    /// <summary>
    /// Writes <paramref name="rect"/> of <paramref name="frame"/> over this image's pixels. Only for the recorder's own
    /// buffers that nothing else holds any more.
    /// </summary>
    internal void Overwrite(CapturedFrame frame, PixelRect rect)
    {
        if (rect.Size != Size || !rect.FitsInside(new PixelSize(frame.Width, frame.Height)))
        {
            throw new ArgumentOutOfRangeException(nameof(rect), rect, $"Must be {Size} and inside the {frame.Width}x{frame.Height} frame.");
        }
        var source = frame.Pixels.Span;
        var rowBytes = rect.Width * BytesPerPixel;
        for (var y = 0; y < rect.Height; y++)
        {
            source.Slice((rect.Y + y) * frame.Stride + rect.X * BytesPerPixel, rowBytes).CopyTo(_bgra.AsSpan(y * rowBytes, rowBytes));
        }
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
