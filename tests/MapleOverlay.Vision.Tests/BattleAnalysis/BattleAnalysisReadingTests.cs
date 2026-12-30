using System.Globalization;
using MapleOverlay.Core.Detection;
using MapleOverlay.Core.Events;
using MapleOverlay.Vision.BattleAnalysis;
using MapleOverlay.Vision.Tests.Quickslot;

namespace MapleOverlay.Vision.Tests.BattleAnalysis;

/// <summary>What is read from one frame: drawn panels, real panel crops and frames without a panel.</summary>
public class BattleAnalysisReadingTests
{
    private const string Duration = "01:23:45";
    private static readonly TimeSpan DurationValue = new(1, 23, 45);

    private static BattleAnalysisRead? Read(CapturedFrame frame, int scale = 1)
    {
        var events = new RecordingPublisher();
        new BattleAnalysisDetector(frame.Width, frame.Height, scale).Process(frame, events);
        return (BattleAnalysisRead?)events.Events.SingleOrDefault();
    }

    private static long Points(string total) =>
        long.Parse(total.TrimEnd('k').Replace(",", ""), CultureInfo.InvariantCulture) * (total.EndsWith('k') ? 1000 : 1);

    public static TheoryData<string, int, Backdrop> Totals()
    {
        var data = new TheoryData<string, int, Backdrop>();
        string[] totals =
        [
            "0", "7k", "10k", "987k", "1,234k", "23,304,721,729k", "98,765,432,100k", "117,380,169,864k", "999,111,000,111k",
            "1,022,385,145,053k", "2,205,460,638,112k", "9,111,111,111,111k", "10,000,000,000,000k", "98,765,432,109,876k",
            "123,456,789,012,345k",
        ];
        foreach (var total in totals)
        {
            foreach (var scale in new[] { 1, 2 })
            {
                foreach (var backdrop in Enum.GetValues<Backdrop>())
                {
                    data.Add(total, scale, backdrop);
                }
            }
        }
        return data;
    }

    [Theory]
    [MemberData(nameof(Totals))]
    public void Reads_the_total_and_duration(string total, int scale, Backdrop backdrop)
    {
        // Odd places too: a block of scale 2 needn't start at an even pixel.
        foreach (var (x, y) in new[] { (0, 18 * scale), (301, 203), (640 * scale - 164 * scale, 360 * scale - 13 * scale), (222, 100) })
        {
            var frame = new PanelDrawing(640 * scale, 360 * scale, scale, backdrop, seed: x).Panel(x, y, total, Duration).Frame(3);

            Assert.Equal(new BattleAnalysisRead(Points(total), DurationValue, TimeSpan.FromSeconds(3)), Read(frame, scale));
            Assert.Equal(new PanelOrigin(x, y), BattleAnalysisPanelFinder.Find(frame, scale));
        }
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    public void Reads_every_pair_of_characters_at_every_gap(int gap)
    {
        for (var pair = 0; pair < 100; pair++)
        {
            var total = $"1{pair:00},{pair:00}1,1{pair:00}k";
            var frame = new PanelDrawing(200, 40, 1).Panel(10, 20, total, Duration, gap).Frame();

            Assert.Equal(Points(total), Read(frame)?.TotalDamage);
        }
    }

    [Fact]
    public void A_wider_or_missing_gap_gives_nothing()
    {
        Assert.Null(Read(new PanelDrawing(200, 40, 1).Panel(10, 20, "123k", Duration, 2, 5).Frame()));
        Assert.Null(Read(new PanelDrawing(200, 40, 1).Panel(10, 20, "123k", Duration, 2, 0).Frame()));
    }

    [Theory]
    [InlineData("1234k")]
    [InlineData("1,23k")]
    [InlineData(",234k")]
    [InlineData("0,234k")]
    [InlineData("0k")]
    [InlineData("k")]
    [InlineData("99,999,999,999,999,999k")] // more than a long holds
    public void A_number_the_game_doesnt_write_gives_nothing(string total) =>
        Assert.Null(Read(new PanelDrawing(400, 40, 1).Panel(200, 20, total, Duration, 1).Frame()));

    [Theory]
    [InlineData("0:00:39")]
    [InlineData("00:60:00")]
    [InlineData("00:00:60")]
    [InlineData("000:00:39")]
    [InlineData("00,00:39")]
    [InlineData("")]
    public void A_duration_the_game_doesnt_write_gives_nothing(string duration) =>
        Assert.Null(Read(new PanelDrawing(200, 40, 1).Panel(10, 20, "1,234k", duration).Frame()));

    [Theory]
    [InlineData("0", "00:00:00")]
    [InlineData("1,022,385,145,053k", "12:34:56")]
    [InlineData("9,876,543,210k", "07:58:09")]
    public void One_changed_pixel_in_a_number_gives_nothing(string total, string duration)
    {
        var drawing = new PanelDrawing(200, 40, 1).Panel(10, 20, total, duration);
        Assert.Equal(Points(total), Read(drawing.Frame())?.TotalDamage);

        foreach (var (top, left) in new[] { (BattleAnalysisTextReader.TotalTop, drawing.TotalLeft - 1), (BattleAnalysisTextReader.DurationTop, 115) })
        {
            for (var column = left; column <= BattleAnalysisTextReader.PlainRight; column++)
            {
                for (var row = top; row < top + BattleAnalysisGlyphs.Height; row++)
                {
                    drawing.Flip(10, 20, column, row);
                    Assert.True(Read(drawing.Frame()) is null, $"read with ({column}, {row}) changed");
                    drawing.Flip(10, 20, column, row);
                }
            }
        }
    }

    [Fact]
    public void A_covered_label_gives_nothing()
    {
        for (var column = 0; column < BattleAnalysisPanelFinder.Label[0].Length; column++)
        {
            var drawing = new PanelDrawing(200, 40, 1).Panel(10, 20, "23,304,721,729k", Duration);
            drawing.Cover(10, 20, column, -1, 6, 10); // wider than the empty columns between two letters

            Assert.Null(Read(drawing.Frame()));
        }
    }

    [Fact]
    public void Hidden_first_digits_over_the_label_give_nothing()
    {
        // Hides exactly "1,", or "1,022,", with the label under it: what is left would read as a smaller total.
        foreach (var hidden in new[] { 2, 6 })
        {
            const string total = "1,022,385,145,053k";
            var whole = new PanelDrawing(200, 40, 1).Panel(10, 20, total, Duration);
            var rest = new PanelDrawing(200, 40, 1).Panel(10, 20, total[hidden..], Duration);
            whole.Cover(10, 20, whole.TotalLeft - 1, 0, rest.TotalLeft - whole.TotalLeft - 1, 13);

            Assert.Null(Read(whole.Frame()));
        }
    }

    [Fact]
    public void Prefers_the_label_whose_numbers_can_be_read()
    {
        var frame = new PanelDrawing(500, 200, 1).Label(5, 20).Panel(250, 120, "1,234k", Duration).Frame();

        Assert.Equal(1_234_000, Read(frame)?.TotalDamage);
    }

    [Fact]
    public void A_panel_cut_off_by_the_frame_gives_nothing()
    {
        Assert.Null(Read(new PanelDrawing(300, 200, 1).Panel(200, 100, "1,234k", Duration).Frame()));
        Assert.Null(Read(new PanelDrawing(300, 200, 1).Panel(-1, 100, "1,234k", Duration).Frame()));
        Assert.Null(Read(new PanelDrawing(300, 200, 1).Panel(20, 10, "1,234k", Duration).Frame()));
        Assert.Null(Read(new PanelDrawing(300, 200, 1).Panel(20, 193, "1,234k", Duration).Frame()));
    }

    public static TheoryData<string> Screenshots() =>
        [.. Directory.GetFiles(Fixtures("screenshots"), "*.png").Select(f => Path.GetFileName(f)!).Order(StringComparer.Ordinal)];

    [Theory]
    [MemberData(nameof(Screenshots))]
    public void Finds_nothing_on_a_screenshot_without_the_panel(string file)
    {
        var frame = GoldenFrames.Load(file);

        Assert.Null(BattleAnalysisPanelFinder.Find(frame, 1));
        Assert.Null(BattleAnalysisPanelFinder.Find(frame, 2));
    }

    // Lossless crops of the real panel, listed in the folder's README.
    [Theory]
    [InlineData("01_720p_total-0.png", "00:00:00")]
    [InlineData("02_720p_total-23304721729k.png", "00:00:03")]
    [InlineData("03_720p_total-117380169864k.png", "00:00:08")]
    [InlineData("04_720p_total-267340829291k.png", "00:00:18")]
    [InlineData("05_720p_total-1022385145053k.png", "00:01:00")]
    [InlineData("06_720p_total-1411009278167k.png", "00:01:23")]
    [InlineData("07_720p_total-2016727414845k.png", "00:01:59")]
    [InlineData("08_720p_total-2510726231098k.png", "00:02:30")]
    [InlineData("09_720p_total-2765405755057k.png", "00:03:22")]
    public void Reads_the_real_panel(string file, string duration)
    {
        var total = Points(Path.GetFileNameWithoutExtension(file).Split("total-")[1]);
        var crop = GoldenFrames.DecodePng(File.ReadAllBytes(Path.Combine(Fixtures("battle-analysis"), file)));

        // As it is at 720p, then enlarged as a game at UI scale 2 would draw it (only the crop's pixels are real).
        foreach (var (scale, x, y) in new[] { (1, 236, 343), (1, 1076, 0), (1, 3, 547), (2, 471, 687) })
        {
            var frame = Place(crop, 1280 * scale, 720 * scale, x, y, scale);

            Assert.Equal(new PanelOrigin(x + 20 * scale, y + 68 * scale), BattleAnalysisPanelFinder.Find(frame, scale));
            Assert.Equal(new BattleAnalysisRead(total, TimeSpan.Parse(duration, CultureInfo.InvariantCulture), default), Read(frame, scale));
        }
    }

    [Theory]
    [InlineData(0, false)]
    [InlineData(5, false)]
    [InlineData(5, true)]
    public void Reads_the_real_panels_on_a_video(double noise, bool bt601)
    {
        foreach (var file in Directory.GetFiles(Fixtures("battle-analysis"), "*.png"))
        {
            var total = Points(Path.GetFileNameWithoutExtension(file).Split("total-")[1]);
            var crop = GoldenFrames.DecodePng(File.ReadAllBytes(file));

            // At an odd place too, as two pixels each way share one colour.
            foreach (var (scale, x, y) in new[] { (1, 236, 343), (1, 1075, 0), (2, 471, 687) })
            {
                var frame = VideoFrames.Of(Place(crop, 1280 * scale, 720 * scale, x, y, scale), noise, bt601);

                Assert.Equal(new PanelOrigin(x + 20 * scale, y + 68 * scale), VideoPanelReader.Find(frame, scale));
                Assert.Equal((file, total), (file, ReadVideo(frame, scale)?.TotalDamage));
            }
        }
    }

    [Theory]
    [MemberData(nameof(Totals))]
    public void Reads_the_total_on_a_video(string total, int scale, Backdrop backdrop)
    {
        var frame = new PanelDrawing(420 * scale, 150 * scale, scale, backdrop).Panel(31 * scale, 60 * scale, total, "12:34:56").Frame();

        var read = ReadVideo(VideoFrames.Of(frame, 3), scale);

        // The game's panel is dark. Over anything else brightness can't tell the numbers, which must not give a wrong one.
        if (read is not null || backdrop == Backdrop.Dark)
        {
            Assert.Equal(new BattleAnalysisRead(Points(total), new TimeSpan(12, 34, 56), read?.Timestamp ?? default), read);
        }
    }

    // A single frame may be misread, so one alone never counts.
    [Fact]
    public void A_reading_on_a_video_counts_once_two_frames_in_a_row_agree()
    {
        var detector = new BattleAnalysisDetector(420, 150, 1);
        var events = new RecordingPublisher();
        void Show(string total, double at) => detector.Process(
            VideoFrames.Of(new PanelDrawing(420, 150, 1).Panel(31, 60, total, "00:01:23").Frame(at)), events);

        Show("1,234k", 0);
        Show("7,234k", 1 / 15.0);
        Assert.Empty(events.Events);

        Show("7,234k", 2 / 15.0);
        Assert.Equal(7_234_000, Assert.IsType<BattleAnalysisRead>(Assert.Single(events.Events)).TotalDamage);
    }

    private static BattleAnalysisRead? ReadVideo(CapturedFrame frame, int scale)
    {
        var events = new RecordingPublisher();
        var detector = new BattleAnalysisDetector(frame.Width, frame.Height, scale);
        detector.Process(frame, events);
        detector.Process(new CapturedFrame(frame.Width, frame.Height, frame.Stride, frame.Pixels, TimeSpan.FromSeconds(1 / 15.0), null, frame.Luma), events);
        return (BattleAnalysisRead?)events.Events.SingleOrDefault();
    }

    [Fact]
    public void Every_real_panel_image_is_tested()
    {
        var tested = typeof(BattleAnalysisReadingTests).GetMethod(nameof(Reads_the_real_panel))!
            .GetCustomAttributes(typeof(InlineDataAttribute), false).Cast<InlineDataAttribute>()
            .Select(a => (string)a.GetData(null!).Single()[0]).Order(StringComparer.Ordinal);

        Assert.Equal(Directory.GetFiles(Fixtures("battle-analysis"), "*.png").Select(Path.GetFileName).Order(StringComparer.Ordinal), tested);
    }

    private static CapturedFrame Place((int Width, int Height, byte[] Bgra) crop, int width, int height, int x, int y, int scale)
    {
        var pixels = new byte[width * height * 4];
        for (var row = 0; row < crop.Height * scale; row++)
        {
            for (var column = 0; column < crop.Width * scale; column++)
            {
                crop.Bgra.AsSpan((row / scale * crop.Width + column / scale) * 4, 4).CopyTo(pixels.AsSpan(((y + row) * width + x + column) * 4));
            }
        }
        return new CapturedFrame(width, height, width * 4, pixels, default);
    }

    private static string Fixtures(string folder)
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
        {
            if (File.Exists(Path.Combine(dir.FullName, "MapleOverlay.sln")))
            {
                return Path.Combine(dir.FullName, "tests", "fixtures", folder);
            }
        }
        throw new InvalidOperationException("Can't find the repo root (MapleOverlay.sln) above the test output folder.");
    }
}
