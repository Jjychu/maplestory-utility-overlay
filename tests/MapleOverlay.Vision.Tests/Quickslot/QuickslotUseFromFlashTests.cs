using MapleOverlay.Core.Detection;
using MapleOverlay.Core.Events;
using MapleOverlay.Vision.Quickslot;

namespace MapleOverlay.Vision.Tests.Quickslot;

/// <summary>
/// "Used" is seen from the moment of the ready flash when the cell's ready level is known (from its calibration
/// template), so a skill used while its flash is still fading stops its glow; the flash and its fade never count.
/// </summary>
public class QuickslotUseFromFlashTests
{
    private const int Width = 40;
    private const int Height = 20;
    private static readonly QuickslotBox Cell = new(2, 2, 8, 8);

    private static CapturedFrame Frame(double seconds, byte grey)
    {
        var pixels = new byte[Width * 4 * Height];
        for (var y = Cell.Y; y < Cell.Y + Cell.Height; y++)
        {
            for (var x = Cell.X; x < Cell.X + Cell.Width; x++)
            {
                var i = (y * Width + x) * 4;
                pixels[i] = pixels[i + 1] = pixels[i + 2] = grey;
                pixels[i + 3] = 255;
            }
        }
        return new CapturedFrame(Width, Height, Width * 4, pixels, TimeSpan.FromSeconds(seconds));
    }

    private static List<IOverlayEvent> Run(double? readyLevel, params byte[] levels)
    {
        var detector = new QuickslotReadyFlashDetector(new QuickslotWatchSource(
            new QuickslotWatchConfig([new WatchedQuickslotCell("a", Cell, ReadyLevel: readyLevel)])));
        var events = new RecordingPublisher();
        for (var i = 0; i < levels.Length; i++)
        {
            detector.Process(Frame(i, levels[i]), events);
        }
        return events.Events;
    }

    [Fact]
    public void A_use_right_after_the_flash_is_seen_when_the_ready_level_is_known()
    {
        // At rest 140; the flash, then straight to the cooldown overlay (100) with no frame at rest in between.
        var events = Run(140, 120, 240, 100, 100, 100, 100);

        Assert.Equal(new IOverlayEvent[]
        {
            new SkillReady("a", TimeSpan.FromSeconds(1), Skipped: true),
            new SkillUsed("a", TimeSpan.FromSeconds(3)),
        }, events);
    }

    [Fact]
    public void A_use_while_the_flash_is_still_fading_is_seen()
    {
        // Still bright (fading) for two frames, then dark.
        var events = Run(140, 120, 240, 200, 185, 100, 100, 100);

        Assert.Equal(new SkillUsed("a", TimeSpan.FromSeconds(5)), events.OfType<SkillUsed>().Single());
    }

    [Fact]
    public void Without_a_known_ready_level_the_old_behaviour_stays_so_a_use_straight_after_the_flash_is_missed()
    {
        var events = Run(null, 120, 240, 100, 100, 100, 100);

        Assert.Empty(events.OfType<SkillUsed>());
    }

    [Fact]
    public void The_flash_and_its_fade_back_to_rest_are_never_a_use()
    {
        var events = Run(140, 120, 250, 240, 220, 200, 180, 170, 160, 150, 145, 140, 140, 140, 140);

        Assert.Equal([new SkillReady("a", TimeSpan.FromSeconds(1), Skipped: true)], events);
    }

    [Fact]
    public void A_slow_fade_that_settles_a_little_under_the_known_level_is_not_a_use()
    {
        // The live icon at rest reads 130, under the calibrated 140 but by less than 12 %.
        var events = Run(140, 120, 240, 190, 150, 135, 130, 130, 130, 130, 130);

        Assert.Empty(events.OfType<SkillUsed>());
    }

    [Fact]
    public void Once_seen_at_rest_the_live_level_is_the_reference()
    {
        // Calibrated 140 but the icon really rests at 160: a drop to 135 is 15.6 % under the live level (a use),
        // though only 3.6 % under the calibrated one.
        var events = Run(140, 120, 240, 160, 160, 135, 135, 135);

        Assert.Equal(new SkillUsed("a", TimeSpan.FromSeconds(5)), events.OfType<SkillUsed>().Single());
    }

    [Fact]
    public void The_last_5s_blink_before_the_flash_still_never_counts()
    {
        var events = Run(140, 100, 80, 140, 80, 140, 80, 80, 80, 80);

        Assert.Empty(events);
    }

    [Fact]
    public void Config_rejects_an_out_of_range_ready_level()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new QuickslotWatchConfig([new WatchedQuickslotCell("a", Cell, ReadyLevel: 0)]));
        Assert.Throws<ArgumentOutOfRangeException>(() => new QuickslotWatchConfig([new WatchedQuickslotCell("a", Cell, ReadyLevel: 300)]));
    }

    [Fact]
    public void ReadyLevelOfTemplate_is_the_mean_brightest_channel_unless_black_or_flash_bright()
    {
        static byte[] Solid(byte b, byte g, byte r, int count = 4)
        {
            var pixels = new byte[count * 4];
            for (var i = 0; i < count; i++)
            {
                pixels[i * 4] = b;
                pixels[i * 4 + 1] = g;
                pixels[i * 4 + 2] = r;
                pixels[i * 4 + 3] = 255;
            }
            return pixels;
        }

        Assert.Equal(200, QuickslotBrightness.ReadyLevelOfTemplate(Solid(20, 40, 200), 2, 2, 165)!.Value, 6); // red icon
        Assert.Null(QuickslotBrightness.ReadyLevelOfTemplate(Solid(5, 5, 5), 2, 2, 165)); // empty crop
        Assert.Null(QuickslotBrightness.ReadyLevelOfTemplate(Solid(230, 230, 230), 2, 2, 165)); // boxed during the flash
        Assert.Null(QuickslotBrightness.ReadyLevelOfTemplate(Solid(100, 100, 100, 3), 2, 2, 165)); // too few pixels
        Assert.Null(QuickslotBrightness.ReadyLevelOfTemplate([], 0, 2, 165));
    }

    [Fact]
    public void Golden_frames_flash_fade_then_used_at_once_with_the_ready_level_from_the_rest_frame()
    {
        const string rest = "10_720p_quickslots-at-rest_favorites-no-fatal.png";
        const string flash = "01_720p_quickslot-white-flash-R_no-boss-bar.png";
        const string fading = "11_720p_quickslot-white-flash-fading-R-F_favorites-no-fatal.png";
        var cell = GoldenCells.R720;
        var readyLevel = QuickslotBrightness.ReadyLevelOfTemplate(Crop(GoldenFrames.Load(rest), cell), cell.Width, cell.Height, 165);
        Assert.NotNull(readyLevel);

        var detector = new QuickslotReadyFlashDetector(new QuickslotWatchSource(
            new QuickslotWatchConfig([new WatchedQuickslotCell("r", cell, ReadyLevel: readyLevel)])));
        var events = new RecordingPublisher();
        var t = 0.0;
        void Feed(CapturedFrame frame) => detector.Process(Restamp(frame, t += 1.0 / 15), events);

        Feed(GoldenFrames.Load(rest));
        Feed(GoldenFrames.Load(flash));
        Feed(GoldenFrames.Load(fading));
        Feed(GoldenFrames.Load(fading));
        Assert.Equal(["r"], events.Events.OfType<SkillReady>().Select(e => e.SkillId));
        Assert.Empty(events.Events.OfType<SkillUsed>()); // the flash and its fade are not a use

        for (var i = 0; i < QuickslotWatchConfig.DefaultUsedFrames; i++)
        {
            Feed(Darkened(GoldenFrames.Load(rest), cell, 0.7));
        }
        Assert.Single(events.Events.OfType<SkillUsed>());
    }

    [Fact]
    public void Golden_frames_flash_fade_and_rest_are_not_a_use()
    {
        const string rest = "10_720p_quickslots-at-rest_favorites-no-fatal.png";
        var cell = GoldenCells.R720;
        var readyLevel = QuickslotBrightness.ReadyLevelOfTemplate(Crop(GoldenFrames.Load(rest), cell), cell.Width, cell.Height, 165);
        var detector = new QuickslotReadyFlashDetector(new QuickslotWatchSource(
            new QuickslotWatchConfig([new WatchedQuickslotCell("r", cell, ReadyLevel: readyLevel)])));
        var events = new RecordingPublisher();
        var names = new[]
        {
            rest, "01_720p_quickslot-white-flash-R_no-boss-bar.png", "11_720p_quickslot-white-flash-fading-R-F_favorites-no-fatal.png",
            rest, rest, rest, rest, rest, rest,
        };
        foreach (var frame in GoldenFrames.Sequence(names))
        {
            detector.Process(frame, events);
        }

        Assert.Single(events.Events.OfType<SkillReady>());
        Assert.Empty(events.Events.OfType<SkillUsed>());
    }

    [Fact]
    public void A_bright_icon_that_rests_above_the_re_arm_level_is_seen_used()
    {
        // Real 32 px cells from a 720p game, side by side: the icon at rest (grey 171), then before the flash, the
        // flash, its fade back to rest and the cooldown.
        var strip = GoldenFrames.Load(Path.Combine("..", "quickslot-bright-icon", "720p-flash-then-use.png"));
        var cell = new QuickslotBox(0, 0, 32, 32);
        CapturedFrame Tile(int index, double seconds) => new(
            32, 32, 32 * 4, Crop(strip, cell with { X = index * 32 }), TimeSpan.FromSeconds(seconds));

        var readyLevel = QuickslotBrightness.ReadyLevelOfTemplate(
            Crop(strip, cell), 32, 32, QuickslotWatchConfig.DefaultReadyThreshold);
        Assert.NotNull(readyLevel);
        var detector = new QuickslotReadyFlashDetector(new QuickslotWatchSource(
            new QuickslotWatchConfig([new WatchedQuickslotCell("a", cell, ReadyLevel: readyLevel)])));
        var events = new RecordingPublisher();
        for (var i = 1; i < strip.Width / 32; i++)
        {
            detector.Process(Tile(i, i * 0.15), events);
        }

        Assert.Single(events.Events.OfType<SkillReady>());
        Assert.Single(events.Events.OfType<SkillUsed>());
    }

    private static byte[] Crop(CapturedFrame frame, QuickslotBox box)
    {
        var result = new byte[box.Width * box.Height * 4];
        for (var y = 0; y < box.Height; y++)
        {
            frame.Pixels.Span.Slice((box.Y + y) * frame.Stride + box.X * 4, box.Width * 4).CopyTo(result.AsSpan(y * box.Width * 4));
        }
        return result;
    }

    private static CapturedFrame Restamp(CapturedFrame frame, double seconds) =>
        new(frame.Width, frame.Height, frame.Stride, frame.Pixels, TimeSpan.FromSeconds(seconds));

    private static CapturedFrame Darkened(CapturedFrame frame, QuickslotBox box, double factor)
    {
        var pixels = frame.Pixels.ToArray();
        for (var y = box.Y; y < box.Y + box.Height; y++)
        {
            for (var x = box.X; x < box.X + box.Width; x++)
            {
                var i = y * frame.Stride + x * 4;
                for (var c = 0; c < 3; c++)
                {
                    pixels[i + c] = (byte)(pixels[i + c] * factor);
                }
            }
        }
        return new CapturedFrame(frame.Width, frame.Height, frame.Stride, pixels, frame.Timestamp);
    }
}
