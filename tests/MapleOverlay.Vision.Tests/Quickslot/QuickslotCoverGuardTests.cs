using MapleOverlay.Calibration;
using MapleOverlay.Core.Detection;
using MapleOverlay.Core.Events;
using MapleOverlay.Vision.BossBar;
using MapleOverlay.Vision.Quickslot;

namespace MapleOverlay.Vision.Tests.Quickslot;

public class QuickslotCoverGuardTests
{
    private const string Rest = "10_720p_quickslots-at-rest_favorites-no-fatal.png";
    private const string FlashR = "01_720p_quickslot-white-flash-R_no-boss-bar.png";

    private static readonly QuickslotBox[] Bar = Cells(new PixelSize(1280, 720), "default");

    private readonly QuickslotReadyFlashDetector _detector = new(new QuickslotWatchSource(
        new QuickslotWatchConfig([new WatchedQuickslotCell("r", GoldenCells.R720)], barCells: Bar)));

    private readonly RecordingPublisher _events = new();

    /// <summary>What was published, less <see cref="SkillSeenReady"/> (the cell found up when watching starts).</summary>
    private List<IOverlayEvent> Published => _events.Events.Where(e => e is not SkillSeenReady).ToList();
    private double _seconds;

    [Fact]
    public void A_ready_flash_is_not_taken_for_a_cover()
    {
        Feed(Rest, 3);
        Feed(FlashR, 1);

        Assert.IsType<SkillReady>(Assert.Single(Published));
        Assert.False(_detector.Covered);
    }

    [Fact]
    public void A_bright_window_over_most_of_the_bar_raises_nothing()
    {
        Feed(Rest, 3);
        Feed(Covered(240), 10);
        Assert.True(_detector.Covered);
        Feed(Rest, 10);

        Assert.Empty(Published);
        Assert.False(_detector.Covered);
    }

    [Fact]
    public void A_dark_screen_does_not_count_a_ready_skill_as_used()
    {
        Feed(Rest, 3);
        Feed(FlashR, 1);
        Feed(Rest, 3);
        Feed(Covered(0), 10);
        Feed(Rest, 10);

        Assert.IsType<SkillReady>(Assert.Single(Published));
    }

    [Fact]
    public void Flashes_are_seen_again_once_the_bar_is_clear()
    {
        Feed(Rest, 3);
        Feed(Covered(240), 10);
        Feed(Rest, 10);
        Feed(FlashR, 1);

        Assert.IsType<SkillReady>(Assert.Single(Published));
    }

    [Fact]
    public void A_bar_covered_for_long_is_taken_as_it_is()
    {
        Feed(Rest, 3);
        Feed(Covered(40), 1);
        _seconds += 31;
        Feed(Covered(40), 1);
        Feed(Covered(40), 50); // the fade guard, which sees most of the bar dark, gives up after 3 s

        Assert.False(_detector.Covered);
    }

    // Seen in game: the screen fading to black before a cutscene took every glowing skill for used, 0.7 s before the
    // bar was called gone, as the icon frames stay plainly there while it fades.
    [Fact]
    public void A_screen_fade_out_and_back_does_not_count_a_ready_skill_as_used()
    {
        Feed(Rest, 3);
        Feed(FlashR, 1);
        Feed(Rest, 5);
        for (var i = 1; i <= 8; i++)
        {
            Feed(Faded(GoldenFrames.Load(Rest), 1 - i * 0.1), 1);
        }
        for (var i = 7; i >= 0; i--)
        {
            Feed(Faded(GoldenFrames.Load(Rest), 1 - i * 0.1), 1);
        }
        Feed(Rest, 5);

        Assert.IsType<SkillReady>(Assert.Single(Published));
        Feed(CoolingR, 5);
        Assert.IsType<SkillUsed>(Published[^1]); // still ready: its use is seen
    }

    [Fact]
    public void A_fade_out_a_long_black_and_a_slow_fade_in_does_not_count_a_ready_skill_as_used()
    {
        // As at a map change in game: the bar fades out, is gone for 3.1 s (no frame looked at), then fades in over
        // about 1.5 s from a third of its level.
        Feed(Rest, 3);
        Feed(FlashR, 1);
        Feed(Rest, 5);
        for (var i = 1; i <= 4; i++)
        {
            Feed(Faded(GoldenFrames.Load(Rest), 1 - i * 0.2), 1);
        }
        _seconds += 3.1;
        for (var i = 0; i <= 22; i++)
        {
            Feed(Faded(GoldenFrames.Load(Rest), 0.35 + i * 0.03), 1);
        }
        Feed(Rest, 5);

        Assert.IsType<SkillReady>(Assert.Single(Published));
        Feed(CoolingR, 5);
        Assert.IsType<SkillUsed>(Published[^1]); // still ready: its use is seen
    }

    [Fact]
    public void At_a_fight_start_a_cooling_cell_is_found_not_up_and_one_at_rest_up()
    {
        // The golden screenshots: R with its cooldown number showing, then at rest.
        var fight = new BossFightTracker();
        var detector = new QuickslotReadyFlashDetector(
            new QuickslotWatchSource(new QuickslotWatchConfig([new WatchedQuickslotCell("r", GoldenCells.R720)], barCells: Bar)),
            fight: fight);
        void Look(string file)
        {
            fight.Update(TimeSpan.FromSeconds(_seconds), barSeen: true, uiHidden: false);
            fight.Update(TimeSpan.FromSeconds(_seconds + 1), barSeen: true, uiHidden: false);
            var frame = GoldenFrames.Load(file);
            for (var i = 0; i < 25; i++)
            {
                _seconds += 1.0 / 15;
                detector.Process(new CapturedFrame(frame.Width, frame.Height, frame.Stride, frame.Pixels, TimeSpan.FromSeconds(_seconds)), _events);
            }
            for (var t = 0; t <= 25; t++)
            {
                fight.Update(TimeSpan.FromSeconds(_seconds + t), barSeen: false, uiHidden: false); // the fight ends
            }
            _seconds += 30;
        }

        Look(CoolingR);
        Look(Rest);

        var looks = _events.Events.OfType<SkillsUpAtFightStart>().ToList();
        Assert.Equal(2, looks.Count);
        Assert.Equal((string[])[], looks[0].Up);
        Assert.Equal(["r"], looks[0].NotUp);
        Assert.Equal(["r"], looks[1].Up);
    }

    [Fact]
    public void Several_skills_used_together_still_count_as_used()
    {
        Feed(Rest, 3);
        Feed(FlashR, 1);
        Feed(Rest, 5);
        var rest = GoldenFrames.Load(Rest);
        var r = GoldenCells.R720;
        // R and nine more of the 30 cells, as a burst sequence might darken.
        var used = Bar.Where(c => Math.Abs(c.X - r.X) <= 2 && Math.Abs(c.Y - r.Y) <= 2).Append(r).Concat(Bar.Take(9)).ToArray();

        Feed(Faded(rest, 0.5, used), 3);

        Assert.IsType<SkillUsed>(Published[^1]);
    }

    [Fact]
    public void A_bar_dimmed_for_good_is_taken_as_it_is()
    {
        Feed(Rest, 3);
        var dim = Faded(GoldenFrames.Load(Rest), 0.6);
        Feed(dim, 2);
        Assert.True(_detector.Covered);

        Feed(dim, 50);

        Assert.False(_detector.Covered);
    }

    [Theory]
    [InlineData("default", "01_720p_quickslot-white-flash-R_no-boss-bar.png", "02_720p_quickslot-white-flash-F_no-boss-bar.png", "03_720p_boss-bar_buff-timers.png", "04_720p_quickslot-5s-blink-dark-R.png", "11_720p_quickslot-white-flash-fading-R-F_favorites-no-fatal.png")]
    [InlineData("ideal", "14_1440p_quickslots-at-rest_favorites-no-fatal.png", "15_1440p_quickslot-white-flash-R-F_favorites-no-fatal.png", "08_1440p_no-boss-bar_cooldowns_buff-timers.png", "09_1440p_boss-bar_buff-timers.png", "12_1440p_quickslot-5s-blink-bright-E_favorites-no-fatal.png")]
    public void Ordinary_play_is_never_taken_for_a_cover(string uiScale, params string[] files)
    {
        var first = GoldenFrames.Load(files[0]);
        var cells = Cells(new PixelSize(first.Width, first.Height), uiScale);
        var detector = new QuickslotReadyFlashDetector(new QuickslotWatchSource(
            new QuickslotWatchConfig([new WatchedQuickslotCell("a", cells[0])], barCells: cells)));

        foreach (var file in files.Concat(files))
        {
            detector.Process(GoldenFrames.Load(file), _events);
            Assert.False(detector.Covered, file);
        }
    }

    // Cells one pixel left of the game's icons (a box drawn a pixel off, or a size the layout rules round badly), so
    // their first column is the gap beside each icon: scenery, which a skill effect can turn bright.
    [Fact]
    public void Bright_scenery_beside_the_icons_is_not_a_cover()
    {
        QuickslotBox[] cells =
            [.. Cells(new PixelSize(2560, 1440), "ideal").Select(c => new QuickslotBox(c.X - 1, c.Y, c.Width, c.Height))];
        var detector = new QuickslotReadyFlashDetector(new QuickslotWatchSource(new QuickslotWatchConfig(
            [.. cells.Select((box, i) => new WatchedQuickslotCell($"s{i}", box))], barCells: cells)));
        var rest = WithBrightGaps(GoldenFrames.Load("14_1440p_quickslots-at-rest_favorites-no-fatal.png"), cells);
        var flash = WithBrightGaps(GoldenFrames.Load("15_1440p_quickslot-white-flash-R-F_favorites-no-fatal.png"), cells);

        detector.Process(GoldenFrames.Load("14_1440p_quickslots-at-rest_favorites-no-fatal.png"), _events);
        detector.Process(rest, _events);
        Assert.False(detector.Covered);
        detector.Process(flash, _events);

        Assert.False(detector.Covered);
        Assert.Equal(2, Published.OfType<SkillReady>().Count()); // R and F
    }

    private static CapturedFrame WithBrightGaps(CapturedFrame frame, QuickslotBox[] cells)
    {
        var pixels = frame.Pixels.ToArray();
        foreach (var cell in cells)
        {
            for (var y = cell.Y; y < cell.Y + cell.Height; y++)
            {
                pixels.AsSpan(y * frame.Stride + cell.X * 4, 4).Fill(230);
            }
        }
        return new CapturedFrame(frame.Width, frame.Height, frame.Stride, pixels, default);
    }

    private void Feed(string file, int frames) => Feed(GoldenFrames.Load(file), frames);

    private void Feed(CapturedFrame frame, int frames)
    {
        for (var i = 0; i < frames; i++)
        {
            _seconds += 1.0 / 15;
            _detector.Process(
                new CapturedFrame(frame.Width, frame.Height, frame.Stride, frame.Pixels, TimeSpan.FromSeconds(_seconds)),
                _events);
        }
    }

    /// <summary>The rest frame with a flat panel over the left two thirds of the bar, R included.</summary>
    private static CapturedFrame Covered(byte grey)
    {
        var rest = GoldenFrames.Load(Rest);
        var pixels = rest.Pixels.ToArray();
        var left = Bar.Min(c => c.X);
        var right = left + (Bar.Max(c => c.X + c.Width) - left) * 2 / 3;
        for (var y = Bar.Min(c => c.Y); y < Bar.Max(c => c.Y + c.Height); y++)
        {
            pixels.AsSpan(y * rest.Stride + left * 4, (right - left) * 4).Fill(grey);
        }
        return new CapturedFrame(rest.Width, rest.Height, rest.Stride, pixels, default);
    }

    private const string CoolingR = "03_720p_boss-bar_buff-timers.png"; // R dimmed with 8 s to go

    /// <summary>The frame with every pixel of <paramref name="cells"/> (null: the whole frame) scaled by <paramref name="factor"/>.</summary>
    private static CapturedFrame Faded(CapturedFrame frame, double factor, IEnumerable<QuickslotBox>? cells = null)
    {
        var pixels = frame.Pixels.ToArray();
        var boxes = cells?.ToArray() ?? [new QuickslotBox(0, 0, frame.Width, frame.Height)];
        foreach (var box in boxes)
        {
            for (var y = box.Y; y < box.Y + box.Height; y++)
            {
                for (var x = box.X; x < box.X + box.Width; x++)
                {
                    var i = y * frame.Stride + x * 4;
                    for (var c = 0; c < 3; c++)
                    {
                        pixels[i + c] = (byte)Math.Round(pixels[i + c] * factor);
                    }
                }
            }
        }
        return new CapturedFrame(frame.Width, frame.Height, frame.Stride, pixels, default);
    }

    private static QuickslotBox[] Cells(PixelSize client, string uiScale)
    {
        var grid = UiLayout.Quickslots(client, uiScale, new QuickslotBarSetup(QuickslotAlignment.Left, 15))!;
        return [.. from row in Enumerable.Range(0, UiLayout.QuickslotRows)
                   from column in Enumerable.Range(0, grid.Columns)
                   let cell = grid.Cell(row, column)
                   select new QuickslotBox(cell.X, cell.Y, cell.Width, cell.Height)];
    }
}
