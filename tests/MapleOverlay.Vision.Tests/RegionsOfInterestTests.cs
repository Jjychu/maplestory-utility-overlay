using MapleOverlay.Calibration;
using MapleOverlay.Core;
using MapleOverlay.Core.Detection;
using MapleOverlay.Core.Events;
using MapleOverlay.Vision.BuffBar;
using MapleOverlay.Vision.Quickslot;
using MapleOverlay.Vision.Tests.BuffBar;
using MapleOverlay.Vision.Tests.Quickslot;

namespace MapleOverlay.Vision.Tests;

/// <summary>
/// Capture reads back only the rectangles the detectors declare (<see cref="IDetector.RegionsOfInterest"/>). These tests
/// run the real detectors on golden frames twice, once whole and once with every pixel outside the merged rectangles
/// (what the pipeline asks capture for) replaced by noise, and require exactly the same events and readings. A detector
/// that reads anything it didn't declare sees noise and fails here.
/// </summary>
public class RegionsOfInterestTests
{
    private static readonly Dictionary<int, byte[]> Noise = [];

    /// <summary>A copy of the frame with everything outside <paramref name="regions"/> noise, as capture leaves it.</summary>
    private static CapturedFrame Cropped(CapturedFrame frame, IReadOnlyList<ClientRect> regions)
    {
        byte[] noise;
        lock (Noise)
        {
            if (!Noise.TryGetValue(frame.Pixels.Length, out var shared))
            {
                shared = new byte[frame.Pixels.Length];
                var state = 0x9E3779B9u;
                for (var i = 0; i < shared.Length; i++)
                {
                    state ^= state << 13;
                    state ^= state >> 17;
                    state ^= state << 5;
                    shared[i] = (byte)(state >> 11);
                }
                Noise[frame.Pixels.Length] = shared;
            }
            noise = (byte[])shared.Clone();
        }
        foreach (var region in regions)
        {
            for (var y = region.Y; y < region.Bottom; y++)
            {
                frame.Pixels.Span.Slice(y * frame.Stride + region.X * 4, region.Width * 4)
                    .CopyTo(noise.AsSpan(y * frame.Stride + region.X * 4));
            }
        }
        return new CapturedFrame(frame.Width, frame.Height, frame.Stride, noise, frame.Timestamp, regions);
    }

    private static IReadOnlyList<ClientRect> Regions(IDetector detector, CapturedFrame frame)
    {
        var regions = ReadRegions.Union([detector.RegionsOfInterest], frame.Width, frame.Height);
        Assert.NotNull(regions); // otherwise the whole frame is read and nothing is being tested
        Assert.NotEmpty(regions);
        return regions;
    }

    private static List<IReadOnlyList<TReading>> SameWhenCropped<TReading>(
        Func<IDetector> make, Func<IDetector, IReadOnlyList<TReading>> read, IReadOnlyList<CapturedFrame> frames)
    {
        var readings = new List<IReadOnlyList<TReading>>();
        var whole = make();
        var cropped = make();
        var regions = Regions(cropped, frames[0]);
        var wholeEvents = new Quickslot.RecordingPublisher();
        var croppedEvents = new Quickslot.RecordingPublisher();

        foreach (var frame in frames)
        {
            whole.Process(frame, wholeEvents);
            cropped.Process(Cropped(frame, regions), croppedEvents);

            Assert.Equal(read(whole), read(cropped));
            readings.Add(read(whole));
        }

        Assert.Equal(wholeEvents.Events, croppedEvents.Events);
        return readings;
    }

    [Theory]
    [InlineData(Golden.Profile720, "03_720p_boss-bar_buff-timers.png")]
    [InlineData(Golden.Profile1440, "08_1440p_no-boss-bar_cooldowns_buff-timers.png")]
    public void The_buff_bar_detector_reads_only_its_regions(string profile, string shot)
    {
        var present = Golden.Frame(Golden.Screenshot(shot));
        var absent = Golden.Frame(Golden.Screenshot(shot.StartsWith("03", StringComparison.Ordinal)
            ? "10_720p_quickslots-at-rest_favorites-no-fatal.png"
            : "14_1440p_quickslots-at-rest_favorites-no-fatal.png"));
        var frames = Enumerable.Range(0, 12)
            .Select(i => (i < 4 || i > 8 ? present : absent) is var f
                ? new CapturedFrame(f.Width, f.Height, f.Stride, f.Pixels, TimeSpan.FromSeconds(i / 15.0))
                : null!)
            .ToArray();

        SameWhenCropped(
            () => Golden.Detector(Golden.Profile(profile)),
            d => ((BuffBarDetector)d).LastMatches,
            frames);
    }

    [Theory]
    [InlineData("03", 1162, 40, 32, new[] { "04", "04", "04", "05", "05", "05", "02", "04" })]
    [InlineData("08", 2388, 6, 64, new[] { "13", "13", "13", "09", "09", "09", "14" })]
    public void The_countdown_reader_stays_inside_the_declared_regions(
        string source, int x, int y, int size, string[] sequence)
    {
        // The number is read from rows of the icon but a little to either side of it.
        var frames = sequence
            .Select((number, i) => GoldenFrames.Load(CountdownReaderTests.ScreenshotName(number), TimeSpan.FromSeconds(i)))
            .ToArray();

        SameWhenCropped(
            () => CountdownDetector(source, x, y, size, frames[0]),
            d => ((BuffBarDetector)d).LastMatches,
            frames);
    }

    [Fact]
    public void A_buff_region_with_countdown_icons_is_wider_than_the_calibrated_one()
    {
        var frame = GoldenFrames.Load(CountdownReaderTests.ScreenshotName("04"));
        var plain = CountdownDetector("03", 1162, 40, 32, frame, hasCountdown: false).RegionsOfInterest!;
        var counting = CountdownDetector("03", 1162, 40, 32, frame).RegionsOfInterest!;

        Assert.Equal(plain[0].X - 2, counting[0].X);
        Assert.Equal(plain[0].Width + 4, counting[0].Width);
        Assert.Equal(plain[0].Y, counting[0].Y);
        Assert.Equal(plain[0].Height, counting[0].Height);
    }

    [Fact]
    public void The_quickslot_flash_detector_reads_only_its_cells_and_the_bar_around_them_at_720p()
    {
        var rest = Golden.Screenshot("10_720p_quickslots-at-rest_favorites-no-fatal.png");
        // The whole left-aligned bar (8 columns from x 709) painted over, as a game window would.
        var covered = Golden.Cover(rest, new PixelRect(700, 630, 8 * 35 + 20, 90));
        var frames = new[]
        {
            Golden.Frame(rest, 0), Golden.Frame(rest, 1), Golden.Frame(rest, 2),
            Golden.Frame(covered, 3), Golden.Frame(covered, 4), Golden.Frame(covered, 5),
            Golden.Frame(rest, 6), Golden.Frame(rest, 7), Golden.Frame(rest, 8),
        };
        var barCells = Enumerable.Range(0, 8)
            .SelectMany(c => new[] { 640, 675 }.Select(row => new QuickslotBox(709 + 35 * c, row, 32, 32)))
            .ToArray();
        QuickslotWatchConfig Config() => new(
            [
                new WatchedQuickslotCell("skill-e", GoldenCells.E720),
                new WatchedQuickslotCell("skill-r", GoldenCells.R720),
                new WatchedQuickslotCell("skill-f", GoldenCells.F720),
            ],
            expectedFrameWidth: 1280,
            expectedFrameHeight: 720,
            barCells: barCells);

        var readings = SameWhenCropped<object>(
            () => new QuickslotReadyFlashDetector(new QuickslotWatchSource(Config())),
            d => [.. ((QuickslotReadyFlashDetector)d).LastCells, ((QuickslotReadyFlashDetector)d).Covered],
            frames);

        // The guard really engaged, so the comparison above covered what it reads (the bar's cells, not just the watched ones).
        Assert.Contains(readings, r => r.Any(x => x is true));
        Assert.Contains(readings, r => r.Any(x => x is false));
    }

    [Fact]
    public void The_quickslot_flash_detector_still_flashes_when_cropped()
    {
        var files = new[]
        {
            "10_720p_quickslots-at-rest_favorites-no-fatal.png", "10_720p_quickslots-at-rest_favorites-no-fatal.png",
            "01_720p_quickslot-white-flash-R_no-boss-bar.png", "01_720p_quickslot-white-flash-R_no-boss-bar.png",
            "11_720p_quickslot-white-flash-fading-R-F_favorites-no-fatal.png", "10_720p_quickslots-at-rest_favorites-no-fatal.png",
        };
        var cells = new[]
        {
            new WatchedQuickslotCell("skill-e", GoldenCells.E720),
            new WatchedQuickslotCell("skill-r", GoldenCells.R720),
            new WatchedQuickslotCell("skill-f", GoldenCells.F720),
        };
        var detector = new QuickslotReadyFlashDetector(new QuickslotWatchSource(
            new QuickslotWatchConfig(cells, expectedFrameWidth: 1280, expectedFrameHeight: 720)));
        var events = new Quickslot.RecordingPublisher();
        var frames = GoldenFrames.Sequence(files).ToArray();
        var regions = Regions(detector, frames[0]);

        foreach (var frame in frames)
        {
            detector.Process(Cropped(frame, regions), events);
        }

        Assert.Contains(events.Events, e => e is SkillReady { SkillId: "skill-r" });
    }

    [Fact]
    public void The_quickslot_flash_detector_reads_only_its_cells_at_1440p()
    {
        var files = new[]
        {
            "14_1440p_quickslots-at-rest_favorites-no-fatal.png", "14_1440p_quickslots-at-rest_favorites-no-fatal.png",
            "15_1440p_quickslot-white-flash-R-F_favorites-no-fatal.png", "15_1440p_quickslot-white-flash-R-F_favorites-no-fatal.png",
            "14_1440p_quickslots-at-rest_favorites-no-fatal.png", "12_1440p_quickslot-5s-blink-bright-E_favorites-no-fatal.png",
        };
        QuickslotWatchConfig Config() => new(
            [
                new WatchedQuickslotCell("skill-e", GoldenCells.E1440),
                new WatchedQuickslotCell("skill-r", GoldenCells.R1440),
                new WatchedQuickslotCell("skill-f", GoldenCells.F1440),
            ],
            expectedFrameWidth: 2560,
            expectedFrameHeight: 1440);

        SameWhenCropped(
            () => new QuickslotReadyFlashDetector(new QuickslotWatchSource(Config())),
            d => ((QuickslotReadyFlashDetector)d).LastCells,
            GoldenFrames.Sequence(files).ToArray());
    }

    // The cooldown number is read past the cell's sides: 2 px at 1x, 4 px at 2x, more than the capture margin of 2.
    [Theory]
    [InlineData(32, 2)]
    [InlineData(48, 3)]
    [InlineData(64, 4)]
    public void The_cooldown_detector_declares_its_cells_with_room_for_the_number(int size, int side)
    {
        var cell = new QuickslotBox(100, 200, size, size);
        var bar = new QuickslotBox(300, 200, size, size);
        var detector = new CooldownReadyDetector(new QuickslotWatchSource(
            new QuickslotWatchConfig([new WatchedQuickslotCell("burst", cell)], barCells: [bar])));

        Assert.Equal(
            [new ClientRect(100 - side, 200, size + 2 * side, size), new ClientRect(300, 200, size, size)],
            detector.RegionsOfInterest);
    }

    [Fact]
    public void A_detector_that_says_nothing_reads_anywhere()
    {
        Assert.Null(((IDetector)new NoDeclaration()).RegionsOfInterest);
    }

    private static BuffBarDetector CountdownDetector(
        string source, int x, int y, int size, CapturedFrame searched, bool hasCountdown = true)
    {
        var from = GoldenFrames.Load(CountdownReaderTests.ScreenshotName(source));
        var icon = new byte[size * size * 4];
        for (var row = 0; row < size; row++)
        {
            from.Pixels.Span.Slice((y + row) * from.Stride + x * 4, size * 4).CopyTo(icon.AsSpan(row * size * 4));
        }
        var template = BuffIconTemplate.FromBgra(
            "summon", [Core.Calibration.KnownRegions.BuffBar], size, size, icon, hasCountdown: hasCountdown);
        var width = size * 14;
        var bar = new BuffSearchRegion(searched.Width - width, 0, width, size * 6);
        return new BuffBarDetector(searched.Width, searched.Height, bar, null, [template]);
    }

    private sealed class NoDeclaration : IDetector
    {
        public string Id => "none";

        public Core.Calibration.CalibrationRequirements CalibrationRequirements => new([], []);

        public void Process(CapturedFrame frame, IEventPublisher events)
        {
        }
    }
}
