using MapleOverlay.Calibration;
using MapleOverlay.Core.Detection;
using MapleOverlay.Core.Events;
using MapleOverlay.Vision.Quickslot;

namespace MapleOverlay.Vision.Tests.Quickslot;

/// <summary>
/// The quickslot bar not showing at all (the login screen, character select, the cash shop, a cutscene): told by
/// <see cref="QuickslotBarDetector"/>, which holds the quickslot detectors for as long as it lasts, and a skill that came
/// up when the bar is back alerts once, whether it came ready meanwhile or was ready already. The no-HUD frames are the two cutscene screenshots (1080p Ideal) and
/// 720p screenshots with the bar painted over, standing in for screens without the HUD until real ones are captured.
/// </summary>
public class QuickslotBarTests
{
    private const string Rest720 = "10_720p_quickslots-at-rest_favorites-no-fatal.png";
    private const string FlashR720 = "01_720p_quickslot-white-flash-R_no-boss-bar.png";
    private const string CoolingR720 = "03_720p_boss-bar_buff-timers.png"; // R dimmed with 8 s to go
    private const string CutsceneA = "33_1080p-ideal_cutscene-a_no-ui.png";
    private const string CutsceneB = "34_1080p-ideal_cutscene-b_no-ui.png";
    private const string AfterCutscene = "35_1080p-ideal_after-cutscene_no-boss-bar.png";

    private static readonly QuickslotBox[] Bar720 = Cells(new PixelSize(1280, 720), UiLayout.DefaultUi, QuickslotAlignment.Left, 15);
    private static readonly QuickslotBox[] Bar1080 = Cells(new PixelSize(1920, 1080), UiLayout.IdealUi, QuickslotAlignment.Left, 15);

    private readonly RecordingPublisher _events = new();
    private double _seconds;

    // Every golden screenshot that shows the bar, with the layout it was taken at.
    [Theory]
    [InlineData("01_720p_quickslot-white-flash-R_no-boss-bar.png", "default", "L15")]
    [InlineData("02_720p_quickslot-white-flash-F_no-boss-bar.png", "default", "L15")]
    [InlineData("03_720p_boss-bar_buff-timers.png", "default", "L15")]
    [InlineData("04_720p_quickslot-5s-blink-dark-R.png", "default", "L15")]
    [InlineData("05_720p_quickslot-5s-blink-bright-R.png", "default", "L15")]
    [InlineData("06_720p_quickslot-5s-blink-dark-R.png", "default", "L15")]
    [InlineData("07_720p_quickslot-5s-blink-bright-R.png", "default", "L15")]
    [InlineData("08_1440p_no-boss-bar_cooldowns_buff-timers.png", "ideal", "L15")]
    [InlineData("09_1440p_boss-bar_buff-timers.png", "ideal", "L15")]
    [InlineData("10_720p_quickslots-at-rest_favorites-no-fatal.png", "default", "L15")]
    [InlineData("11_720p_quickslot-white-flash-fading-R-F_favorites-no-fatal.png", "default", "L15")]
    [InlineData("12_1440p_quickslot-5s-blink-bright-E_favorites-no-fatal.png", "ideal", "L15")]
    [InlineData("13_1440p_quickslot-5s-blink-dark-E_favorites-no-fatal.png", "ideal", "L15")]
    [InlineData("14_1440p_quickslots-at-rest_favorites-no-fatal.png", "ideal", "L15")]
    [InlineData("15_1440p_quickslot-white-flash-R-F_favorites-no-fatal.png", "ideal", "L15")]
    [InlineData("16_720p_layout_quickslots-right_15col.png", "default", "R15")]
    [InlineData("17_720p_layout_quickslots-left_8col.png", "default", "L8")]
    [InlineData("18_1024x768-default_layout_quickslots-right_15col.png", "default", "R15")]
    [InlineData("19_1024x768-default_layout_quickslots-left_8col.png", "default", "L8")]
    [InlineData("20_1080p-default_layout_quickslots-right_15col.png", "default", "R15")]
    [InlineData("21_1080p-default-filtered_layout_quickslots-right_15col.png", "default", "R15")]
    [InlineData("22_1080p-default_layout_quickslots-left_8col.png", "default", "L8")]
    [InlineData("23_1080p-ideal_layout_quickslots-right_15col.png", "ideal", "R15")]
    [InlineData("24_1080p-ideal_layout_quickslots-left_8col.png", "ideal", "L8")]
    [InlineData("25_1920x1200-default_layout_quickslots-right_15col.png", "default", "R15")]
    [InlineData("26_1440p-default_layout_quickslots-right_15col.png", "default", "R15")]
    [InlineData("27_1440p-default-filtered_layout_quickslots-right_15col.png", "default", "R15")]
    [InlineData("28_1440p-default_layout_quickslots-left_8col.png", "default", "L8")]
    [InlineData("30_1080p-ideal_boss-bar-red-99pct.png", "ideal", "L15")]
    [InlineData("31_1080p-ideal_boss-bar-red-1pct.png", "ideal", "L15")]
    [InlineData("32_720p_boss-bar-pink_portrait-covered.png", "default", "L15")]
    [InlineData("35_1080p-ideal_after-cutscene_no-boss-bar.png", "ideal", "L15")]
    [InlineData("36_1440p_training-dummy_no-boss-bar.png", "ideal", "L15")]
    public void The_bar_is_found_wherever_it_shows(string file, string uiScale, string layout)
    {
        var frame = GoldenFrames.Load(file);
        var cells = Cells(new PixelSize(frame.Width, frame.Height), uiScale, layout[0] == 'R' ? QuickslotAlignment.Right : QuickslotAlignment.Left, int.Parse(layout[1..]));

        // Far more than the detector needs: every showing bar has at least 14 cells with a frame.
        Assert.True(Framed(frame, cells) >= 14, file);
        var detector = new QuickslotBarDetector(frame.Width, frame.Height, cells);
        Assert.True(detector.IsShowing(frame), file);
    }

    // Frames without the HUD, and every screenshot read with grids for the layouts it wasn't taken at (a bar that isn't
    // where the cells are): never more than one cell with a frame, against the three needed.
    [Fact]
    public void Screens_without_the_bar_show_at_most_one_framed_cell()
    {
        var worst = 0;
        foreach (var file in new[] { CutsceneA, CutsceneB })
        {
            var frame = GoldenFrames.Load(file);
            foreach (var cells in AllGrids(new PixelSize(frame.Width, frame.Height)))
            {
                worst = Math.Max(worst, Framed(frame, cells));
            }
        }
        foreach (var (file, client, uiScale, alignment) in new[]
        {
            (Rest720, new PixelSize(1280, 720), UiLayout.DefaultUi, QuickslotAlignment.Right),
            ("14_1440p_quickslots-at-rest_favorites-no-fatal.png", new PixelSize(2560, 1440), UiLayout.DefaultUi, QuickslotAlignment.Left),
            ("14_1440p_quickslots-at-rest_favorites-no-fatal.png", new PixelSize(2560, 1440), UiLayout.IdealUi, QuickslotAlignment.Right),
            ("16_720p_layout_quickslots-right_15col.png", new PixelSize(1280, 720), UiLayout.DefaultUi, QuickslotAlignment.Left),
            ("20_1080p-default_layout_quickslots-right_15col.png", new PixelSize(1920, 1080), UiLayout.IdealUi, QuickslotAlignment.Right),
            ("23_1080p-ideal_layout_quickslots-right_15col.png", new PixelSize(1920, 1080), UiLayout.DefaultUi, QuickslotAlignment.Right),
            ("26_1440p-default_layout_quickslots-right_15col.png", new PixelSize(2560, 1440), UiLayout.IdealUi, QuickslotAlignment.Right),
        })
        {
            worst = Math.Max(worst, Framed(GoldenFrames.Load(file), Cells(client, uiScale, alignment, 15)));
        }

        Assert.True(worst < QuickslotBarDetector.MinIcons, $"{worst} framed cells");
    }

    [Fact]
    public void A_cutscene_hides_the_bar_once_and_it_comes_back_once()
    {
        var detector = new QuickslotBarDetector(1920, 1080, Bar1080);
        Feed(detector, AfterCutscene, 5);
        Feed(detector, i => i % 2 == 0 ? CutsceneA : CutsceneB, 15 * 150); // two and a half minutes
        Assert.False(detector.Tracker.Visible);
        var hidden = Assert.Single(_events.Events);
        Assert.IsType<QuickslotBarHidden>(hidden);

        Feed(detector, AfterCutscene, QuickslotBarDetector.SettleFrames - 1);
        Assert.False(detector.Tracker.Visible);
        Feed(detector, AfterCutscene, 10);

        Assert.True(detector.Tracker.Visible);
        Assert.Equal(2, _events.Events.Count);
        Assert.IsType<QuickslotBarShown>(_events.Events[1]);
        Assert.Equal(1, detector.Tracker.ShownCount);
    }

    [Fact]
    public void The_bar_is_called_gone_after_half_a_second()
    {
        var detector = new QuickslotBarDetector(1920, 1080, Bar1080);
        Feed(detector, AfterCutscene, 3);
        Feed(detector, CutsceneA, 7); // 0.47 s of frames: under the half second
        Assert.Empty(_events.Events);
        Assert.False(detector.IsShowing(At(CutsceneA)), "the frames themselves are held at once");
        Feed(detector, CutsceneA, 2);

        Assert.IsType<QuickslotBarHidden>(Assert.Single(_events.Events));
    }

    [Fact]
    public void A_short_flash_over_the_bar_raises_nothing()
    {
        var detector = new QuickslotBarDetector(1920, 1080, Bar1080);
        for (var i = 0; i < 20; i++)
        {
            Feed(detector, AfterCutscene, 10);
            Feed(detector, CutsceneA, 4);
        }

        Assert.Empty(_events.Events);
        Assert.True(detector.Tracker.Visible);
    }

    [Fact]
    public void A_rebuilt_detector_keeps_the_state_and_raises_each_change_once()
    {
        var tracker = new QuickslotBarTracker();
        Feed(new QuickslotBarDetector(1920, 1080, Bar1080, tracker), CutsceneA, 15);
        Assert.IsType<QuickslotBarHidden>(Assert.Single(_events.Events));

        // Rebuilt for another size on the way (character select changes the resolution), then back.
        Feed(new QuickslotBarDetector(1280, 720, Bar720, tracker), NoHud720(), 30);
        var back = new QuickslotBarDetector(1920, 1080, Bar1080, tracker);
        Feed(back, CutsceneB, 30);
        Assert.Single(_events.Events);
        Feed(back, AfterCutscene, 10);

        Assert.Equal(2, _events.Events.Count);
        Assert.IsType<QuickslotBarShown>(_events.Events[1]);
    }

    [Fact]
    public void Detectors_built_at_a_screen_without_the_bar_call_it_gone()
    {
        // The app starting at the login screen, or rebuilt for character select's resolution.
        var detector = new QuickslotBarDetector(1280, 720, Bar720);
        Feed(detector, NoHud720(), 10);

        Assert.IsType<QuickslotBarHidden>(Assert.Single(_events.Events));
    }

    [Fact]
    public void Without_a_bar_set_up_it_always_shows_and_puts_a_gone_bar_back()
    {
        var tracker = new QuickslotBarTracker();
        Feed(new QuickslotBarDetector(1920, 1080, Bar1080, tracker), CutsceneA, 15);
        var none = new QuickslotBarDetector(1920, 1080, null, tracker);
        Feed(none, CutsceneA, 3);

        Assert.True(none.IsShowing(At(CutsceneA)));
        Assert.Equal([typeof(QuickslotBarHidden), typeof(QuickslotBarShown)], _events.Events.Select(e => e.GetType()));
    }

    [Fact]
    public void Nothing_alerts_and_nothing_is_used_while_the_bar_is_gone_however_long()
    {
        var watched = Bar1080[3];
        var bar = new QuickslotBarDetector(1920, 1080, Bar1080);
        var detector = Flash(watched, Bar1080, bar);
        RunFlashyCutscene(watched, detector, bar);

        Assert.DoesNotContain(_events.Events, e => e is SkillReady or SkillUsed);
    }

    // The cover guard alone gives up after 30 s and takes the screen as it is; on these frames the fade guard (most of the
    // bar darker than the HUD was) still holds them, but only the bar check holds a cutscene whatever it shows.
    [Fact]
    public void Without_the_bar_check_these_cutscene_frames_are_held_by_the_fade_guard()
    {
        var watched = Bar1080[3];
        var detector = Flash(watched, Bar1080, bar: null);
        RunFlashyCutscene(watched, detector, bar: null);

        Assert.DoesNotContain(_events.Events, e => e is SkillReady);
    }

    [Fact]
    public void A_skill_that_came_ready_while_the_bar_was_gone_alerts_once_when_it_is_back()
    {
        var bar = new QuickslotBarDetector(1280, 720, Bar720);
        var detector = Flash(GoldenCells.R720, Bar720, bar);
        UseR(detector, bar);
        var before = _events.Events.Count;
        Feed720(detector, bar, NoHud720(), 15 * 150);
        Assert.Equal([typeof(QuickslotBarHidden)], _events.Events.Skip(before).Select(e => e.GetType()));

        Feed720(detector, bar, GoldenFrames.Load(Rest720), 30);

        var ready = Assert.Single(_events.Events.Skip(before).OfType<SkillReady>());
        Assert.True(ready.Missed);
        Assert.False(ready.Skipped);
        Assert.IsType<QuickslotBarShown>(_events.Events[before + 1]);
    }

    // Seen in game: the screen fades to black into a boss cutscene (3-4 s without the HUD) and back. Neither fade may count
    // a ready skill as used, so its glow can pause and come back; a use after the return is still seen.
    [Fact]
    public void A_fade_into_a_cutscene_and_back_out_does_not_count_a_ready_skill_as_used()
    {
        var bar = new QuickslotBarDetector(1280, 720, Bar720);
        var detector = Flash(GoldenCells.R720, Bar720, bar);
        var rest = GoldenFrames.Load(Rest720);
        Feed720(detector, bar, rest, 3);
        Feed720(detector, bar, GoldenFrames.Load(FlashR720), 1);
        Feed720(detector, bar, rest, 5);
        for (var i = 1; i <= 9; i++)
        {
            Feed720(detector, bar, Faded(rest, 1 - i * 0.1), 1);
        }
        Feed720(detector, bar, NoHud720(), 15 * 4);
        for (var i = 9; i >= 0; i--)
        {
            Feed720(detector, bar, Faded(rest, 1 - i * 0.1), 1);
        }
        Feed720(detector, bar, rest, 10);

        Assert.DoesNotContain(_events.Events, e => e is SkillUsed);
        Assert.Single(_events.Events.OfType<SkillReady>());
        Assert.Equal([typeof(QuickslotBarHidden), typeof(QuickslotBarShown)],
            _events.Events.Where(e => e is QuickslotBarHidden or QuickslotBarShown).Select(e => e.GetType()));
        Feed720(detector, bar, GoldenFrames.Load(CoolingR720), 5);
        Assert.IsType<SkillUsed>(_events.Events[^1]);
    }

    /// <summary>The frame with every pixel scaled by <paramref name="factor"/> (a screen fade).</summary>
    private static CapturedFrame Faded(CapturedFrame frame, double factor)
    {
        var pixels = frame.Pixels.ToArray();
        for (var i = 0; i < pixels.Length; i += 4)
        {
            for (var c = 0; c < 3; c++)
            {
                pixels[i + c] = (byte)Math.Round(pixels[i + c] * factor);
            }
        }
        return new CapturedFrame(frame.Width, frame.Height, frame.Stride, pixels, default);
    }

    // Seen in game: before a map change two ready cells went flat dark for 2.8 s with no cooldown number (greyed out by
    // the game, not used), then the bar went; back at rest after it, they glowed as if they had come ready meanwhile.
    [Fact]
    public void A_skill_greyed_out_just_before_the_bar_goes_is_not_used_and_is_still_ready_after()
    {
        var bar = new QuickslotBarDetector(1280, 720, Bar720);
        var detector = Flash(GoldenCells.R720, Bar720, bar);
        Feed720(detector, bar, GoldenFrames.Load(Rest720), 3);
        Feed720(detector, bar, GoldenFrames.Load(FlashR720), 1);
        Feed720(detector, bar, GoldenFrames.Load(Rest720), 5);
        Feed720(detector, bar, Greyed(GoldenFrames.Load(Rest720), GoldenCells.R720), 40);
        Assert.IsType<SkillUsed>(_events.Events.Last(e => e is SkillReady or SkillUsed));
        var before = _events.Events.Count;

        Feed720(detector, bar, NoHud720(), 60);
        Feed720(detector, bar, GoldenFrames.Load(Rest720), 30);

        Assert.Contains(_events.Events.Skip(before), e => e is SkillSeenReady); // the use taken back, quietly
        Assert.DoesNotContain(_events.Events.Skip(before), e => e is SkillReady);
        Feed720(detector, bar, GoldenFrames.Load(CoolingR720), 5);
        Assert.IsType<SkillUsed>(_events.Events[^1]); // still ready: its real use is seen
    }

    [Fact]
    public void A_skill_used_with_its_cooldown_showing_just_before_the_bar_goes_stays_used()
    {
        var bar = new QuickslotBarDetector(1280, 720, Bar720);
        var detector = Flash(GoldenCells.R720, Bar720, bar);
        UseR(detector, bar);
        var before = _events.Events.Count;

        Feed720(detector, bar, NoHud720(), 60);

        Assert.DoesNotContain(_events.Events.Skip(before), e => e is SkillSeenReady);
    }

    /// <summary>The frame with <paramref name="cell"/> evenly darker, as the game greys a skill out: no number, no strip.</summary>
    private static CapturedFrame Greyed(CapturedFrame frame, QuickslotBox cell)
    {
        var pixels = frame.Pixels.ToArray();
        for (var y = cell.Y; y < cell.Y + cell.Height; y++)
        {
            for (var x = cell.X; x < cell.X + cell.Width; x++)
            {
                var i = y * frame.Stride + x * 4;
                for (var c = 0; c < 3; c++)
                {
                    pixels[i + c] = (byte)Math.Round(pixels[i + c] * 0.66);
                }
            }
        }
        return new CapturedFrame(frame.Width, frame.Height, frame.Stride, pixels, default);
    }

    [Fact]
    public void A_skill_ready_again_when_the_bar_is_back_can_be_used()
    {
        var bar = new QuickslotBarDetector(1280, 720, Bar720);
        var detector = Flash(GoldenCells.R720, Bar720, bar);
        UseR(detector, bar);
        Feed720(detector, bar, NoHud720(), 30);
        Feed720(detector, bar, GoldenFrames.Load(Rest720), 30);
        var before = _events.Events.Count;
        Feed720(detector, bar, GoldenFrames.Load(CoolingR720), 5);

        Assert.IsType<SkillUsed>(Assert.Single(_events.Events.Skip(before)));
    }

    [Fact]
    public void A_skill_still_cooling_when_the_bar_is_back_alerts_on_its_flash()
    {
        var bar = new QuickslotBarDetector(1280, 720, Bar720);
        var detector = Flash(GoldenCells.R720, Bar720, bar);
        UseR(detector, bar);
        var before = _events.Events.Count;
        Feed720(detector, bar, NoHud720(), 60);
        // Back in the last seconds, with the last-5 s blink: the bright half of the blink isn't taken for ready.
        string[] blink =
        [
            "04_720p_quickslot-5s-blink-dark-R.png", "05_720p_quickslot-5s-blink-bright-R.png",
            "06_720p_quickslot-5s-blink-dark-R.png", "07_720p_quickslot-5s-blink-bright-R.png",
        ];
        for (var i = 0; i < 40; i++)
        {
            Feed720(detector, bar, GoldenFrames.Load(blink[i / 3 % 4]), 1);
        }
        Assert.DoesNotContain(_events.Events.Skip(before), e => e is SkillReady);
        Feed720(detector, bar, GoldenFrames.Load(FlashR720), 1);
        Feed720(detector, bar, GoldenFrames.Load(Rest720), 30);

        var ready = Assert.Single(_events.Events.Skip(before).OfType<SkillReady>());
        Assert.False(ready.Missed);
    }

    [Fact]
    public void A_skill_ready_when_the_bar_went_stays_ready_quietly_and_its_use_is_seen()
    {
        var bar = new QuickslotBarDetector(1280, 720, Bar720);
        var detector = Flash(GoldenCells.R720, Bar720, bar);
        Feed720(detector, bar, GoldenFrames.Load(Rest720), 3);
        Feed720(detector, bar, GoldenFrames.Load(FlashR720), 1);
        Feed720(detector, bar, GoldenFrames.Load(Rest720), 5);
        Feed720(detector, bar, NoHud720(), 60);
        Feed720(detector, bar, GoldenFrames.Load(Rest720), 60);

        var ready = Assert.Single(_events.Events.OfType<SkillReady>());
        Assert.False(ready.Missed);
        var before = _events.Events.Count;
        Feed720(detector, bar, GoldenFrames.Load(CoolingR720), 5);
        Assert.IsType<SkillUsed>(Assert.Single(_events.Events.Skip(before)));
    }

    // The app started at the login screen: a skill never seen before isn't known to have come ready meanwhile.
    [Fact]
    public void A_skill_up_when_the_bar_first_shows_after_the_login_screen_stays_quiet()
    {
        var bar = new QuickslotBarDetector(1280, 720, Bar720);
        var detector = Flash(GoldenCells.R720, Bar720, bar);
        Feed720(detector, bar, NoHud720(), 30);
        Feed720(detector, bar, GoldenFrames.Load(Rest720), 60);

        Assert.DoesNotContain(_events.Events, e => e is SkillReady);
    }

    [Fact]
    public void A_skill_cooling_when_the_bar_is_back_does_not_alert_until_its_flash()
    {
        var bar = new QuickslotBarDetector(1280, 720, Bar720);
        var detector = Flash(GoldenCells.R720, Bar720, bar);
        Feed720(detector, bar, NoHud720(), 30);
        Feed720(detector, bar, GoldenFrames.Load(CoolingR720), 30);

        Assert.DoesNotContain(_events.Events, e => e is SkillReady);
    }

    // Character select and the cash shop change the resolution, so the detectors are built again twice on the way: the
    // new ones don't know the cell was cooling, so nothing is told (the skill notifier's glows stop on a rebuild anyway).
    [Fact]
    public void Detectors_rebuilt_while_the_bar_was_gone_stay_quiet()
    {
        var tracker = new QuickslotBarTracker();
        var bar = new QuickslotBarDetector(1280, 720, Bar720, tracker);
        UseR(Flash(GoldenCells.R720, Bar720, bar), bar);
        var before = _events.Events.Count;

        var away = new QuickslotBarDetector(1920, 1080, Bar1080, tracker);
        var awayFlash = Flash(Bar1080[3], Bar1080, away);
        for (var i = 0; i < 60; i++)
        {
            Process(away, awayFlash, At(CutsceneA));
        }
        var back = new QuickslotBarDetector(1280, 720, Bar720, tracker);
        var backFlash = Flash(GoldenCells.R720, Bar720, back);
        Feed720(backFlash, back, GoldenFrames.Load(Rest720), 30);

        Assert.DoesNotContain(_events.Events.Skip(before), e => e is SkillReady);
        Assert.Single(_events.Events.OfType<QuickslotBarHidden>());
        Assert.Single(_events.Events.OfType<QuickslotBarShown>());
        Assert.DoesNotContain(_events.Events.Skip(before), e => e is SkillUsed);
    }

    [Fact]
    public void A_burst_that_came_ready_while_the_bar_was_gone_alerts_once_when_it_is_back()
    {
        var tracker = new QuickslotBarTracker();
        var cell = Bar720[0];
        var bar = new QuickslotBarDetector(1280, 720, Bar720, tracker);
        var detector = new CooldownReadyDetector(new QuickslotWatchSource(
            new QuickslotWatchConfig([new WatchedQuickslotCell("burst", cell)], barCells: Bar720)), bar);
        foreach (var frame in new[] { 24, 25, 26, 27, 28, 30 }) // ready, then used
        {
            Process(bar, detector, WithBurst(frame, cell), 3);
        }
        Assert.IsType<SkillUsed>(Assert.Single(_events.Events, e => e is SkillReady or SkillUsed));
        var before = _events.Events.Count;
        Process(bar, detector, NoHud720(), 15 * 150);
        Assert.DoesNotContain(_events.Events.Skip(before), e => e is SkillReady or SkillUsed or CooldownRead);

        Process(bar, detector, WithBurst(344, cell), 20);

        var ready = Assert.Single(_events.Events.Skip(before).OfType<SkillReady>());
        Assert.True(ready.Missed);
    }

    [Fact]
    public void A_burst_ready_when_the_bar_went_stays_ready_quietly_and_its_use_is_seen()
    {
        var cell = Bar720[0];
        var bar = new QuickslotBarDetector(1280, 720, Bar720);
        var detector = new CooldownReadyDetector(new QuickslotWatchSource(
            new QuickslotWatchConfig([new WatchedQuickslotCell("burst", cell)], barCells: Bar720)), bar);
        foreach (var frame in new[] { 24, 25, 26, 27, 28, 344 }) // cooling, then ready
        {
            Process(bar, detector, WithBurst(frame, cell), 3);
        }
        Assert.False(Assert.Single(_events.Events.OfType<SkillReady>()).Missed);
        Process(bar, detector, NoHud720(), 30);
        Process(bar, detector, WithBurst(344, cell), 30);

        Assert.Single(_events.Events.OfType<SkillReady>());
        var before = _events.Events.Count;
        Process(bar, detector, WithBurst(30, cell), 3);
        Assert.Contains(_events.Events.Skip(before), e => e is SkillUsed);
    }

    [Fact]
    public void A_burst_never_seen_cooling_stays_quiet_when_the_bar_is_back()
    {
        var cell = Bar720[0];
        var bar = new QuickslotBarDetector(1280, 720, Bar720);
        var detector = new CooldownReadyDetector(new QuickslotWatchSource(
            new QuickslotWatchConfig([new WatchedQuickslotCell("burst", cell)], barCells: Bar720)), bar);
        Process(bar, detector, WithBurst(24, cell), 5); // ready, silently: never seen on cooldown
        Process(bar, detector, NoHud720(), 30);
        Process(bar, detector, WithBurst(24, cell), 30);

        Assert.DoesNotContain(_events.Events, e => e is SkillReady);
    }

    [Fact]
    public void A_burst_cooling_when_the_bar_is_back_alerts_only_when_ready()
    {
        var cell = Bar720[0];
        var bar = new QuickslotBarDetector(1280, 720, Bar720);
        var detector = new CooldownReadyDetector(new QuickslotWatchSource(
            new QuickslotWatchConfig([new WatchedQuickslotCell("burst", cell)], barCells: Bar720)), bar);
        Process(bar, detector, NoHud720(), 30);
        Process(bar, detector, WithBurst(25, cell), 30);
        Assert.DoesNotContain(_events.Events, e => e is SkillReady);
        Process(bar, detector, WithBurst(344, cell), 5);

        Assert.False(Assert.Single(_events.Events.OfType<SkillReady>()).Missed);
    }

    /// <summary>A minute and a half of cutscene in which the watched cell flashes white and goes dark every second.</summary>
    private void RunFlashyCutscene(QuickslotBox watched, QuickslotReadyFlashDetector detector, QuickslotBarDetector? bar)
    {
        for (var i = 0; i < 30; i++)
        {
            Process(bar, detector, At(AfterCutscene));
        }
        CapturedFrame[] scenes =
        [
            Painted(GoldenFrames.Load(CutsceneA), [watched], 30), Painted(GoldenFrames.Load(CutsceneB), [watched], 30),
            Painted(GoldenFrames.Load(CutsceneA), [watched], 250), Painted(GoldenFrames.Load(CutsceneB), [watched], 250),
        ];
        for (var i = 0; i < 15 * 150; i++)
        {
            Process(bar, detector, scenes[i % 2 + (i / 8 % 2) * 2]);
        }
    }

    /// <summary>R at rest, its flash, at rest, then used: dimmed with its cooldown number.</summary>
    private void UseR(QuickslotReadyFlashDetector detector, QuickslotBarDetector bar)
    {
        Feed720(detector, bar, GoldenFrames.Load(Rest720), 3);
        Feed720(detector, bar, GoldenFrames.Load(FlashR720), 1);
        Feed720(detector, bar, GoldenFrames.Load(Rest720), 5);
        Feed720(detector, bar, GoldenFrames.Load(CoolingR720), 5);
        Assert.Equal([typeof(SkillReady), typeof(SkillUsed)], _events.Events.Where(e => e is SkillReady or SkillUsed).Select(e => e.GetType()));
    }

    private static QuickslotReadyFlashDetector Flash(QuickslotBox watched, QuickslotBox[] cells, QuickslotBarDetector? bar) =>
        new(new QuickslotWatchSource(new QuickslotWatchConfig([new WatchedQuickslotCell("watched", watched)], barCells: cells)), bar);

    private void Feed720(QuickslotReadyFlashDetector detector, QuickslotBarDetector bar, CapturedFrame frame, int frames) =>
        Process(bar, detector, frame, frames);

    private void Process(QuickslotBarDetector? bar, IDetector detector, CapturedFrame frame, int frames = 1)
    {
        for (var i = 0; i < frames; i++)
        {
            var stamped = Next(frame);
            bar?.Process(stamped, _events);
            detector.Process(stamped, _events);
        }
    }

    private void Feed(QuickslotBarDetector detector, string file, int frames) => Feed(detector, _ => file, frames);

    private void Feed(QuickslotBarDetector detector, Func<int, string> file, int frames)
    {
        for (var i = 0; i < frames; i++)
        {
            detector.Process(Next(GoldenFrames.Load(file(i))), _events);
        }
    }

    private void Feed(QuickslotBarDetector detector, CapturedFrame frame, int frames)
    {
        for (var i = 0; i < frames; i++)
        {
            detector.Process(Next(frame), _events);
        }
    }

    private CapturedFrame At(string file) => Next(GoldenFrames.Load(file));

    private CapturedFrame Next(CapturedFrame frame)
    {
        _seconds += 1.0 / 15;
        return new CapturedFrame(frame.Width, frame.Height, frame.Stride, frame.Pixels, TimeSpan.FromSeconds(_seconds));
    }

    /// <summary>The 720p rest screenshot with the whole bar painted over: a screen without the HUD.</summary>
    private static CapturedFrame NoHud720() => NoHud.Value;

    private static readonly Lazy<CapturedFrame> NoHud = new(PaintNoHud);

    private static CapturedFrame PaintNoHud()
    {
        var left = Bar720.Min(c => c.X) - 4;
        var top = Bar720.Min(c => c.Y) - 4;
        var box = new QuickslotBox(left, top, Bar720.Max(c => c.X + c.Width) + 4 - left, Bar720.Max(c => c.Y + c.Height) + 4 - top);
        return Painted(GoldenFrames.Load(Rest720), [box], 70);
    }

    /// <summary>The 720p rest screenshot with a burst slot fixture pasted into a cell.</summary>
    private static CapturedFrame WithBurst(int frame, QuickslotBox cell)
    {
        var dir = Path.Combine(Path.GetDirectoryName(Path.GetDirectoryName(ScreenshotPath())!)!, "burst-slots");
        var (w, h, bgra) = GoldenFrames.DecodePng(File.ReadAllBytes(Path.Combine(dir, $"r1-burst-{frame:0000}.png")));
        var rest = GoldenFrames.Load(Rest720);
        var pixels = rest.Pixels.ToArray();
        for (var y = 0; y < Math.Min(h, cell.Height); y++)
        {
            bgra.AsSpan(y * w * 4, Math.Min(w, cell.Width) * 4).CopyTo(pixels.AsSpan((cell.Y + y) * rest.Stride + cell.X * 4));
        }
        return new CapturedFrame(rest.Width, rest.Height, rest.Stride, pixels, default);
    }

    private static string ScreenshotPath()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
        {
            if (File.Exists(Path.Combine(dir.FullName, "MapleOverlay.sln")))
            {
                return Path.Combine(dir.FullName, "tests", "fixtures", "screenshots", Rest720);
            }
        }
        throw new InvalidOperationException("Can't find the repo root.");
    }

    private static CapturedFrame Painted(CapturedFrame frame, QuickslotBox[] boxes, byte grey)
    {
        var pixels = frame.Pixels.ToArray();
        foreach (var box in boxes)
        {
            for (var y = box.Y; y < box.Y + box.Height; y++)
            {
                pixels.AsSpan(y * frame.Stride + box.X * 4, box.Width * 4).Fill(grey);
            }
        }
        return new CapturedFrame(frame.Width, frame.Height, frame.Stride, pixels, frame.Timestamp);
    }

    private static int Framed(CapturedFrame frame, IEnumerable<QuickslotBox> cells) =>
        cells.Count(c => c.FitsInside(frame.Width, frame.Height)
            && IconOutline.IsNear(frame.Pixels.Span, frame.Stride, frame.Width, frame.Height, c.X, c.Y, Math.Min(c.Width, c.Height)));

    private static IEnumerable<QuickslotBox[]> AllGrids(PixelSize client)
    {
        foreach (var uiScale in new[] { UiLayout.DefaultUi, UiLayout.IdealUi })
        {
            foreach (var alignment in new[] { QuickslotAlignment.Left, QuickslotAlignment.Right })
            {
                if (UiLayout.Quickslots(client, uiScale, new QuickslotBarSetup(alignment, 15)) is not null)
                {
                    yield return Cells(client, uiScale, alignment, 15);
                }
            }
        }
    }

    private static QuickslotBox[] Cells(PixelSize client, string uiScale, QuickslotAlignment alignment, int columns)
    {
        var grid = UiLayout.Quickslots(client, uiScale, new QuickslotBarSetup(alignment, columns))!;
        return [.. from row in Enumerable.Range(0, UiLayout.QuickslotRows)
                   from column in Enumerable.Range(0, grid.Columns)
                   let cell = grid.Cell(row, column)
                   where cell.FitsInside(client)
                   select new QuickslotBox(cell.X, cell.Y, cell.Width, cell.Height)];
    }
}
