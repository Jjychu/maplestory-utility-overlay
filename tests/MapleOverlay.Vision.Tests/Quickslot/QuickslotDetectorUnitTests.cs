using MapleOverlay.Core.Calibration;
using MapleOverlay.Core.Detection;
using MapleOverlay.Core.Events;
using MapleOverlay.Vision.BossBar;
using MapleOverlay.Vision.Quickslot;

namespace MapleOverlay.Vision.Tests.Quickslot;

/// <summary>Synthetic frames: a small image where each test paints cells to a chosen grey level.</summary>
public class QuickslotDetectorUnitTests
{
    private const int Width = 40;
    private const int Height = 20;
    private static readonly QuickslotBox CellA = new(2, 2, 8, 8);
    private static readonly QuickslotBox CellB = new(20, 2, 8, 8);

    private static CapturedFrame Frame(double seconds, params (QuickslotBox Box, byte Grey)[] cells)
    {
        // Stride padded past the row to check the detector honours it.
        const int stride = Width * 4 + 12;
        var pixels = new byte[stride * Height];
        foreach (var (box, grey) in cells)
        {
            for (var y = box.Y; y < box.Y + box.Height; y++)
            {
                for (var x = box.X; x < box.X + box.Width; x++)
                {
                    var i = y * stride + x * 4;
                    pixels[i] = pixels[i + 1] = pixels[i + 2] = grey;
                    pixels[i + 3] = 255;
                }
            }
        }
        return new CapturedFrame(Width, Height, stride, pixels, TimeSpan.FromSeconds(seconds));
    }

    [Fact]
    public void MeanGrey_of_a_flat_grey_cell_is_that_grey_and_ignores_pixels_outside_the_box()
    {
        var frame = Frame(0, (CellA, 200), (CellB, 50));

        Assert.Equal(200, QuickslotBrightness.MeanGrey(frame, CellA), 3);
        Assert.Equal(50, QuickslotBrightness.MeanGrey(frame, CellB), 3);
    }

    [Fact]
    public void MeanGrey_uses_luma_weights()
    {
        var pixels = new byte[4];
        pixels[2] = 255; // pure red, BGRA
        var frame = new CapturedFrame(1, 1, 4, pixels, TimeSpan.Zero);

        Assert.Equal(0.299 * 255, QuickslotBrightness.MeanGrey(frame, new QuickslotBox(0, 0, 1, 1)), 3);
    }

    [Fact]
    public void MeanGrey_rejects_a_box_outside_the_frame()
    {
        Assert.Throws<ArgumentOutOfRangeException>(
            () => QuickslotBrightness.MeanGrey(Frame(0), new QuickslotBox(35, 0, 8, 8)));
    }

    [Fact]
    public void Hysteresis_band_does_not_re_arm()
    {
        var detector = new QuickslotReadyFlashDetector(new QuickslotWatchSource(
            new QuickslotWatchConfig([new WatchedQuickslotCell("a", CellA)])));
        var events = new RecordingPublisher();

        // Default threshold 180, re-arm below 165.
        foreach (var (t, grey) in new (double, byte)[] { (0, 120), (1, 230), (2, 170), (3, 182), (4, 160), (5, 230) })
        {
            detector.Process(Frame(t, (CellA, grey)), events);
        }

        Assert.Equal(
            [TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(5)],
            events.Events.Cast<SkillReady>().Select(e => e.Timestamp));
    }

    private static List<(double Seconds, bool Skipped)> Flashes(params byte[] greys)
    {
        var detector = new QuickslotReadyFlashDetector(new QuickslotWatchSource(
            new QuickslotWatchConfig([new WatchedQuickslotCell("a", CellA, ReadyLevel: 120)])));
        var events = new RecordingPublisher();
        for (var t = 0; t < greys.Length; t++)
        {
            detector.Process(Frame(t, (CellA, greys[t])), events);
        }
        return events.Events.OfType<SkillReady>().Select(e => (e.Timestamp.TotalSeconds, e.Skipped)).ToList();
    }

    [Fact]
    public void A_flash_after_a_cooldown_is_not_a_skip_and_one_without_it_is()
    {
        // Cooldown (dark), flash, at rest, flash again with no cooldown between.
        Assert.Equal([(2, false), (4, true)], Flashes(60, 60, 230, 120, 230));
        // One dark frame is a key press, not a cooldown.
        Assert.Equal([(2, true)], Flashes(120, 60, 230));
    }

    [Fact]
    public void A_flash_that_restarts_while_fading_fires_again_as_a_skip()
    {
        Assert.Equal([(1, true), (3, true)], Flashes(120, 230, 200, 240, 210, 120));
        // Rising over several frames and fading is one flash.
        Assert.Equal([(1, true)], Flashes(120, 185, 215, 240, 225, 200, 185, 170, 120));
    }

    [Fact]
    public void Calibrated_cell_threshold_is_used_per_cell()
    {
        var detector = new QuickslotReadyFlashDetector(new QuickslotWatchSource(new QuickslotWatchConfig(
        [
            new WatchedQuickslotCell("a", CellA, ReadyThreshold: 150),
            new WatchedQuickslotCell("b", CellB),
        ])));
        var events = new RecordingPublisher();

        detector.Process(Frame(0, (CellA, 100), (CellB, 100)), events);
        detector.Process(Frame(1, (CellA, 160), (CellB, 160)), events);

        Assert.Equal(["a"], events.Events.Cast<SkillReady>().Select(e => e.SkillId));
    }

    [Fact]
    public void Swapping_the_config_applies_from_the_next_frame_and_keeps_unchanged_cells_armed()
    {
        var source = new QuickslotWatchSource(new QuickslotWatchConfig([new WatchedQuickslotCell("a", CellA)]));
        var detector = new QuickslotReadyFlashDetector(source);
        var events = new RecordingPublisher();

        detector.Process(Frame(0, (CellA, 100), (CellB, 100)), events);
        source.Current = new QuickslotWatchConfig(
            [new WatchedQuickslotCell("a", CellA), new WatchedQuickslotCell("b", CellB)]);
        detector.Process(Frame(1, (CellA, 230), (CellB, 230)), events);

        // "a" stayed armed; "b" is new and hasn't been seen at rest yet.
        Assert.Equal(["a"], events.Events.Cast<SkillReady>().Select(e => e.SkillId));

        detector.Process(Frame(2, (CellA, 100), (CellB, 100)), events);
        source.Current = QuickslotWatchConfig.Empty;
        detector.Process(Frame(3, (CellA, 230), (CellB, 230)), events);

        Assert.Single(events.Events);
    }

    [Fact]
    public void Moving_a_cell_resets_its_state()
    {
        var source = new QuickslotWatchSource(new QuickslotWatchConfig([new WatchedQuickslotCell("a", CellA)]));
        var detector = new QuickslotReadyFlashDetector(source);
        var events = new RecordingPublisher();

        detector.Process(Frame(0, (CellA, 100), (CellB, 230)), events);
        source.Current = new QuickslotWatchConfig([new WatchedQuickslotCell("a", CellB)]);
        detector.Process(Frame(1, (CellA, 100), (CellB, 230)), events);

        Assert.Empty(events.Events);
    }

    [Fact]
    public void Declares_the_quickslot_region_only()
    {
        var detector = new QuickslotReadyFlashDetector(new QuickslotWatchSource());

        Assert.Equal("quickslot-ready-flash", detector.Id);
        Assert.Equal([KnownRegions.Quickslots], detector.CalibrationRequirements.Regions.Select(r => r.RegionId));
        Assert.Empty(detector.CalibrationRequirements.Icons);
    }

    [Fact]
    public void Config_rejects_bad_input()
    {
        Assert.Throws<ArgumentException>(() => new QuickslotWatchConfig(
            [new WatchedQuickslotCell("a", CellA), new WatchedQuickslotCell("a", CellB)]));
        Assert.Throws<ArgumentException>(() => new QuickslotWatchConfig(
            [new WatchedQuickslotCell(" ", CellA)]));
        Assert.Throws<ArgumentException>(() => new QuickslotWatchConfig(
            [new WatchedQuickslotCell("a", new QuickslotBox(0, 0, 0, 8))]));
        Assert.Throws<ArgumentOutOfRangeException>(() => new QuickslotWatchConfig(
            [new WatchedQuickslotCell("a", CellA, ReadyThreshold: 300)]));
        Assert.Throws<ArgumentOutOfRangeException>(() => new QuickslotWatchConfig([], thresholdOverride: 0));
        Assert.Throws<ArgumentOutOfRangeException>(() => new QuickslotWatchConfig([], rearmMargin: -1));
        Assert.Throws<ArgumentException>(() => new QuickslotWatchConfig([], expectedFrameWidth: 1280));
        Assert.Throws<ArgumentOutOfRangeException>(
            () => new QuickslotWatchConfig([], expectedFrameWidth: 0, expectedFrameHeight: 720));
    }

    [Fact]
    public void Config_rejects_bad_used_settings()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new QuickslotWatchConfig([], usedDropShare: 0));
        Assert.Throws<ArgumentOutOfRangeException>(() => new QuickslotWatchConfig([], usedDropShare: 1));
        Assert.Throws<ArgumentOutOfRangeException>(() => new QuickslotWatchConfig([], usedDropShare: double.NaN));
        Assert.Throws<ArgumentOutOfRangeException>(() => new QuickslotWatchConfig([], usedFrames: 0));
        var config = new QuickslotWatchConfig([]);
        Assert.Equal(QuickslotWatchConfig.DefaultUsedDropShare, config.UsedDropShare);
        Assert.Equal(QuickslotWatchConfig.DefaultUsedFrames, config.UsedFrames);
    }

    [Fact]
    public void MeanValue_takes_each_pixels_brightest_channel()
    {
        var pixels = new byte[8];
        pixels[2] = 200; // red, BGRA
        pixels[4] = 100; // blue
        pixels[5] = 50;
        var frame = new CapturedFrame(2, 1, 8, pixels, TimeSpan.Zero);

        Assert.Equal(150, QuickslotBrightness.MeanValue(frame, new QuickslotBox(0, 0, 2, 1)), 6);
        Assert.Equal(120, QuickslotBrightness.MeanValue(Frame(0, (CellA, 120)), CellA), 6);
    }

    // Levels from a recording of the game: a ready cell at rest ~140, the white flash ~240 fading back,
    // a used cell (cooldown overlay) 16-37 % darker, the key-press highlight a brief brightening.
    // Cells already up when watching starts are reported with SkillSeenReady (tested on their own); left out here.
    private static List<IOverlayEvent> Run(QuickslotReadyFlashDetector detector, params byte[] levels)
    {
        var events = new RecordingPublisher();
        for (var i = 0; i < levels.Length; i++)
        {
            detector.Process(Frame(i, (CellA, levels[i]), (CellB, 140)), events);
        }
        return events.Events.Where(e => e is not SkillSeenReady).ToList();
    }

    private static List<IOverlayEvent> RunAll(QuickslotReadyFlashDetector detector, params byte[] levels)
    {
        var events = new RecordingPublisher();
        for (var i = 0; i < levels.Length; i++)
        {
            detector.Process(Frame(i, (CellA, levels[i]), (CellB, 140)), events);
        }
        return events.Events;
    }

    [Fact]
    public void A_cell_up_when_watching_starts_is_reported_once_and_its_use_is_seen()
    {
        var events = RunAll(UseDetector(), 140, 140, 140, 140, 140, 100, 100, 100, 140, 140);

        Assert.Equal(
            [new SkillSeenReady("a", TimeSpan.FromSeconds(2)), new SkillSeenReady("b", TimeSpan.FromSeconds(2)), new SkillUsed("a", TimeSpan.FromSeconds(6))],
            events);
    }

    [Fact]
    public void A_cell_already_cooling_when_watching_starts_is_not_reported_and_alerts_at_its_flash()
    {
        var detector = new QuickslotReadyFlashDetector(new QuickslotWatchSource(
            new QuickslotWatchConfig([new WatchedQuickslotCell("a", CellA, ReadyLevel: 140)])));
        var events = new RecordingPublisher();
        byte[] levels = [100, 100, 100, 100, 240, 180, 140];
        for (var i = 0; i < levels.Length; i++)
        {
            detector.Process(Frame(i, (CellA, levels[i])), events);
        }

        Assert.Equal([new SkillReady("a", TimeSpan.FromSeconds(4))], events.Events);
    }

    private static QuickslotReadyFlashDetector FightDetector(BossFightTracker fight) => new(
        new QuickslotWatchSource(new QuickslotWatchConfig(
            [new WatchedQuickslotCell("a", CellA, ReadyLevel: 140), new WatchedQuickslotCell("b", CellB, ReadyLevel: 140)])),
        fight: fight);

    private static string Described(IOverlayEvent evt)
    {
        var look = Assert.IsType<SkillsUpAtFightStart>(evt);
        return $"{look.Timestamp.TotalSeconds}: up {string.Join(" ", look.Up.Order())}; not up {string.Join(" ", look.NotUp.Order())}".Replace("up ;", "up;").TrimEnd();
    }

    private static void StartFight(BossFightTracker fight, double at)
    {
        fight.Update(TimeSpan.FromSeconds(at), barSeen: true, uiHidden: false);
        Assert.Equal(BossFightChange.Started, fight.Update(TimeSpan.FromSeconds(at + 1), barSeen: true, uiHidden: false));
    }

    /// <summary>Feeds cell A the given levels (B at rest) from <paramref name="from"/> seconds on, one a second.</summary>
    private static void Feed(QuickslotReadyFlashDetector detector, RecordingPublisher events, double from, params byte[] levels)
    {
        for (var i = 0; i < levels.Length; i++)
        {
            detector.Process(Frame(from + i, (CellA, levels[i]), (CellB, 140)), events);
        }
    }

    [Fact]
    public void A_cell_up_when_a_fight_starts_is_reported_up_even_after_a_use_was_seen_and_its_next_use_is_seen()
    {
        var fight = new BossFightTracker();
        var detector = FightDetector(fight);
        var events = new RecordingPublisher();
        Feed(detector, events, 0, 140, 140, 140, 100, 100, 100, 140, 140); // a use seen (a screen fade, say), and no flash after
        Assert.Contains(new SkillUsed("a", TimeSpan.FromSeconds(4)), events.Events);
        events.Events.Clear();

        StartFight(fight, 8);
        Feed(detector, events, 10, 140, 140, 140);
        Assert.Equal("12: up a b; not up", Described(Assert.Single(events.Events)));

        Feed(detector, events, 13, 100, 100);
        Assert.Equal(new SkillUsed("a", TimeSpan.FromSeconds(14)), events.Events[^1]);
    }

    [Fact]
    public void A_cell_thought_ready_but_cooling_when_a_fight_starts_is_reported_not_up()
    {
        var fight = new BossFightTracker();
        var detector = FightDetector(fight);
        var events = new RecordingPublisher();
        Feed(detector, events, 0, 140, 140, 140); // found up: thought ready
        events.Events.Clear();

        StartFight(fight, 3);
        Feed(detector, events, 5, 100, 100, 100, 100); // its use wasn't seen

        Assert.Equal("7: up b; not up a", Described(Assert.Single(events.Events))); // no SkillUsed either
    }

    [Fact]
    public void A_flash_as_the_fight_starts_alerts_as_usual_and_the_cell_is_judged_once_it_has_faded()
    {
        var fight = new BossFightTracker();
        var detector = FightDetector(fight);
        var events = new RecordingPublisher();
        Feed(detector, events, 0, 100, 100, 100); // cooling
        events.Events.Clear();

        StartFight(fight, 3);
        Feed(detector, events, 5, 240, 200, 140, 140, 140);

        Assert.Equal(2, events.Events.Count);
        Assert.Equal(new SkillReady("a", TimeSpan.FromSeconds(5)), events.Events[0]);
        Assert.Equal("9: up a b; not up", Described(events.Events[1]));
    }

    [Fact]
    public void The_look_is_once_per_fight_and_not_for_a_detector_built_during_one()
    {
        var fight = new BossFightTracker();
        var detector = FightDetector(fight);
        var events = new RecordingPublisher();
        StartFight(fight, 0);
        Feed(detector, events, 2, 140, 140, 140, 140, 140, 140, 140);
        Assert.Single(events.Events.OfType<SkillsUpAtFightStart>());

        var rebuilt = FightDetector(fight);
        var later = new RecordingPublisher();
        Feed(rebuilt, later, 9, 140, 140, 140, 140, 140);
        Assert.Empty(later.Events.OfType<SkillsUpAtFightStart>());
    }

    /// <summary>A skill that is only recorded, flashing as the fight starts, beside one that alerts.</summary>
    [Fact]
    public void A_cell_that_is_only_recorded_neither_delays_the_look_nor_is_in_it_and_its_use_is_still_seen()
    {
        List<IOverlayEvent> Events(bool recorded)
        {
            var fight = new BossFightTracker();
            var alerting = new WatchedQuickslotCell("b", CellB, ReadyLevel: 140);
            var detector = new QuickslotReadyFlashDetector(new QuickslotWatchSource(new QuickslotWatchConfig(
                recorded ? [new WatchedQuickslotCell("a", CellA, ReadyLevel: 140, RecordOnly: true), alerting] : [alerting])), fight: fight);
            var events = new RecordingPublisher();
            Feed(detector, events, 0, 140, 140, 140, 100, 100, 100, 140, 140); // a's use, then no flash (a screen fade, say)
            StartFight(fight, 8);
            Feed(detector, events, 10, 240, 200, 140, 140, 140, 100, 100);
            return events.Events;
        }

        var with = Events(recorded: true);

        Assert.Equal(Events(recorded: false).Select(e => $"{e}"), with.Where(e => e is not (SkillReady or SkillUsed or SkillSeenReady { SkillId: "a" })).Select(e => $"{e}"));
        var look = Assert.Single(with.OfType<SkillsUpAtFightStart>());
        Assert.Equal((12, "b"), (look.Timestamp.TotalSeconds, Assert.Single(look.Up)));
        Assert.Empty(look.NotUp);
        Assert.Equal([4, 16], with.OfType<SkillUsed>().Where(e => e.SkillId == "a").Select(e => e.Timestamp.TotalSeconds));
    }

    [Fact]
    public void With_only_recorded_cells_there_is_no_look_to_report_and_one_that_is_up_is_known_to_be()
    {
        var fight = new BossFightTracker();
        var detector = new QuickslotReadyFlashDetector(new QuickslotWatchSource(new QuickslotWatchConfig(
            [new WatchedQuickslotCell("a", CellA, ReadyLevel: 140, RecordOnly: true)])), fight: fight);
        var events = new RecordingPublisher();
        Feed(detector, events, 0, 140, 140, 140, 100, 100, 100, 140, 140); // taken for a use, but it is up
        StartFight(fight, 8);
        Feed(detector, events, 10, 140, 140, 140, 100, 100);

        Assert.Empty(events.Events.OfType<SkillsUpAtFightStart>());
        Assert.Equal([4, 14], events.Events.OfType<SkillUsed>().Select(e => e.Timestamp.TotalSeconds));
    }

    [Fact]
    public void Two_skills_on_one_cell_are_each_reported_under_their_own_id()
    {
        var detector = new QuickslotReadyFlashDetector(new QuickslotWatchSource(new QuickslotWatchConfig(
            [new WatchedQuickslotCell("a", CellA), new WatchedQuickslotCell("a2", CellA, RecordOnly: true)])));
        var events = new RecordingPublisher();

        Feed(detector, events, 0, 120, 240, 150, 140, 100, 100);

        Assert.Equal(["a", "a2"], events.Events.OfType<SkillReady>().Select(e => e.SkillId));
        Assert.Equal(["a", "a2"], events.Events.OfType<SkillUsed>().Select(e => e.SkillId));
    }

    [Fact]
    public void A_cell_never_judged_is_reported_not_up_after_a_while()
    {
        var fight = new BossFightTracker();
        var detector = FightDetector(fight);
        var events = new RecordingPublisher();
        StartFight(fight, 0);
        for (var i = 0; i < 40; i++)
        {
            // A at its flash level every frame, a tenth of a second apart (a flash that won't fade, say)
            detector.Process(Frame(2 + i * 0.1, (CellA, 240), (CellB, 140)), events);
        }

        var look = Assert.Single(events.Events.OfType<SkillsUpAtFightStart>());
        Assert.Equal(["b"], look.Up);
        Assert.Equal(["a"], look.NotUp);
        Assert.InRange(look.Timestamp.TotalSeconds, 3.4, 3.7);
    }

    private static QuickslotReadyFlashDetector UseDetector() => new(new QuickslotWatchSource(
        new QuickslotWatchConfig([new WatchedQuickslotCell("a", CellA), new WatchedQuickslotCell("b", CellB)])));

    [Fact]
    public void A_ready_cell_that_goes_dark_for_a_few_frames_publishes_SkillUsed_once()
    {
        var events = Run(UseDetector(), 120, 240, 200, 150, 140, 140, 100, 100, 100, 100, 100, 140, 100, 100, 100, 100);

        Assert.Equal(new IOverlayEvent[]
        {
            new SkillReady("a", TimeSpan.FromSeconds(1)),
            new SkillUsed("a", TimeSpan.FromSeconds(7)), // the second dark frame in a row
        }, events);
    }

    [Fact]
    public void A_single_dark_frame_does_not_count_but_the_cell_is_still_watched()
    {
        var detector = UseDetector();
        var events = Run(detector, 120, 240, 150, 140, 100, 140, 100, 140, 140, 100, 140);
        Assert.Equal([new SkillReady("a", TimeSpan.FromSeconds(1))], events);

        events = Run(detector, 140, 100, 100);
        Assert.Equal([new SkillUsed("a", TimeSpan.FromSeconds(2))], events);
    }

    [Fact]
    public void The_last_5s_blink_and_a_cooldown_before_the_flash_never_count()
    {
        // On cooldown, blinking dim/rest, then dark for a long time: never ready, so never used.
        var events = Run(UseDetector(), 100, 80, 140, 80, 140, 80, 80, 80, 80, 80, 140, 80, 80, 80);
        Assert.Empty(events);
    }

    [Fact]
    public void A_slight_darkening_is_not_a_use()
    {
        var events = Run(UseDetector(), 120, 240, 150, 140, 128, 128, 128, 128, 128);
        Assert.Equal([new SkillReady("a", TimeSpan.FromSeconds(1))], events);
    }

    [Fact]
    public void The_key_press_highlight_before_the_use_does_not_hide_it()
    {
        var events = Run(UseDetector(), 120, 240, 150, 140, 170, 170, 100, 100, 100);
        Assert.Equal(new SkillUsed("a", TimeSpan.FromSeconds(7)), events.OfType<SkillUsed>().Single());
    }

    [Fact]
    public void A_used_cell_needs_a_new_flash_before_it_can_be_used_again()
    {
        var events = Run(UseDetector(), 120, 240, 150, 140, 100, 100, 100, 140, 100, 100, 100, 240, 150, 140, 100, 100, 100);
        Assert.Equal(
            [TimeSpan.FromSeconds(5), TimeSpan.FromSeconds(15)],
            events.OfType<SkillUsed>().Select(e => e.Timestamp));
        Assert.Equal(2, events.OfType<SkillReady>().Count());
    }

    [Fact]
    public void The_frame_count_and_darkening_are_configurable()
    {
        var detector = new QuickslotReadyFlashDetector(new QuickslotWatchSource(new QuickslotWatchConfig(
            [new WatchedQuickslotCell("a", CellA)], usedDropShare: 0.05, usedFrames: 1)));

        var events = Run(detector, 120, 240, 150, 146, 130); // 5 % darker for a single frame
        Assert.Equal(new SkillUsed("a", TimeSpan.FromSeconds(4)), events.OfType<SkillUsed>().Single());
    }

    [Fact]
    public void A_resolution_change_forgets_that_the_cell_was_ready()
    {
        var detector = new QuickslotReadyFlashDetector(new QuickslotWatchSource(new QuickslotWatchConfig(
            [new WatchedQuickslotCell("a", CellA)], expectedFrameWidth: Width, expectedFrameHeight: Height)));
        var events = new RecordingPublisher();
        foreach (var (t, grey) in new (double, byte)[] { (0, 120), (1, 240), (2, 150), (3, 140) })
        {
            detector.Process(Frame(t, (CellA, grey)), events);
        }
        detector.Process(new CapturedFrame(10, 10, 40, new byte[400], TimeSpan.FromSeconds(4)), events);
        foreach (var (t, grey) in new (double, byte)[] { (5, 140), (6, 100), (7, 100), (8, 100), (9, 100) })
        {
            detector.Process(Frame(t, (CellA, grey)), events);
        }

        Assert.Empty(events.Events.OfType<SkillUsed>());
    }

    [Fact]
    public void ThresholdFor_prefers_override_then_calibrated_then_default()
    {
        var calibrated = new WatchedQuickslotCell("a", CellA, ReadyThreshold: 160);
        var uncalibrated = new WatchedQuickslotCell("b", CellB);

        Assert.Equal(160, new QuickslotWatchConfig([calibrated]).ThresholdFor(calibrated));
        Assert.Equal(QuickslotWatchConfig.DefaultReadyThreshold, new QuickslotWatchConfig([uncalibrated]).ThresholdFor(uncalibrated));
        Assert.Equal(200, new QuickslotWatchConfig([calibrated], thresholdOverride: 200).ThresholdFor(calibrated));
    }

    [Fact]
    public void Calibrator_uses_the_midpoint_between_not_ready_and_flash()
    {
        var result = ReadyFlashCalibrator.Calibrate([110, 70, 98], [230, 200]);

        Assert.Equal(155, result.Threshold);
        Assert.True(result.IsReliable);
        Assert.Equal(110, result.MaxNotReady);
        Assert.Equal(200, result.MinReadyFlash);
    }

    [Fact]
    public void Calibrator_flags_flash_samples_too_close_to_rest()
    {
        var result = ReadyFlashCalibrator.Calibrate([180], [200]);

        Assert.False(result.IsReliable);
    }

    [Fact]
    public void Calibrator_without_flash_samples_stays_above_a_bright_resting_icon()
    {
        Assert.Equal(190, ReadyFlashCalibrator.Calibrate([150]).Threshold);
        Assert.Equal(QuickslotWatchConfig.DefaultReadyThreshold, ReadyFlashCalibrator.Calibrate([100]).Threshold);
        Assert.False(ReadyFlashCalibrator.Calibrate([220]).IsReliable);
    }

    [Fact]
    public void Calibrator_rejects_bad_samples()
    {
        Assert.Throws<ArgumentException>(() => ReadyFlashCalibrator.Calibrate([]));
        Assert.Throws<ArgumentOutOfRangeException>(() => ReadyFlashCalibrator.Calibrate([300]));
        Assert.Throws<ArgumentOutOfRangeException>(() => ReadyFlashCalibrator.Calibrate([100], [double.NaN]));
    }
}
