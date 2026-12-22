using System.Numerics;
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;

namespace MapleOverlay.Vision.BuffBar;

/// <summary>
/// A reusable grayscale buffer with integral images (sum and sum of squares), so the mean and variance
/// of any window cost four lookups. Allocated once per region and refilled every frame. A buffer filled from a
/// frame builds them only when asked (<see cref="BuildIntegrals"/>): where few windows are looked at, adding those
/// up one by one is far cheaper than the tables.
/// </summary>
internal sealed class GrayImage
{
    public GrayImage(int width, int height)
    {
        Width = width;
        Height = height;
        Pixels = new float[width * height];
        _integrals = new Vector128<double>[(width + 1) * (height + 1)];
    }

    public int Width { get; }

    public int Height { get; }

    public float[] Pixels { get; }

    /// <summary>
    /// For every corner (x, y), the sum (lane 0) and sum of squares (lane 1) of the pixels above and left of it, kept
    /// side by side so both are added in one vector operation.
    /// </summary>
    private readonly Vector128<double>[] _integrals;

    private bool _hasIntegrals;

    /// <summary>Rec. 601 luma in integer math: (29 B + 150 G + 77 R) / 256.</summary>
    public static void ToGray(ReadOnlySpan<byte> bgra, int stride, int x0, int y0, int width, int height, Span<float> dest)
    {
        for (var y = 0; y < height; y++)
        {
            var row = bgra.Slice((y0 + y) * stride + x0 * 4, width * 4);
            var outRow = dest.Slice(y * width, width);
            var x = 0;
            if (Vector.IsHardwareAccelerated && BitConverter.IsLittleEndian)
            {
                // The same integer sum, a vector of pixels at a time: each BGRA pixel is one uint, blue lowest.
                var pixels = MemoryMarshal.Cast<byte, uint>(row);
                var low = new Vector<uint>(0xFF);
                for (; x <= width - Vector<uint>.Count; x += Vector<uint>.Count)
                {
                    var pixel = new Vector<uint>(pixels[x..]);
                    var luma = (pixel & low) * 29u
                        + (Vector.ShiftRightLogical(pixel, 8) & low) * 150u
                        + (Vector.ShiftRightLogical(pixel, 16) & low) * 77u
                        + new Vector<uint>(128);
                    Vector.ConvertToSingle(Vector.AsVectorInt32(Vector.ShiftRightLogical(luma, 8))).CopyTo(outRow[x..]);
                }
            }
            for (; x < width; x++)
            {
                var i = x * 4;
                outRow[x] = (29 * row[i] + 150 * row[i + 1] + 77 * row[i + 2] + 128) >> 8;
            }
        }
    }

    /// <summary>
    /// Fills this image with the grayscale pixels of <paramref name="region"/> of a BGRA frame. The pixels are whole
    /// numbers, so window sums come out exactly the same with and without <see cref="BuildIntegrals"/>.
    /// </summary>
    public void LoadFrom(ReadOnlySpan<byte> bgra, int stride, BuffSearchRegion region)
    {
        ToGray(bgra, stride, region.X, region.Y, Width, Height, Pixels);
        _hasIntegrals = false;
    }

    /// <summary>Fills this image with <paramref name="source"/> shrunk by <paramref name="factor"/> (box average; leftover edge pixels dropped).</summary>
    public void DownsampleFrom(GrayImage source, int factor)
    {
        Downsample(source.Pixels, source.Width, factor, Pixels, Width, Height);
        _hasIntegrals = false;
        BuildIntegrals(); // averages aren't whole numbers: every window comes from the tables
    }

    public static void Downsample(ReadOnlySpan<float> source, int sourceWidth, int factor, Span<float> dest, int width, int height)
    {
        var scale = 1f / (factor * factor);
        for (var y = 0; y < height; y++)
        {
            if (factor == 2)
            {
                // The shrink large icons (1440p) use on every search; written out, added in the same order as below.
                var top = source.Slice(2 * y * sourceWidth, 2 * width);
                var bottom = source.Slice((2 * y + 1) * sourceWidth, 2 * width);
                var into = dest.Slice(y * width, width);
                for (var x = 0; x < into.Length; x++)
                {
                    into[x] = (top[2 * x] + top[2 * x + 1] + bottom[2 * x] + bottom[2 * x + 1]) * scale;
                }
                continue;
            }

            for (var x = 0; x < width; x++)
            {
                var sum = 0f;
                for (var dy = 0; dy < factor; dy++)
                {
                    var row = source.Slice((y * factor + dy) * sourceWidth + x * factor, factor);
                    for (var dx = 0; dx < factor; dx++)
                    {
                        sum += row[dx];
                    }
                }
                dest[y * width + x] = sum * scale;
            }
        }
    }

    /// <summary>Sum and sum of squares of the pixels in the window at (x, y).</summary>
    public (double Sum, double SumSquares) WindowSums(int x, int y, int width, int height)
    {
        if (!_hasIntegrals)
        {
            return AddUp(x, y, width, height);
        }
        var stride = Width + 1;
        var a = y * stride + x;
        var b = a + width;
        var c = (y + height) * stride + x;
        var d = c + width;
        var window = _integrals[d] - _integrals[b] - _integrals[c] + _integrals[a];
        return (window.GetElement(0), window.GetElement(1));
    }

    /// <summary>Window sums straight from whole-number pixels, exact like the tables.</summary>
    private (double Sum, double SumSquares) AddUp(int x, int y, int width, int height)
    {
        double sum = 0, sumSquares = 0;
        for (var row = 0; row < height; row++)
        {
            var pixels = Pixels.AsSpan((y + row) * Width + x, width);
            var i = 0;

            // A row this short adds up exactly in floats (256 squares of 255 stay below 2^24).
            if (Vector.IsHardwareAccelerated && width <= 256)
            {
                Vector<float> values = default, squares = default;
                for (; i <= width - Vector<float>.Count; i += Vector<float>.Count)
                {
                    var v = new Vector<float>(pixels[i..]);
                    values += v;
                    squares += v * v;
                }
                sum += Vector.Sum(values);
                sumSquares += Vector.Sum(squares);
            }
            for (; i < pixels.Length; i++)
            {
                double v = pixels[i];
                sum += v;
                sumSquares += v * v;
            }
        }
        return (sum, sumSquares);
    }

    /// <summary>
    /// Builds the tables, if they aren't built for the pixels held, before many windows are looked at.
    /// Four rows at a time: each row's running sum waits for its own last addition, so four run side by side in about
    /// the time of one. Every corner gets the same additions in the same order as one row at a time.
    /// </summary>
    public void BuildIntegrals()
    {
        if (_hasIntegrals)
        {
            return;
        }
        _hasIntegrals = true;
        var stride = Width + 1;
        var y = 0;
        for (; y + 4 <= Height; y += 4)
        {
            var pixels0 = Pixels.AsSpan(y * Width, Width);
            var pixels1 = Pixels.AsSpan((y + 1) * Width, Width);
            var pixels2 = Pixels.AsSpan((y + 2) * Width, Width);
            var pixels3 = Pixels.AsSpan((y + 3) * Width, Width);
            var above = _integrals.AsSpan(y * stride + 1, Width);
            var below0 = _integrals.AsSpan((y + 1) * stride + 1, Width);
            var below1 = _integrals.AsSpan((y + 2) * stride + 1, Width);
            var below2 = _integrals.AsSpan((y + 3) * stride + 1, Width);
            var below3 = _integrals.AsSpan((y + 4) * stride + 1, Width);
            Vector128<double> row0 = default, row1 = default, row2 = default, row3 = default;
            for (var x = 0; x < above.Length; x++)
            {
                row0 += Squared(pixels0[x]);
                row1 += Squared(pixels1[x]);
                row2 += Squared(pixels2[x]);
                row3 += Squared(pixels3[x]);
                var corner = above[x] + row0;
                below0[x] = corner;
                corner += row1;
                below1[x] = corner;
                corner += row2;
                below2[x] = corner;
                below3[x] = corner + row3;
            }
        }
        for (; y < Height; y++)
        {
            var pixels = Pixels.AsSpan(y * Width, Width);
            var above = _integrals.AsSpan(y * stride + 1, Width);
            var below = _integrals.AsSpan((y + 1) * stride + 1, Width);
            Vector128<double> row = default;
            for (var x = 0; x < above.Length; x++)
            {
                row += Squared(pixels[x]);
                below[x] = above[x] + row;
            }
        }
    }

    /// <summary>A pixel's value and its square.</summary>
    private static Vector128<double> Squared(double value) => Vector128.Create(value, value * value);
}
