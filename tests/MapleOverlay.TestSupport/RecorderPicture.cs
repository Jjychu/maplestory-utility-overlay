namespace MapleOverlay.TestSupport;

/// <summary>
/// What a recorder makes of the game when it enlarges it: light is blended, not the levels that stand for it, and the picture
/// can start and end at a part of a pixel, with black around it.
/// </summary>
public static class RecorderPicture
{
    /// <summary>How the maintainer's recording has it, as measured: the scale and where the picture starts, across and down.</summary>
    public const double Across = 1.8733, Left = 0.55, Down = 1.8741, Top = 0;

    /// <param name="bgra">The game's own picture.</param>
    public static byte[] Enlarge(byte[] bgra, int width, int height, int videoWidth, int videoHeight)
    {
        var lights = Enumerable.Range(0, 256).Select(level => level / 255.0 is var v && v <= 0.04045 ? v / 12.92 : Math.Pow((v + 0.055) / 1.055, 2.4)).ToArray();
        var levels = Enumerable.Range(0, 4097).Select(step =>
            (byte)Math.Round(255 * (step / 4096.0 is var v && v <= 0.0031308 ? v * 12.92 : (1.055 * Math.Pow(v, 1 / 2.4)) - 0.055))).ToArray();
        var columns = Enumerable.Range(0, videoWidth).Select(x => At(x, Across, Left, width)).ToArray();
        var video = new byte[videoWidth * videoHeight * 4];
        for (var y = 0; y < videoHeight; y++)
        {
            var (top, bottom, down) = At(y, Down, Top, height);
            for (var x = 0; x < videoWidth; x++)
            {
                var (left, right, across) = columns[x];
                for (var channel = 0; channel < 3; channel++)
                {
                    double Light(int row, int column) =>
                        row < 0 || row >= height || column < 0 || column >= width ? 0 : lights[bgra[(((row * width) + column) * 4) + channel]];
                    var light = (((Light(top, left) * (1 - across)) + (Light(top, right) * across)) * (1 - down))
                        + (((Light(bottom, left) * (1 - across)) + (Light(bottom, right) * across)) * down);
                    video[(((y * videoWidth) + x) * 4) + channel] = levels[(int)Math.Round(light * 4096)];
                }
                video[(((y * videoWidth) + x) * 4) + 3] = 255;
            }
        }
        return video;

        // The two drawn pixels a pixel of the video lies between, and how much of the second is in it.
        static (int First, int Second, double Share) At(int pixel, double scale, double start, int drawn)
        {
            var at = ((pixel + 0.5 - start) / scale) - 0.5;
            var first = (int)Math.Floor(at);
            return (first, first + 1, at - first);
        }
    }
}
