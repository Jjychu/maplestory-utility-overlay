using MapleOverlay.Vision.BuffBar;

namespace MapleOverlay.Vision.Tests.BuffBar;

/// <summary>
/// <see cref="GrayImage"/> takes shortcuts for speed (vectors, four rows at a time, no tables where few windows are
/// looked at). Match scores must not move, so each is compared with the plain sum, exactly.
/// </summary>
public class GrayImageTests
{
    private const int FrameWidth = 301;
    private const int FrameHeight = 97;

    private static byte[] Frame(byte? fill = null)
    {
        var bgra = new byte[FrameWidth * FrameHeight * 4];
        new Random(7).NextBytes(bgra);
        if (fill is { } value)
        {
            Array.Fill(bgra, value);
        }
        return bgra;
    }

    [Theory]
    [InlineData(1)]
    [InlineData(7)]
    [InlineData(8)]
    [InlineData(9)]
    [InlineData(290)]
    public void Grey_conversion_is_the_same_at_every_width(int width)
    {
        var bgra = Frame();
        var gray = new float[width * 5];

        GrayImage.ToGray(bgra, FrameWidth * 4, 3, 2, width, 5, gray);

        for (var y = 0; y < 5; y++)
        {
            for (var x = 0; x < width; x++)
            {
                var i = ((2 + y) * FrameWidth + 3 + x) * 4;
                Assert.Equal((29 * bgra[i] + 150 * bgra[i + 1] + 77 * bgra[i + 2] + 128) >> 8, gray[y * width + x]);
            }
        }
    }

    [Theory]
    [InlineData(64, 64, null)]
    [InlineData(13, 9, null)]
    [InlineData(270, 70, null)]
    [InlineData(256, 96, (byte)255)]
    public void Window_sums_are_the_same_with_and_without_the_tables(int width, int height, byte? fill)
    {
        var image = new GrayImage(290, 97);
        image.LoadFrom(Frame(fill), FrameWidth * 4, new BuffSearchRegion(5, 0, 290, 97));
        (int X, int Y)[] places = [(0, 0), (1, 0), (290 - width, 97 - height)];
        var added = places.Select(p => image.WindowSums(p.X, p.Y, width, height)).ToArray();

        image.BuildIntegrals();

        for (var i = 0; i < places.Length; i++)
        {
            var (x, y) = places[i];
            Assert.Equal(Plain(image, x, y, width, height), added[i]);
            Assert.Equal(added[i], image.WindowSums(x, y, width, height));
        }
    }

    [Theory]
    [InlineData(2, 64)]
    [InlineData(2, 67)]
    [InlineData(5, 30)]
    public void Shrunk_images_hold_the_block_averages_and_their_sums(int factor, int height)
    {
        var full = new GrayImage(290, height);
        full.LoadFrom(Frame(), FrameWidth * 4, new BuffSearchRegion(0, 0, 290, height));
        var small = new GrayImage(290 / factor, height / factor);

        small.DownsampleFrom(full, factor);

        for (var y = 0; y < small.Height; y++)
        {
            for (var x = 0; x < small.Width; x++)
            {
                var sum = 0f;
                for (var dy = 0; dy < factor; dy++)
                {
                    for (var dx = 0; dx < factor; dx++)
                    {
                        sum += full.Pixels[(y * factor + dy) * full.Width + x * factor + dx];
                    }
                }
                Assert.Equal(sum * (1f / (factor * factor)), small.Pixels[y * small.Width + x]);
            }
        }
        // Every window that starts in the corner: covers the rows summed four at a time and those left over.
        for (var h = 1; h <= small.Height; h++)
        {
            var expected = Plain(small, 0, 0, small.Width, h);
            var actual = small.WindowSums(0, 0, small.Width, h);
            Assert.Equal(expected.Sum, actual.Sum, 1e-6 * expected.Sum);
            Assert.Equal(expected.SumSquares, actual.SumSquares, 1e-6 * expected.SumSquares);
        }
    }

    private static (double Sum, double SumSquares) Plain(GrayImage image, int x, int y, int width, int height)
    {
        double sum = 0, sumSquares = 0;
        for (var row = y; row < y + height; row++)
        {
            for (var column = x; column < x + width; column++)
            {
                double v = image.Pixels[row * image.Width + column];
                sum += v;
                sumSquares += v * v;
            }
        }
        return (sum, sumSquares);
    }
}
