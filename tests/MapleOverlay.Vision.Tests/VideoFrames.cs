using MapleOverlay.Core.Detection;

namespace MapleOverlay.Vision.Tests;

/// <summary>
/// What a video of the game makes of a frame: the brightness of every pixel but only one colour for each block of 2 x 2,
/// both a little off, as compression leaves them. The same input always gives the same frame.
/// </summary>
internal static class VideoFrames
{
    /// <param name="frame">The frame as the game drew it.</param>
    /// <param name="noise">How far off the brightness is (standard deviation, in levels of 255); the colours are 0.6 of it.</param>
    /// <param name="bt601">The older rule for making brightness out of colours, which some recorders use at any size.</param>
    public static CapturedFrame Of(CapturedFrame frame, double noise = 0, bool bt601 = false)
    {
        var (kr, kb) = bt601 ? (0.299, 0.114) : (0.2126, 0.0722);
        var kg = 1 - kr - kb;
        var random = new Random(1);
        double Off(double by) => by * Math.Sqrt(-2 * Math.Log(1 - random.NextDouble())) * Math.Cos(2 * Math.PI * random.NextDouble());

        var (width, height) = (frame.Width, frame.Height);
        var source = frame.Pixels.Span;
        var (across, down) = ((width + 1) / 2, (height + 1) / 2);
        var luma = new byte[width * height];
        var blue = new double[across * down];
        var red = new double[across * down];
        var count = new int[across * down];
        for (var y = 0; y < height; y++)
        {
            for (var x = 0; x < width; x++)
            {
                var i = (y * frame.Stride) + (x * 4);
                var level = (kr * source[i + 2]) + (kg * source[i + 1]) + (kb * source[i]);
                var block = (y / 2 * across) + (x / 2);
                blue[block] += source[i] - level;
                red[block] += source[i + 2] - level;
                count[block]++;
                luma[(y * width) + x] = Level(level + (noise > 0 ? Off(noise) : 0));
            }
        }
        for (var block = 0; block < count.Length; block++)
        {
            blue[block] = (blue[block] / count[block]) + (noise > 0 ? Off(noise * 0.6 * 1.8) : 0);
            red[block] = (red[block] / count[block]) + (noise > 0 ? Off(noise * 0.6 * 1.6) : 0);
        }
        var pixels = new byte[width * height * 4];
        for (var y = 0; y < height; y++)
        {
            for (var x = 0; x < width; x++)
            {
                var i = ((y * width) + x) * 4;
                var level = luma[(y * width) + x];
                var block = (y / 2 * across) + (x / 2);
                pixels[i] = Level(level + blue[block]);
                pixels[i + 1] = Level(level - (((kb * blue[block]) + (kr * red[block])) / kg));
                pixels[i + 2] = Level(level + red[block]);
                pixels[i + 3] = 255;
            }
        }
        return new CapturedFrame(width, height, width * 4, pixels, frame.Timestamp, frame.ReadRegions, luma);
    }

    private static byte Level(double value) => (byte)Math.Clamp(value + 0.5, 0, 255);
}
