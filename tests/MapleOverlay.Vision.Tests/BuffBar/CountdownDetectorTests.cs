using MapleOverlay.Core.Detection;
using MapleOverlay.Core.Events;
using MapleOverlay.Vision.BuffBar;
using MapleOverlay.Vision.Tests.Quickslot;

namespace MapleOverlay.Vision.Tests.BuffBar;

/// <summary>
/// The buff bar detector on templates that carry a countdown: matched without the number's area, read,
/// and reported as <see cref="BuffTimerRead"/>. Each template is cropped from one golden screenshot and
/// looked for in others, where the same buff shows another number and another amount of darkening.
/// </summary>
public class CountdownDetectorTests
{
    private const string Id = "summon";

    /// <summary>Template source, icon position and size, buff bar, then where it is in another screenshot.</summary>
    public static TheoryData<string, int, int, int, string, int, int, int> Found => new()
    {
        // 720p: cropped showing 1:51.
        { "03", 1162, 40, 32, "01", 1162, 3, 214 },
        { "03", 1162, 40, 32, "02", 1162, 3, 76 },
        { "03", 1162, 40, 32, "07", 1162, 3, 71 },
        { "03", 1162, 40, 32, "16", 1130, 3, 184 },
        // 720p: a second icon, cropped showing 1:49.
        { "03", 1194, 40, 32, "02", 1194, 3, 74 },
        { "03", 1194, 40, 32, "11", 1162, 3, 255 },
        // Cropped from a lossless frame, found in the washed-out one.
        { "03", 874, 77, 32, "29", 1066, 3, 26 },
        // 1440p Ideal.
        { "08", 2388, 6, 64, "13", 2324, 6, 72 },
        { "08", 2388, 6, 64, "09", 2260, 80, 255 },
        { "08", 2452, 6, 64, "14", 2388, 6, 98 },
        // Fractional scales, including a nearly expired (almost fully darkened) icon at 1440p Default.
        { "20", 1800, 4, 45, "21", 1755, 4, 247 },
        { "27", 2339, 6, 60, "26", 2339, 6, 222 },
        { "27", 2399, 6, 60, "28", 2459, 6, 28 },
    };

    [Theory]
    [MemberData(nameof(Found))]
    public void Finds_the_icon_whatever_number_it_shows_and_reads_it(
        string source, int sourceX, int sourceY, int size, string screenshot, int x, int y, int seconds)
    {
        var frame = Frame(screenshot);
        var detector = Detector(source, sourceX, sourceY, size, frame);
        var events = new RecordingPublisher();

        detector.Process(Frame(screenshot, 1), events);
        detector.Process(Frame(screenshot, 2), events);

        Assert.Equal(
            [
                new BuffAppeared(Id, TimeSpan.FromSeconds(1)),
                new BuffTimerRead(Id, TimeSpan.FromSeconds(seconds), TimeSpan.FromSeconds(1)),
            ],
            events.Events);
        Assert.Equal((x, y), (detector.LastMatches[0].X, detector.LastMatches[0].Y));
    }

    [Theory]
    [InlineData("10")]
    [InlineData("16")]
    [InlineData("17")]
    public void An_icon_that_is_not_there_is_not_matched(string screenshot)
    {
        // The 9:19 buff of screenshot 03 is in no other one.
        var frame = Frame(screenshot);
        var detector = Detector("03", 1066, 40, 32, frame);
        var events = new RecordingPublisher();

        detector.Process(frame, events);

        Assert.Empty(events.Events);
        Assert.True(detector.LastMatches[0].Score < 0.45f, $"Best score {detector.LastMatches[0].Score:F3}.");
    }

    [Fact]
    public void Reports_each_new_value_once()
    {
        var detector = Detector("03", 1162, 40, 32, Frame("04"));
        var events = new RecordingPublisher();
        var sequence = new[] { "04", "04", "04", "05", "05", "05" }; // 1:12, then 1:11.

        for (var i = 0; i < sequence.Length; i++)
        {
            detector.Process(Frame(sequence[i], i), events);
        }

        Assert.Equal(
            [
                new BuffTimerRead(Id, TimeSpan.FromSeconds(72), TimeSpan.FromSeconds(0)),
                new BuffTimerRead(Id, TimeSpan.FromSeconds(71), TimeSpan.FromSeconds(3)),
            ],
            events.Events.OfType<BuffTimerRead>());
    }

    [Fact]
    public void A_value_seen_on_a_single_frame_is_not_reported()
    {
        var detector = Detector("03", 1162, 40, 32, Frame("04"));
        var events = new RecordingPublisher();
        var sequence = new[] { "04", "04", "02", "04" };

        for (var i = 0; i < sequence.Length; i++)
        {
            detector.Process(Frame(sequence[i], i), events);
        }

        Assert.Equal(
            [new BuffTimerRead(Id, TimeSpan.FromSeconds(72), TimeSpan.Zero)], events.Events.OfType<BuffTimerRead>());
    }

    [Fact]
    public void A_buff_that_comes_back_reports_its_value_again()
    {
        var detector = Detector("03", 1162, 40, 32, Frame("04"));
        var events = new RecordingPublisher();
        // Only this icon goes; a screen with every icon gone would count as covered.
        var shot = Frame("04");
        var gone = shot.Pixels.ToArray();
        detector.Process(Frame("04", 0), events);
        detector.Process(Frame("04", 1), events);
        var icon = detector.LastMatches[0];
        for (var row = icon.Y; row < icon.Y + icon.Height; row++)
        {
            gone.AsSpan(row * shot.Stride + icon.X * 4, icon.Width * 4).Clear();
        }

        for (var i = 2; i < 5; i++)
        {
            detector.Process(new CapturedFrame(1280, 720, shot.Stride, gone, TimeSpan.FromSeconds(i)), events);
        }
        detector.Process(Frame("04", 5), events);
        detector.Process(Frame("04", 6), events);

        Assert.Equal(
            [TimeSpan.Zero, TimeSpan.FromSeconds(5)],
            events.Events.OfType<BuffTimerRead>().Select(e => e.Timestamp));
    }

    [Fact]
    public void A_template_without_a_countdown_is_not_read()
    {
        var frame = Frame("03");
        var detector = Detector("03", 1162, 40, 32, frame, hasCountdown: false);
        var events = new RecordingPublisher();

        detector.Process(frame, events);
        detector.Process(frame, events);

        Assert.IsType<BuffAppeared>(Assert.Single(events.Events));
    }

    private static CapturedFrame Frame(string number, double seconds = 0) =>
        GoldenFrames.Load(CountdownReaderTests.ScreenshotName(number), TimeSpan.FromSeconds(seconds));

    /// <summary>A detector searching the top-right quarter's buff rows for one icon cropped from a screenshot.</summary>
    private static BuffBarDetector Detector(
        string source, int x, int y, int size, CapturedFrame searched, bool hasCountdown = true)
    {
        var from = Frame(source);
        var icon = new byte[size * size * 4];
        for (var row = 0; row < size; row++)
        {
            from.Pixels.Span.Slice((y + row) * from.Stride + x * 4, size * 4).CopyTo(icon.AsSpan(row * size * 4));
        }
        var template = BuffIconTemplate.FromBgra(
            Id, [Core.Calibration.KnownRegions.BuffBar], size, size, icon, hasCountdown: hasCountdown);

        var width = size * 14;
        var bar = new BuffSearchRegion(searched.Width - width, 0, width, size * 6);
        return new BuffBarDetector(searched.Width, searched.Height, bar, null, [template]);
    }
}
