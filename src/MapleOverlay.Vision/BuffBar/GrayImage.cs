namespace MapleOverlay.Vision.BuffBar;

/// <summary>
/// A reusable grayscale buffer with integral images (sum and sum of squares), so the mean and variance
/// of any window cost four lookups. Allocated once per region and refilled every frame.
/// </summary>
internal sealed class GrayImage
{
    public GrayImage(int width, int height)
    {
        Width = width;
        Height = height;
        Pixels = new float[width * height];
        Sum = new double[(width + 1) * (height + 1)];
        SumSquares = new double[(width + 1) * (height + 1)];
    }

    public int Width { get; }

    public int Height { get; }

    public float[] Pixels { get; }

    private double[] Sum { get; }

    private double[] SumSquares { get; }

    /// <summary>Rec. 601 luma in integer math: (29 B + 150 G + 77 R) / 256.</summary>
    public static void ToGray(ReadOnlySpan<byte> bgra, int stride, int x0, int y0, int width, int height, Span<float> dest)
    {
        for (var y = 0; y < height; y++)
        {
            var row = bgra.Slice((y0 + y) * stride + x0 * 4, width * 4);
            var outRow = dest.Slice(y * width, width);
            for (var x = 0; x < width; x++)
            {
                var i = x * 4;
                outRow[x] = (29 * row[i] + 150 * row[i + 1] + 77 * row[i + 2] + 128) >> 8;
            }
        }
    }

    /// <summary>Fills this image with the grayscale pixels of <paramref name="region"/> of a BGRA frame.</summary>
    public void LoadFrom(ReadOnlySpan<byte> bgra, int stride, BuffSearchRegion region)
    {
        ToGray(bgra, stride, region.X, region.Y, Width, Height, Pixels);
        BuildIntegrals();
    }

    /// <summary>Fills this image with <paramref name="source"/> shrunk by <paramref name="factor"/> (box average; leftover edge pixels dropped).</summary>
    public void DownsampleFrom(GrayImage source, int factor)
    {
        Downsample(source.Pixels, source.Width, factor, Pixels, Width, Height);
        BuildIntegrals();
    }

    public static void Downsample(ReadOnlySpan<float> source, int sourceWidth, int factor, Span<float> dest, int width, int height)
    {
        var scale = 1f / (factor * factor);
        for (var y = 0; y < height; y++)
        {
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
        var stride = Width + 1;
        var a = y * stride + x;
        var b = a + width;
        var c = (y + height) * stride + x;
        var d = c + width;
        return (Sum[d] - Sum[b] - Sum[c] + Sum[a], SumSquares[d] - SumSquares[b] - SumSquares[c] + SumSquares[a]);
    }

    private void BuildIntegrals()
    {
        var stride = Width + 1;
        for (var y = 0; y < Height; y++)
        {
            double rowSum = 0, rowSquares = 0;
            var src = y * Width;
            var above = y * stride + 1;
            var dst = (y + 1) * stride + 1;
            for (var x = 0; x < Width; x++)
            {
                double v = Pixels[src + x];
                rowSum += v;
                rowSquares += v * v;
                Sum[dst + x] = Sum[above + x] + rowSum;
                SumSquares[dst + x] = SumSquares[above + x] + rowSquares;
            }
        }
    }
}
