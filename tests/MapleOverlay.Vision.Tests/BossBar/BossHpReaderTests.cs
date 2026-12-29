using System.Globalization;
using MapleOverlay.Core.Detection;
using MapleOverlay.Vision.BossBar;
using MapleOverlay.Vision.Tests.Quickslot;

namespace MapleOverlay.Vision.Tests.BossBar;

/// <summary>
/// The HP % in the red box under the boss's portrait: on the real screenshots, and drawn from the glyph table for the
/// numbers no screenshot shows. The 6 is only ever drawn here: it was copied from a video and has no fixture yet.
/// </summary>
public class BossHpReaderTests
{
    /// <summary>What each screenshot with a boss bar shows, in tenths of a percent, and its UI scale.</summary>
    public static TheoryData<string, int, int> Shown => new()
    {
        { "03_720p_boss-bar_buff-timers.png", 1, 997 },
        { "30_1080p-ideal_boss-bar-red-99pct.png", 1, 990 },
        { "31_1080p-ideal_boss-bar-red-1pct.png", 1, 10 },
        { "32_720p_boss-bar-pink_portrait-covered.png", 1, 991 },
        { "09_1440p_boss-bar_buff-timers.png", 2, 990 },
        { "37_720p_boss-bind_12.png", 1, 995 },
        { "38_720p_boss-bind_10.png", 1, 972 },
        { "39_720p_boss-bind_7.png", 1, 944 },
        { "40_720p_boss-bind_5.png", 1, 943 },
        { "41_720p_boss-bind_3.png", 1, 942 },
        { "42_720p_boss-bind_none-flash-a.png", 1, 941 },
        { "43_720p_boss-bind_none-flash-b.png", 1, 940 },
        { "44_720p_boss-bind_gone.png", 1, 939 },
        { "45_720p_boss-bind_gone-later.png", 1, 938 },
    };

    [Theory]
    [MemberData(nameof(Shown))]
    public void Reads_the_number_on_the_real_screenshots(string file, int scale, int tenths)
    {
        Assert.Equal(tenths, Read(GoldenFrames.Load(file), scale));
    }

    [Theory]
    [MemberData(nameof(Shown))]
    public void Reads_the_number_on_a_video(string file, int scale, int tenths)
    {
        foreach (var (noise, bt601) in new[] { (0, false), (6, false), (6, true) })
        {
            Assert.Equal(tenths, Read(VideoFrames.Of(GoldenFrames.Load(file), noise, bt601), scale));
        }
    }

    [Theory]
    [MemberData(nameof(BossHpBarDetectorTests.FramesWithoutABossBar), MemberType = typeof(BossHpBarDetectorTests))]
    public void Reads_nothing_on_screenshots_without_a_boss_bar_even_when_asked_to_look(string file, double scale)
    {
        Assert.Null(Read(GoldenFrames.Load(file), (int)scale));
    }

    // One pixel of the box changed to anything else: white where red was, red where white was, or neither. The rounded
    // corners aren't read, so nothing in them changes the reading.
    [Theory]
    [InlineData("03_720p_boss-bar_buff-timers.png", 997)]
    [InlineData("31_1080p-ideal_boss-bar-red-1pct.png", 10)]
    [InlineData("41_720p_boss-bind_3.png", 942)]
    public void One_changed_pixel_on_a_real_screenshot_gives_no_reading(string file, int tenths)
    {
        var frame = Copy(GoldenFrames.Load(file));
        var changes = EveryOneChangedPixel(frame, 1, firstColumn: BossHpReader.BoxLeft, tenths);

        Assert.Equal((BossHpReader.Columns - BossHpReader.BoxLeft) * BossHpReader.Rows - 12, changes);
    }

    [Fact]
    public void One_changed_pixel_never_makes_one_number_into_another()
    {
        foreach (var text in Enumerable.Range(0, 1000).Select(Text).Append("100%"))
        {
            EveryOneChangedPixel(Draw(text), 1, BossHpReader.BoxLeft, Tenths(text));
        }
    }

    [Fact]
    public void One_changed_pixel_in_the_first_digit_of_100_point_0_gives_no_reading()
    {
        var frame = Draw("100.0%");
        foreach (var (row, column) in Cells(BossHpReader.HundredsColumn, BossHpReader.BoxLeft, BossHpReader.GlyphTop, BossHpReader.GlyphRows))
        {
            var old = Get(frame, row, column);
            Set(frame, row, column, old == White ? Red : White);
            Assert.Null(Read(frame, 1));
            Set(frame, row, column, old);
        }
        EveryOneChangedPixel(frame, 1, BossHpReader.BoxLeft, 1000);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    public void Reads_every_number_from_0_0_to_99_9(int scale)
    {
        for (var tenths = 0; tenths < 1000; tenths++)
        {
            Assert.Equal(tenths, Read(Draw(Text(tenths), scale), scale));
        }
    }

    [Theory]
    [InlineData("100%", 1)]
    [InlineData("100.0%", 1)]
    [InlineData("100%", 2)]
    [InlineData("100.0%", 2)]
    public void Reads_100_written_either_way(string text, int scale)
    {
        Assert.Equal(1000, Read(Draw(text, scale), scale));
    }

    // Numbers the game doesn't write: they only show up when something is wrong, so they aren't guessed at.
    [Theory]
    [InlineData("00.0%")]
    [InlineData("05.0%")]
    [InlineData("200.0%")]
    [InlineData("100.1%")]
    [InlineData("110%")]
    [InlineData("99%")]
    [InlineData("5%")]
    [InlineData(".5%")]
    [InlineData("9 .5%")]
    [InlineData("99.5")]
    [InlineData("%")]
    [InlineData("")]
    public void Anything_else_in_the_box_is_not_a_number(string text)
    {
        Assert.Null(Read(Draw(text), 1));
    }

    [Theory]
    [InlineData(800, 600, "97.6%")]
    [InlineData(800, 600, "100.0%")]
    [InlineData(1366, 768, "97.6%")]
    [InlineData(1920, 1080, "97.6%")]
    public void The_box_is_placed_from_the_middle_of_the_game_area(int width, int height, string text)
    {
        Assert.Equal(Tenths(text), Read(Draw(text, 1, width, height), 1));
    }

    [Fact]
    public void A_game_area_too_small_for_the_box_reads_nothing()
    {
        var reader = new BossHpReader(700, 500, 1);

        Assert.True(reader.Area.IsEmpty);
        Assert.Null(Read(reader, new CapturedFrame(700, 500, 2800, new byte[2800 * 500], TimeSpan.Zero)));
    }

    [Fact]
    public void A_frame_of_another_size_reads_nothing()
    {
        Assert.Null(Read(new BossHpReader(1280, 720, 1), GoldenFrames.Load("30_1080p-ideal_boss-bar-red-99pct.png")));
    }

    private static readonly (byte B, byte G, byte R) White = (255, 255, 255);
    private static readonly (byte B, byte G, byte R) Red = (0, 34, 204);

    private static string Text(int tenths) => (tenths / 10.0).ToString("0.0", CultureInfo.InvariantCulture) + "%";

    private static int Tenths(string text) => (int)Math.Round(double.Parse(text.TrimEnd('%'), CultureInfo.InvariantCulture) * 10);

    private static int? Read(CapturedFrame frame, int scale) => Read(new BossHpReader(frame.Width, frame.Height, scale), frame);

    private static int? Read(BossHpReader reader, CapturedFrame frame) => 
        reader.Read(frame.Pixels.Span, frame.Stride, frame.Width, frame.Height, frame.Luma.Span);

    // Changes each pixel of the box but its rounded corners in turn and requires no reading; returns how many it changed.
    private static int EveryOneChangedPixel(CapturedFrame frame, int scale, int firstColumn, int tenths)
    {
        var reader = new BossHpReader(frame.Width, frame.Height, scale);
        Assert.Equal(tenths, Read(reader, frame));
        var count = 0;
        foreach (var (row, column) in Cells(firstColumn, BossHpReader.Columns, 0, BossHpReader.Rows))
        {
            var corner = BossHpReader.CornerWidth(row);
            if (column < BossHpReader.BoxLeft + corner || column >= BossHpReader.Columns - corner)
            {
                continue;
            }
            var old = Get(frame, row, column);
            foreach (var other in new[] { old == White ? Red : White, ((byte)90, (byte)120, (byte)200) })
            {
                Set(frame, row, column, other);
                Assert.Null(Read(reader, frame));
            }
            Set(frame, row, column, old);
            count++;
        }
        Assert.Equal(tenths, Read(reader, frame));
        return count;
    }

    private static IEnumerable<(int Row, int Column)> Cells(int firstColumn, int endColumn, int firstRow, int rows) =>
        from row in Enumerable.Range(firstRow, rows)
        from column in Enumerable.Range(firstColumn, endColumn - firstColumn)
        select (row, column);

    private static int Offset(CapturedFrame frame, int row, int column) =>
        (BossHpReader.Top + row) * frame.Stride + (frame.Width / 2 - BossHpReader.Left + column) * 4;

    private static (byte B, byte G, byte R) Get(CapturedFrame frame, int row, int column)
    {
        var p = frame.Pixels.Span[Offset(frame, row, column)..];
        return (p[0], p[1], p[2]);
    }

    // Only for frames made by Copy or Draw: the golden ones are shared.
    private static void Set(CapturedFrame frame, int row, int column, (byte B, byte G, byte R) colour)
    {
        Assert.True(System.Runtime.InteropServices.MemoryMarshal.TryGetArray(frame.Pixels, out var pixels));
        var o = Offset(frame, row, column);
        (pixels.Array![o], pixels.Array[o + 1], pixels.Array[o + 2]) = colour;
    }

    private static CapturedFrame Copy(CapturedFrame frame) =>
        new(frame.Width, frame.Height, frame.Stride, frame.Pixels.ToArray(), frame.Timestamp);

    /// <summary>A dark frame with the red box and the text in it, right-aligned as the game writes it.</summary>
    internal static CapturedFrame Draw(string text, int scale = 1, int width = 1280, int height = 720, TimeSpan timestamp = default)
    {
        width *= scale;
        height *= scale;
        var pixels = new byte[width * height * 4];
        void Fill(int row, int column, (byte B, byte G, byte R) colour)
        {
            for (var y = (BossHpReader.Top + row) * scale; y < (BossHpReader.Top + row + 1) * scale; y++)
            {
                for (var i = 0; i < scale; i++)
                {
                    var x = width / 2 + (column - BossHpReader.Left) * scale + i;
                    if (x >= 0)
                    {
                        var o = (y * width + x) * 4;
                        (pixels[o], pixels[o + 1], pixels[o + 2]) = colour;
                    }
                }
            }
        }
        for (var row = 0; row < BossHpReader.Rows; row++)
        {
            var corner = BossHpReader.CornerWidth(row);
            for (var column = BossHpReader.BoxLeft + corner; column < BossHpReader.Columns - corner; column++)
            {
                Fill(row, column, Red);
            }
        }
        // From the right: the % and the digits are 1 apart, and so is the point from its neighbours.
        var right = BossHpReader.PercentColumn + 7;
        foreach (var letter in text.Reverse())
        {
            var glyph = letter switch
            {
                '%' => BossHpReader.Percent,
                '.' => BossHpReader.Point,
                ' ' => [.. Enumerable.Repeat(".....", BossHpReader.GlyphRows)],
                _ => BossHpReader.Digits[letter - '0'],
            };
            right -= glyph[0].Length;
            for (var row = 0; row < glyph.Length; row++)
            {
                for (var x = 0; x < glyph[row].Length; x++)
                {
                    if (glyph[row][x] == '#')
                    {
                        Fill(BossHpReader.GlyphTop + row, right + x, White);
                    }
                }
            }
            right--;
        }
        return new CapturedFrame(width, height, width * 4, pixels, timestamp);
    }
}
