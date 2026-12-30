using MapleOverlay.Calibration;
using MapleOverlay.Core.Detection;
using MapleOverlay.Core.Events;
using MapleOverlay.Vision.BossBar;
using MapleOverlay.Vision.Quickslot;
using MapleOverlay.Vision.Tests.Quickslot;

namespace MapleOverlay.Vision.Tests.BossBar;

public class BossHpBarDetectorTests
{
    private const string Red99 = "30_1080p-ideal_boss-bar-red-99pct.png";
    private const string Red1 = "31_1080p-ideal_boss-bar-red-1pct.png";
    private const string PinkCovered = "32_720p_boss-bar-pink_portrait-covered.png";
    private const string CutsceneA = "33_1080p-ideal_cutscene-a_no-ui.png";
    private const string CutsceneB = "34_1080p-ideal_cutscene-b_no-ui.png";
    private const string AfterCutscene = "35_1080p-ideal_after-cutscene_no-boss-bar.png";

    [Theory]
    [InlineData("03_720p_boss-bar_buff-timers.png", 1.0)]
    [InlineData("09_1440p_boss-bar_buff-timers.png", 2.0)]
    [InlineData(Red99, 1.0)]
    [InlineData(Red1, 1.0)]
    [InlineData(PinkCovered, 1.0)]
    public void Finds_the_bar_by_its_right_end(string file, double scale)
    {
        var sighting = See(GoldenFrames.Load(file), scale);

        Assert.NotNull(sighting);
        Assert.Equal(BossBarCue.RightEnd, sighting.Value.Cue);
    }

    [Theory]
    [InlineData("03_720p_boss-bar_buff-timers.png", 1.0)]
    [InlineData("09_1440p_boss-bar_buff-timers.png", 2.0)]
    [InlineData(Red99, 1.0)]
    [InlineData(Red1, 1.0)]
    public void Finds_the_bar_by_its_portrait_when_the_right_end_is_covered(string file, double scale)
    {
        var frame = GoldenFrames.Load(file);
        var covered = Paint(frame, frame.Width / 2 + 40, 0, frame.Width, frame.Height / 5, 30);

        var sighting = See(covered, scale);

        Assert.NotNull(sighting);
        Assert.Equal(BossBarCue.Portrait, sighting.Value.Cue);
    }

    [Fact]
    public void The_time_until_a_fight_ends_runs_on_while_the_game_is_minimized()
    {
        static TimeSpan S(double seconds) => TimeSpan.FromSeconds(seconds);
        var tracker = new BossFightTracker();
        tracker.Update(S(0), barSeen: true, uiHidden: false);
        Assert.Equal(BossFightChange.None, tracker.Unseen(S(20))); // no fight yet
        tracker.Update(S(21), true, false);
        Assert.Equal(BossFightChange.Started, tracker.Update(S(21.5), true, false));

        tracker.Update(S(25), false, false);
        Assert.Equal(BossFightChange.None, tracker.Unseen(S(35)));
        tracker.Update(S(36), true, false); // back in time
        Assert.Equal(TimeSpan.Zero, tracker.Missing);

        Assert.Equal(BossFightChange.None, tracker.Unseen(S(50)));
        Assert.Equal(BossFightChange.Ended, tracker.Unseen(S(51)));
        Assert.False(tracker.InFight);
    }

    [Fact]
    public void A_bar_covered_on_both_ends_is_not_found()
    {
        var frame = GoldenFrames.Load(PinkCovered);
        var covered = Paint(frame, frame.Width / 2 + 40, 0, frame.Width, frame.Height / 5, 30);

        Assert.Null(See(covered, 1.0));
    }

    public static TheoryData<string, double> FramesWithoutABossBar()
    {
        var data = new TheoryData<string, double>();
        foreach (var path in Directory.GetFiles(FixtureDir(), "*.png"))
        {
            var name = Path.GetFileName(path);
            if (name.Contains("_boss-bar", StringComparison.Ordinal) || name.Contains("_boss-bind", StringComparison.Ordinal))
            {
                continue;
            }
            var frame = GoldenFrames.Load(name);
            // Default UI scales by height / 768 (not a whole number at 1080 and 1440); Ideal by whole steps of 720.
            var scale = name.Contains("default", StringComparison.Ordinal) ? Math.Max(1, frame.Height / 768.0) : Math.Max(1, frame.Height / 720);
            data.Add(name, scale);
        }
        return data;
    }

    [Theory]
    [MemberData(nameof(FramesWithoutABossBar))]
    public void Finds_nothing_where_there_is_no_boss_bar(string file, double scale)
    {
        Assert.Null(See(GoldenFrames.Load(file), scale));
    }

    [Fact]
    public void A_fight_starts_after_half_a_second_of_the_bar()
    {
        var detector = Detector1080();
        var events = new RecordingPublisher();

        detector.Process(At(Red99, 0.0), events);
        detector.Process(At(Red99, 0.4), events);
        Assert.Empty(events.Events);

        detector.Process(At(Red99, 0.5), events);
        detector.Process(At(Red1, 0.6), events);

        var started = Assert.Single(events.Events);
        Assert.Equal(new BossFightStarted(TimeSpan.FromSeconds(0.5)), started);
        Assert.True(detector.Tracker.InFight);
    }

    [Fact]
    public void A_cutscene_does_not_end_the_fight_but_15_seconds_of_play_without_the_bar_does()
    {
        var detector = Detector1080();
        var events = new RecordingPublisher();
        var t = 0.0;
        for (; t <= 1.0; t += 0.1)
        {
            detector.Process(At(Red99, t), events);
        }
        Assert.IsType<BossFightStarted>(Assert.Single(events.Events));

        // A minute of cutscene: the quickslot bar is gone, so none of it counts.
        for (var end = t + 60; t < end; t += 0.1)
        {
            detector.Process(At(t % 2 < 1 ? CutsceneA : CutsceneB, t), events);
        }
        Assert.True(detector.UiHidden);
        Assert.Single(events.Events);

        // The UI is back but the next bar isn't yet: 14 s doesn't end the fight.
        var uiBack = t;
        for (; t < uiBack + 14; t += 0.1)
        {
            detector.Process(At(AfterCutscene, t), events);
        }
        Assert.False(detector.UiHidden);
        Assert.Single(events.Events);

        for (; t < uiBack + 16; t += 0.1)
        {
            detector.Process(At(AfterCutscene, t), events);
        }
        Assert.IsType<BossFightEnded>(events.Events[^1]);
        Assert.Equal(2, events.Events.Count);
        Assert.False(detector.Tracker.InFight);
    }

    [Fact]
    public void The_end_wait_is_the_players_choice_within_its_limits()
    {
        var tracker = new BossFightTracker { EndAfter = TimeSpan.FromSeconds(8) };
        Assert.Equal(TimeSpan.FromSeconds(8), tracker.EndAfter);
        var t = 0.0;
        for (; t <= 1.0; t += 0.1)
        {
            tracker.Update(TimeSpan.FromSeconds(t), barSeen: true, uiHidden: false);
        }
        Assert.True(tracker.InFight);
        var gone = t;
        var ended = -1.0;
        for (; t < gone + 10 && ended < 0; t += 0.1)
        {
            if (tracker.Update(TimeSpan.FromSeconds(t), barSeen: false, uiHidden: false) == BossFightChange.Ended)
            {
                ended = t - gone;
            }
        }
        Assert.InRange(ended, 7.8, 8.2); // the first frame without the bar already counts one step

        tracker.EndAfter = TimeSpan.FromSeconds(1);
        Assert.Equal(BossFightTracker.MinEndAfter, tracker.EndAfter);
        tracker.EndAfter = TimeSpan.FromHours(1);
        Assert.Equal(BossFightTracker.MaxEndAfter, tracker.EndAfter);
        Assert.Equal(TimeSpan.FromSeconds(15), new BossFightTracker().EndAfter);
    }

    [Fact]
    public void The_next_phase_bar_continues_the_fight()
    {
        var detector = Detector1080();
        var events = new RecordingPublisher();
        var t = 0.0;
        for (; t <= 1.0; t += 0.1)
        {
            detector.Process(At(Red99, t), events);
        }
        for (var end = t + 15; t < end; t += 0.1)
        {
            detector.Process(At(CutsceneA, t), events);
        }
        for (var end = t + 10; t < end; t += 0.1)
        {
            detector.Process(At(AfterCutscene, t), events);
        }
        for (var end = t + 5; t < end; t += 0.1)
        {
            detector.Process(At(Red1, t), events);
        }

        Assert.IsType<BossFightStarted>(Assert.Single(events.Events));
    }

    [Fact]
    public void Without_a_quickslot_bar_the_ui_always_counts_as_showing()
    {
        var detector = new BossHpBarDetector(1920, 1080, 1.0);
        var events = new RecordingPublisher();
        var t = 0.0;
        for (; t <= 1.0; t += 0.1)
        {
            detector.Process(At(Red99, t), events);
        }
        for (var end = t + 21; t < end; t += 0.1)
        {
            detector.Process(At(CutsceneA, t), events);
        }

        Assert.False(detector.UiHidden);
        Assert.IsType<BossFightEnded>(events.Events[^1]);
    }

    [Fact]
    public void A_shared_tracker_keeps_the_fight_across_rebuilt_detectors()
    {
        var tracker = new BossFightTracker();
        var events = new RecordingPublisher();
        var first = Detector1080(tracker);
        for (var t = 0.0; t <= 1.0; t += 0.1)
        {
            first.Process(At(Red99, t), events);
        }

        var rebuilt = Detector1080(tracker);
        rebuilt.Process(At(Red1, 1.1), events);
        rebuilt.Process(At(Red1, 2.0), events);

        Assert.IsType<BossFightStarted>(Assert.Single(events.Events));
        Assert.True(rebuilt.Tracker.InFight);
    }

    [Fact]
    public void Frames_of_another_size_are_ignored()
    {
        var detector = new BossHpBarDetector(1280, 720, 1.0);

        detector.Process(GoldenFrames.Load(Red99), new RecordingPublisher());

        Assert.Null(detector.LastSighting);
    }

    [Fact]
    public void Reads_only_the_top_strip_and_the_quickslot_bar()
    {
        var detector = Detector1080();
        var regions = detector.RegionsOfInterest!;

        Assert.Equal(2, regions.Count);
        Assert.Equal(0, regions[0].Y);
        Assert.True(regions[0].Height < 70);
        Assert.True(regions[0].Width < 900);
        Assert.True(regions[1].Y > 900);
    }

    private static BossBarSighting? See(CapturedFrame frame, double scale)
    {
        var detector = new BossHpBarDetector(frame.Width, frame.Height, scale);
        detector.Process(frame, new RecordingPublisher());
        return detector.LastSighting;
    }

    private static BossHpBarDetector Detector1080(BossFightTracker? tracker = null)
    {
        var grid = UiLayout.Quickslots(new PixelSize(1920, 1080), UiLayout.IdealUi, new QuickslotBarSetup(QuickslotAlignment.Left, 15))!;
        var cells = from row in Enumerable.Range(0, UiLayout.QuickslotRows)
                    from column in Enumerable.Range(0, grid.Columns)
                    let cell = grid.Cell(row, column)
                    select new QuickslotBox(cell.X, cell.Y, cell.Width, cell.Height);
        return new BossHpBarDetector(1920, 1080, 1.0, cells, tracker);
    }

    private static CapturedFrame At(string file, double seconds) => GoldenFrames.Load(file, TimeSpan.FromSeconds(seconds));

    // A copy of the frame with a rectangle painted one grey, like a window over that part of the screen.
    private static CapturedFrame Paint(CapturedFrame frame, int left, int top, int right, int bottom, byte grey)
    {
        var pixels = frame.Pixels.ToArray();
        for (var y = top; y < bottom; y++)
        {
            pixels.AsSpan(y * frame.Stride + left * 4, (right - left) * 4).Fill(grey);
        }
        return new CapturedFrame(frame.Width, frame.Height, frame.Stride, pixels, frame.Timestamp);
    }

    private static string FixtureDir()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
        {
            if (File.Exists(Path.Combine(dir.FullName, "MapleOverlay.sln")))
            {
                return Path.Combine(dir.FullName, "tests", "fixtures", "screenshots");
            }
        }
        throw new InvalidOperationException("Can't find the repo root.");
    }
}
