using MapleOverlay.Core.Events;
using MapleOverlay.Vision.Quickslot;

namespace MapleOverlay.Vision.Tests.Quickslot;

/// <summary>
/// Golden-frame sequences: the golden screenshots played in order as if they were consecutive captures.
/// </summary>
public class QuickslotGoldenSequenceTests
{
    // 720p
    private const string Flash720R = "01_720p_quickslot-white-flash-R_no-boss-bar.png";
    private const string Flash720F = "02_720p_quickslot-white-flash-F_no-boss-bar.png";
    private const string Cooldowns720 = "03_720p_boss-bar_buff-timers.png";
    private const string BlinkDark720A = "04_720p_quickslot-5s-blink-dark-R.png";
    private const string BlinkBright720A = "05_720p_quickslot-5s-blink-bright-R.png";
    private const string BlinkDark720B = "06_720p_quickslot-5s-blink-dark-R.png";
    private const string BlinkBright720B = "07_720p_quickslot-5s-blink-bright-R.png";
    private const string Rest720 = "10_720p_quickslots-at-rest_favorites-no-fatal.png";
    private const string Fading720RF = "11_720p_quickslot-white-flash-fading-R-F_favorites-no-fatal.png";

    // 1440p
    private const string BlinkBright1440E = "12_1440p_quickslot-5s-blink-bright-E_favorites-no-fatal.png";
    private const string BlinkDark1440E = "13_1440p_quickslot-5s-blink-dark-E_favorites-no-fatal.png";
    private const string Rest1440 = "14_1440p_quickslots-at-rest_favorites-no-fatal.png";
    private const string Flash1440RF = "15_1440p_quickslot-white-flash-R-F_favorites-no-fatal.png";

    private static QuickslotWatchConfig Config720(double? thresholdOverride = null, bool withFrameSize = false) => new(
        [
            new WatchedQuickslotCell("skill-e", GoldenCells.E720),
            new WatchedQuickslotCell("skill-r", GoldenCells.R720),
            new WatchedQuickslotCell("skill-f", GoldenCells.F720),
        ],
        thresholdOverride,
        expectedFrameWidth: withFrameSize ? 1280 : null,
        expectedFrameHeight: withFrameSize ? 720 : null);

    private static QuickslotWatchConfig Config1440() => new(
        [
            new WatchedQuickslotCell("skill-e", GoldenCells.E1440),
            new WatchedQuickslotCell("skill-r", GoldenCells.R1440),
            new WatchedQuickslotCell("skill-f", GoldenCells.F1440),
        ],
        expectedFrameWidth: 2560,
        expectedFrameHeight: 1440);

    private static List<SkillReady> Run(QuickslotWatchConfig config, params string[] files)
    {
        var detector = new QuickslotReadyFlashDetector(new QuickslotWatchSource(config));
        var publisher = new RecordingPublisher();
        foreach (var frame in GoldenFrames.Sequence(files))
        {
            detector.Process(frame, publisher);
        }
        return publisher.Events.OfType<SkillReady>().ToList(); // SkillSeenReady (up when watching starts) left out
    }

    private static TimeSpan FrameTime(int index) => TimeSpan.FromSeconds(1.0 / 15) * index;

    [Fact]
    public void White_ready_flash_on_R_publishes_SkillReady_once_at_the_flash_frame_720p()
    {
        var events = Run(Config720(), Rest720, Flash720R, Rest720);

        var e = Assert.Single(events);
        Assert.Equal("skill-r", e.SkillId);
        Assert.Equal(FrameTime(1), e.Timestamp);
    }

    [Fact]
    public void White_ready_flash_on_F_publishes_only_F_720p()
    {
        // In screenshot 02, R is on cooldown (dark) while F flashes.
        var events = Run(Config720(), Cooldowns720, Flash720F, Rest720);

        Assert.Equal(["skill-f"], events.Select(e => e.SkillId));
    }

    [Fact]
    public void A_flash_seen_only_while_fading_still_counts_720p()
    {
        // At 15 fps a capture may miss the peak; the fade (~195) is still well above the 5 s blink.
        var events = Run(Config720(), Rest720, Fading720RF, Rest720);

        Assert.Equal(["skill-r", "skill-f"], events.Select(e => e.SkillId));
    }

    [Fact]
    public void A_flash_spanning_several_frames_fires_once()
    {
        var events = Run(Config720(), Rest720, Flash720R, Flash720R, Flash720R, Rest720);

        Assert.Single(events);
    }

    [Fact]
    public void Peak_then_fade_fires_once()
    {
        // Screenshot 11 also has F fading, so watch R only here.
        var config = new QuickslotWatchConfig([new WatchedQuickslotCell("skill-r", GoldenCells.R720)]);

        var events = Run(config, Rest720, Flash720R, Fading720RF, Rest720);

        Assert.Single(events);
    }

    [Fact]
    public void Each_new_flash_after_returning_to_rest_fires_again()
    {
        var events = Run(Config720(), Rest720, Flash720R, Rest720, Flash720R, Rest720);

        Assert.Equal([FrameTime(1), FrameTime(3)], events.Select(e => e.Timestamp));
    }

    [Fact]
    public void Last_5s_blink_is_ignored_720p()
    {
        var events = Run(Config720(),
            Rest720, BlinkDark720A, BlinkBright720A, BlinkDark720B, BlinkBright720B,
            BlinkDark720A, BlinkBright720A, BlinkDark720B, BlinkBright720B, Rest720);

        Assert.Empty(events);
    }

    [Fact]
    public void Last_5s_blink_is_ignored_1440p()
    {
        var events = Run(Config1440(),
            Rest1440, BlinkDark1440E, BlinkBright1440E, BlinkDark1440E, BlinkBright1440E, Rest1440);

        Assert.Empty(events);
    }

    [Fact]
    public void Blink_then_ready_flash_fires_once_at_the_white_flash_720p()
    {
        var events = Run(Config720(),
            Cooldowns720, BlinkDark720A, BlinkBright720A, BlinkDark720B, BlinkBright720B, Flash720R, Rest720);

        var e = Assert.Single(events);
        Assert.Equal("skill-r", e.SkillId);
        Assert.Equal(FrameTime(5), e.Timestamp);
    }

    [Fact]
    public void White_ready_flash_on_R_and_F_fires_both_1440p()
    {
        var events = Run(Config1440(), Rest1440, Flash1440RF, Rest1440);

        Assert.Equal(["skill-r", "skill-f"], events.Select(e => e.SkillId));
        Assert.All(events, e => Assert.Equal(FrameTime(1), e.Timestamp));
    }

    [Fact]
    public void Blink_then_ready_flash_1440p()
    {
        var events = Run(Config1440(),
            Rest1440, BlinkDark1440E, BlinkBright1440E, BlinkDark1440E, Flash1440RF, Rest1440);

        Assert.Equal(["skill-r", "skill-f"], events.Select(e => e.SkillId));
    }

    [Fact]
    public void A_cell_already_flashing_when_watching_starts_does_not_fire_until_seen_at_rest()
    {
        Assert.Empty(Run(Config720(), Flash720R, Rest720));
        Assert.Single(Run(Config720(), Flash720R, Rest720, Flash720R));
    }

    [Fact]
    public void Frames_of_another_size_are_ignored()
    {
        // The 720p config with its calibrated client size, fed 1440p frames.
        var events = Run(Config720(withFrameSize: true), Rest1440, Flash1440RF, Rest1440);

        Assert.Empty(events);
    }

    [Fact]
    public void After_a_resolution_change_the_cell_must_be_seen_at_rest_again()
    {
        // 1440p frame in between disarms; the next 720p frame is a flash, so it must not fire.
        var events = Run(Config720(withFrameSize: true), Rest720, Rest1440, Flash720R, Rest720, Flash720R);

        Assert.Equal([FrameTime(4)], events.Select(e => e.Timestamp));
    }

    [Fact]
    public void Cells_outside_the_frame_are_skipped()
    {
        // 1440p boxes on 720p frames: R1440/F1440 lie outside a 1280x720 frame.
        var events = Run(Config1440WithoutSize(), Rest720, Flash720R, Rest720);

        Assert.Empty(events);

        static QuickslotWatchConfig Config1440WithoutSize() => new(
            [new WatchedQuickslotCell("skill-r", GoldenCells.R1440), new WatchedQuickslotCell("skill-f", GoldenCells.F1440)]);
    }

    [Fact]
    public void Threshold_override_replaces_the_default()
    {
        // 250 is above the 720p peak (~220), so nothing fires.
        Assert.Empty(Run(Config720(thresholdOverride: 250), Rest720, Flash720R, Rest720));

        // A (silly) override of 90 makes the bright blink phase (~96–100) count, proving the override is used.
        Assert.NotEmpty(Run(Config720(thresholdOverride: 90), BlinkDark720A, BlinkBright720A));
    }

    [Fact]
    public void Override_wins_over_a_calibrated_cell_threshold()
    {
        var config = new QuickslotWatchConfig(
            [new WatchedQuickslotCell("skill-r", GoldenCells.R720, ReadyThreshold: 150)], thresholdOverride: 250);

        Assert.Empty(Run(config, Rest720, Flash720R));
    }

    [Fact]
    public void Threshold_calibrated_from_the_players_captures_detects_the_flash_and_ignores_the_blink()
    {
        var notReady = new[] { Rest720, Cooldowns720, BlinkDark720A, BlinkBright720A, BlinkDark720B, BlinkBright720B }
            .Select(f => GoldenFrames.Load(f));
        var flash = new[] { GoldenFrames.Load(Flash720R) };

        var calibration = ReadyFlashCalibrator.Calibrate(GoldenCells.R720, notReady, flash);

        Assert.True(calibration.IsReliable);
        Assert.InRange(calibration.Threshold, 140, 180);
        var config = new QuickslotWatchConfig(
            [new WatchedQuickslotCell("skill-r", GoldenCells.R720, calibration.Threshold)]);

        Assert.Empty(Run(config, Rest720, BlinkDark720A, BlinkBright720A, BlinkDark720B, BlinkBright720B, Rest720));
        Assert.Single(Run(config, BlinkDark720A, BlinkBright720A, Flash720R, Fading720RF, Rest720));
    }

    [Fact]
    public void Threshold_calibrated_without_flash_captures_falls_back_to_a_safe_level_1440p()
    {
        var notReady = new[] { Rest1440, BlinkBright1440E, BlinkDark1440E }.Select(f => GoldenFrames.Load(f));

        var calibration = ReadyFlashCalibrator.Calibrate(GoldenCells.E1440, notReady);

        Assert.True(calibration.IsReliable);
        Assert.Equal(QuickslotWatchConfig.DefaultReadyThreshold, calibration.Threshold);
        Assert.Null(calibration.MinReadyFlash);
    }

    [Theory]
    // Brightness measured on the cells matches the notes in tests/fixtures/screenshots/README.md.
    [InlineData(Rest720, "R720", 105, 140)]
    [InlineData(BlinkDark720A, "R720", 55, 80)]
    [InlineData(BlinkBright720A, "R720", 85, 110)]
    [InlineData(Flash720R, "R720", 205, 255)]
    [InlineData(Flash720F, "F720", 205, 255)]
    [InlineData(Fading720RF, "R720", 185, 210)]
    [InlineData(Rest1440, "E1440", 105, 140)]
    [InlineData(BlinkDark1440E, "E1440", 50, 70)]
    [InlineData(BlinkBright1440E, "E1440", 90, 110)]
    [InlineData(Flash1440RF, "R1440", 235, 255)]
    public void Golden_cell_brightness_matches_the_fixture_notes(string file, string cell, double min, double max)
    {
        var box = cell switch
        {
            "R720" => GoldenCells.R720,
            "F720" => GoldenCells.F720,
            "E1440" => GoldenCells.E1440,
            "R1440" => GoldenCells.R1440,
            _ => throw new ArgumentException(cell),
        };

        Assert.InRange(QuickslotBrightness.MeanGrey(GoldenFrames.Load(file), box), min, max);
    }
}
