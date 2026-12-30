using MapleOverlay.Vision.BuffBar;
using MapleOverlay.Vision.Tests.Quickslot;

namespace MapleOverlay.Vision.Tests.BuffBar;

/// <summary>
/// The countdown reader on the golden screenshots, at every UI scale they cover: 1x (720p, 1024x768,
/// 1080p Ideal), 1.41x and 1.88x (Default at 1080p and 1440p), 1.56x (1920x1200) and 2x (1440p Ideal).
/// Expected values are what the screenshot shows, in seconds; 0 means no countdown on that icon.
/// </summary>
public class CountdownReaderTests
{
    private const int None = 0;

    /// <summary>Screenshot number, icon size, top of a row of icons, then each icon's left edge and value.</summary>
    public static TheoryData<string, int, int, int[]> Rows => new()
    {
        // 720p.
        { "01", 32, 3, [1162, 214, 1194, 214, 1226, 270] },
        { "02", 32, 3, [1162, 76, 1194, 74, 1226, 28] },
        { "03", 32, 40, [1034, 9, 1066, 559, 1098, None, 1130, 29, 1162, 111, 1194, 109, 1226, 63] },
        { "03", 32, 77, [842, None, 874, 28, 906, None, 1098, None, 1226, None] },
        { "03", 32, 109, [1194, 9, 1226, 19] },
        { "03", 32, 146, [842, 463, 874, None, 906, None] },
        { "03", 32, 593, [713, None] }, // Fatal ("DAM"), the only yellow-lettered icon without a countdown.
        { "04", 32, 3, [1162, 72, 1194, 69, 1226, 24] },
        { "05", 32, 3, [1162, 71, 1194, 69, 1226, 23] },
        { "06", 32, 3, [1162, 71, 1194, 69, 1226, 23] },
        { "07", 32, 3, [1162, 71, 1194, 68, 1226, 22] },
        { "10", 32, 3, [1130, 279, 1162, 121, 1194, 117, 1226, 78] },
        { "11", 32, 3, [1130, 259, 1162, 255, 1194, 217, 1226, 150] },
        { "16", 32, 3, [1130, 184, 1162, 184, 1194, 184, 1226, 24] },
        { "17", 32, 3, [1130, 246, 1162, 246, 1194, 246, 1226, 36] },

        // 720p with the all-seconds setting. This one went through lossy compression before it reached the
        // repo, so its yellow is washed out to about half strength.
        { "29", 32, 3, [1066, 26] },
        { "29", 32, 562, [714, None, 746, None] },
        { "29", 32, 594, [714, 7, 746, 116] },

        // Other sizes with 1x icons.
        { "18", 32, 3, [874, 150, 906, 150, 938, 150, 970, 99] },
        { "19", 32, 3, [874, 174, 906, 9, 938, 9, 970, 9] },
        { "23", 32, 3, [1770, 265, 1802, 48, 1834, 48, 1866, 48] },
        { "24", 32, 3, [1770, 259, 1802, 259, 1834, 259, 1866, 157] },

        // Fractional scales, where the game blurs the digits.
        { "20", 45, 4, [1710, 290, 1755, 74, 1800, 74, 1845, 74] },
        { "21", 45, 4, [1710, 247, 1755, 247, 1800, 247, 1845, 196] },
        { "22", 45, 4, [1710, 301, 1755, 136, 1800, 136, 1845, 136] },
        { "25", 50, 5, [1685, 177, 1735, 177, 1785, 177, 1835, 126] },
        { "26", 60, 6, [2279, 222, 2339, 222, 2399, 222, 2459, 171] },
        { "27", 60, 6, [2279, 205, 2339, 205, 2399, 204, 2459, 153] },
        { "27", 60, 75, [2339, 12] },
        { "28", 60, 6, [2279, 193, 2339, 28, 2399, 28, 2459, 28] },

        // 1440p, Ideal (2x).
        { "08", 64, 6, [2260, 266, 2324, 359, 2388, 31, 2452, 29] },
        { "08", 64, 80, [2068, None, 2132, None, 2196, None, 2260, 28, 2324, None] },
        { "08", 64, 1186, [1426, 26, 1490, None] }, // Buff favorites.
        { "09", 64, 80, [1940, None, 2004, None, 2068, 28, 2132, None, 2196, 553, 2260, 255, 2324, 251, 2388, 212, 2452, 304] },
        { "09", 64, 154, [1748, None, 1940, 11, 2004, 29, 2068, 8, 2132, 18, 2196, None] },
        { "12", 64, 6, [2260, 240, 2324, 82, 2388, 78, 2452, 39] },
        { "13", 64, 6, [2260, 230, 2324, 72, 2388, 68, 2452, 29] },
        { "14", 64, 6, [2260, 368, 2324, 102, 2388, 98, 2452, 59] },
        { "15", 64, 6, [2260, 269, 2324, 310, 2388, 44, 2452, 40] },
    };

    [Theory]
    [MemberData(nameof(Rows))]
    public void Reads_every_countdown_in_a_screenshot_row(string screenshot, int size, int y, int[] icons)
    {
        var frame = GoldenFrames.Load(ScreenshotName(screenshot));
        var expected = new List<(int X, int Seconds)>();
        var actual = new List<(int X, int Seconds)>();
        for (var i = 0; i < icons.Length; i += 2)
        {
            var read = new CountdownReader().Read(frame.Pixels.Span, frame.Stride, frame.Width, frame.Height, icons[i], y, size);
            expected.Add((icons[i], icons[i + 1]));
            actual.Add((icons[i], (int)(read?.TotalSeconds ?? None)));
        }

        Assert.Equal(expected, actual);
    }

    // A misread is worse than none: a cooldown that seems to go up counts as a use.
    [Theory]
    [InlineData(4, false)]
    [InlineData(4, true)]
    public void Reads_the_countdowns_on_a_video_and_none_wrong(double noise, bool bt601)
    {
        var (read, missed, wrong) = (0, new List<string>(), new List<string>());
        foreach (var row in Rows)
        {
            var (screenshot, size, y, icons) = ((string)row[0], (int)row[1], (int)row[2], (int[])row[3]);
            if (size % CountdownGlyphs.BaseIconSize != 0)
            {
                continue; // Battle Analysis isn't read at such a UI size either
            }
            var frame = VideoFrames.Of(GoldenFrames.Load(ScreenshotName(screenshot)), noise, bt601);
            for (var i = 0; i < icons.Length; i += 2)
            {
                var seconds = (int)(new CountdownReader().Read(
                    frame.Pixels.Span, frame.Stride, frame.Width, frame.Height, icons[i], y, size, luma: frame.Luma.Span)?.TotalSeconds ?? None);
                if (seconds == icons[i + 1])
                {
                    read += seconds == None ? 0 : 1;
                }
                else
                {
                    (seconds == None ? missed : wrong).Add($"{screenshot} x {icons[i]} y {y}: {seconds} for {icons[i + 1]}");
                }
            }
        }

        Assert.Empty(wrong);
        Assert.InRange(missed.Count, 0, 4); // some of more than four minutes
        Assert.InRange(read, 85, int.MaxValue);
    }

    [Theory]
    [InlineData(-1, -2)]
    [InlineData(1, -2)]
    [InlineData(-1, 2)]
    [InlineData(1, 2)]
    public void A_box_a_couple_of_pixels_off_still_reads(int dx, int dy)
    {
        var frame = GoldenFrames.Load(ScreenshotName("03"));

        var read = new CountdownReader().Read(
            frame.Pixels.Span, frame.Stride, frame.Width, frame.Height, 1162 + dx, 40 + dy, 32);

        Assert.Equal(TimeSpan.FromSeconds(111), read);
    }

    /// <summary>
    /// From a scale of 1.75 the digits are searched for on the number's area shrunk to 1x; as at 720p, the box may still
    /// be a 1x pixel off the icon sideways and two up or down.
    /// </summary>
    [Theory]
    [InlineData("08", 64, 2260, 6, 266, 4)]
    [InlineData("08", 64, 2452, 6, 29, 4)]
    [InlineData("26", 60, 2279, 6, 222, 3)]
    [InlineData("28", 60, 2339, 6, 28, 3)]
    public void A_box_a_couple_of_1x_pixels_off_still_reads_at_1440p(string screenshot, int size, int x, int y, int seconds, int off)
    {
        var frame = GoldenFrames.Load(ScreenshotName(screenshot));
        var reads = new List<int>();
        for (var dy = -off; dy <= off; dy++)
        {
            for (var dx = -off / 2; dx <= off / 2; dx++)
            {
                var read = new CountdownReader().Read(frame.Pixels.Span, frame.Stride, frame.Width, frame.Height, x + dx, y + dy, size);
                reads.Add((int)(read?.TotalSeconds ?? None));
            }
        }

        Assert.All(reads, read => Assert.Equal(seconds, read));
    }

    [Theory]
    [InlineData(1185)] // The "1" at the end of 1:51.
    [InlineData(1177)] // The "5" in the middle of it.
    public void A_number_with_a_covered_digit_is_not_read_as_a_shorter_one(int coverX)
    {
        var frame = GoldenFrames.Load(ScreenshotName("03"));
        var pixels = frame.Pixels.ToArray();
        for (var y = 50; y < 63; y++)
        {
            Array.Fill(pixels, (byte)40, y * frame.Stride + coverX * 4, 6 * 4);
        }

        var read = new CountdownReader().Read(pixels, frame.Stride, frame.Width, frame.Height, 1162, 40, 32);

        Assert.Null(read);
    }

    [Fact]
    public void Seconds_with_the_last_digit_covered_are_not_read_as_a_shorter_number()
    {
        // All seconds has no colon to give a missing digit away; the number no longer being centred does.
        var (bgra, width) = Draw("211", 32);
        var whole = new CountdownReader().Read(bgra, width * 4, width, width, 8, 8, 32);
        for (var y = 0; y < width; y++)
        {
            Array.Fill(bgra, (byte)12, y * width * 4 + (8 + 19) * 4, (width - 8 - 19) * 4);
        }

        var covered = new CountdownReader().Read(bgra, width * 4, width, width, 8, 8, 32);

        Assert.Equal((TimeSpan.FromSeconds(211), null), (whole, covered));
    }

    // Drawn from the glyph shapes: these check layout and parsing at other sizes, not what the game draws
    // (screenshot 29 above has a real three-digit number).
    [Theory]
    [InlineData("116", 32, 116)]
    [InlineData("116", 45, 116)]
    [InlineData("116", 64, 116)]
    [InlineData("599", 32, 599)]
    [InlineData("7", 32, 7)]
    [InlineData("1:56", 32, 116)]
    [InlineData("10:00", 40, 600)]
    [InlineData("1:75", 32, None)] // Not a time.
    public void Reads_drawn_numbers(string text, int size, int seconds)
    {
        var (bgra, width) = Draw(text, size);

        var read = new CountdownReader().Read(bgra, width * 4, width, width, 8, 8, size);

        Assert.Equal(seconds, (int)(read?.TotalSeconds ?? None));
    }

    [Fact]
    public void An_unchanged_icon_reads_the_same_again_and_a_changed_one_is_reread()
    {
        var reader = new CountdownReader();
        var first = GoldenFrames.Load(ScreenshotName("04"));
        var second = GoldenFrames.Load(ScreenshotName("07"));
        TimeSpan? Read(Core.Detection.CapturedFrame f) =>
            reader.Read(f.Pixels.Span, f.Stride, f.Width, f.Height, 1226, 3, 32);

        Assert.Equal(TimeSpan.FromSeconds(24), Read(first));
        Assert.Equal(TimeSpan.FromSeconds(24), Read(first));
        Assert.Equal(TimeSpan.FromSeconds(22), Read(second));
    }

    [Fact]
    public void Pixels_that_change_around_unchanged_digits_reuse_the_last_reading()
    {
        // A summon countdown at 1440p (screenshot 09, "29" at 2004,154). A cooldown's dimming, or the game world behind
        // a buff icon, changes pixels on every frame without changing the number.
        var frame = GoldenFrames.Load(ScreenshotName("09"));
        var pixels = frame.Pixels.ToArray();
        var reader = new CountdownReader();
        TimeSpan? Read(byte[] bgra) => reader.Read(bgra, frame.Stride, frame.Width, frame.Height, 2004, 154, 64);

        Assert.Equal(TimeSpan.FromSeconds(29), Read(pixels));
        Assert.Equal(1, reader.Searches);

        var dimmed = (byte[])pixels.Clone();
        for (var y = 140; y < 230; y++)
        {
            for (var x = 1990; x < 2080; x++)
            {
                var i = y * frame.Stride + x * 4;
                if (Math.Min(dimmed[i + 1], dimmed[i + 2]) - dimmed[i] < 0.5f * 235)
                {
                    dimmed[i] = (byte)(dimmed[i] / 2); dimmed[i + 1] = (byte)(dimmed[i + 1] / 2); dimmed[i + 2] = (byte)(dimmed[i + 2] / 2);
                }
            }
        }
        Assert.Equal(TimeSpan.FromSeconds(29), Read(dimmed));
        Assert.Equal(1, reader.Searches);

        var other = GoldenFrames.Load(ScreenshotName("09"));
        Assert.Equal(TimeSpan.FromSeconds(8), reader.Read(other.Pixels.Span, other.Stride, other.Width, other.Height, 2068, 154, 64));
        Assert.Equal(2, reader.Searches); // other digits: searched again
    }

    internal static string ScreenshotName(string number) =>
        Path.GetFileName(Directory.GetFiles(Path.GetDirectoryName(RepoFiles.Screenshot("x.png"))!, number + "_*.png").Single());

    /// <summary>
    /// An icon with <paramref name="text"/> centred on it at (8, 8) of a square frame: drawn at 1x, then
    /// stretched to <paramref name="size"/> with bilinear blur, as the game does.
    /// </summary>
    private static (byte[] Bgra, int Width) Draw(string text, int size)
    {
        var glyphs = text.Select(c => CountdownGlyphs.All.Single(g => g.Character == c).Rows).ToArray();
        var ink = glyphs.Sum(g => g[0].Length) + 2 * (glyphs.Length - 1);
        var canvas = new float[64, 64];
        var x = (CountdownGlyphs.BaseIconSize - ink) / 2 + 8;
        foreach (var rows in glyphs)
        {
            for (var row = 0; row < rows.Length; row++)
            {
                for (var column = 0; column < rows[row].Length; column++)
                {
                    var cell = rows[row][column];
                    canvas[x + column + 8, CountdownGlyphs.Top + row + 8] = cell == '.' ? 0 : (cell - '0') / 9f;
                }
            }
            x += rows[0].Length + 2;
        }

        var scale = size / 32f;
        var width = size + 16;
        var bgra = new byte[width * width * 4];
        for (var py = 0; py < width; py++)
        {
            for (var px = 0; px < width; px++)
            {
                // Screen pixel to canvas cell, with the icon's corner (8, 8) on screen at canvas (16, 8).
                var u = 16 + (px - 8 + 0.5f) / scale - 0.5f;
                var v = 8 + (py - 8 + 0.5f) / scale - 0.5f;
                var value = Sample(canvas, u, v);
                var i = (py * width + px) * 4;
                bgra[i] = 12;
                bgra[i + 1] = (byte)(12 + value * 223);
                bgra[i + 2] = (byte)(12 + value * 238);
                bgra[i + 3] = 255;
            }
        }
        return (bgra, width);
    }

    private static float Sample(float[,] canvas, float u, float v)
    {
        var x = (int)MathF.Floor(u);
        var y = (int)MathF.Floor(v);
        var fx = u - x;
        var fy = v - y;
        float At(int cx, int cy) => cx is >= 0 and < 64 && cy is >= 0 and < 64 ? canvas[cx, cy] : 0f;
        return At(x, y) * (1 - fx) * (1 - fy) + At(x + 1, y) * fx * (1 - fy)
            + At(x, y + 1) * (1 - fx) * fy + At(x + 1, y + 1) * fx * fy;
    }
}
