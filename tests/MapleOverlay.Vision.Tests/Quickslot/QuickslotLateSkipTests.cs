using MapleOverlay.Core.Detection;
using MapleOverlay.Core.Events;
using MapleOverlay.Vision.Quickslot;

namespace MapleOverlay.Vision.Tests.Quickslot;

/// <summary>
/// A cooldown reset some time after the skill was used: the cell went dark and showed its cooldown number, then flashed
/// while the number still had a while to go. Golden screenshots of R on cooldown (8 s in 03, 2 s in 04) stand in for it.
/// </summary>
public class QuickslotLateSkipTests
{
    private const string Rest = "10_720p_quickslots-at-rest_favorites-no-fatal.png";
    private const string FlashR = "01_720p_quickslot-white-flash-R_no-boss-bar.png";
    private const string EightLeft = "03_720p_boss-bar_buff-timers.png";
    private const string TwoLeft = "04_720p_quickslot-5s-blink-dark-R.png";

    private static readonly TimeSpan Frame = TimeSpan.FromSeconds(1.0 / 15);

    private QuickslotReadyFlashDetector _detector = Detector(readsCooldown: true);

    private static QuickslotReadyFlashDetector Detector(bool readsCooldown) =>
        new(new QuickslotWatchSource(new QuickslotWatchConfig(
            [new WatchedQuickslotCell("skill-r", GoldenCells.R720, ReadsCooldown: readsCooldown)])));

    private readonly RecordingPublisher _events = new();

    private TimeSpan _now;

    private void Show(string file, int frames = 1)
    {
        for (var i = 0; i < frames; i++)
        {
            _detector.Process(GoldenFrames.Load(file, _now), _events);
            _now += Frame;
        }
    }

    // Ready once, seen at rest, then used: R goes dark and shows its cooldown number.
    private void UseAndCoolDown(string cooldown)
    {
        Show(Rest, 2);
        Show(FlashR);
        Show(Rest, 3);
        Show(cooldown, 8); // read when it has been dark for two frames, and again 0.2 s later
    }

    private SkillReady LastReady => _events.Events.OfType<SkillReady>().Last();

    [Fact]
    public void A_flash_while_the_number_still_says_8_is_a_skip()
    {
        UseAndCoolDown(EightLeft);
        Assert.Equal(8, _detector.LastCells.Single().Cooldown);
        Assert.Contains(_events.Events, e => e is SkillUsed);

        Show(FlashR);

        Assert.Equal(2, _events.Events.OfType<SkillReady>().Count());
        Assert.True(LastReady.Skipped);
    }

    [Fact]
    public void A_skill_not_marked_as_resetting_mid_cooldown_is_not_read()
    {
        _detector = Detector(readsCooldown: false);
        UseAndCoolDown(EightLeft);
        Assert.Null(_detector.LastCells.Single().Cooldown);

        Show(FlashR);

        Assert.False(LastReady.Skipped);
    }

    [Fact]
    public void A_flash_when_the_number_has_run_out_is_not_a_skip()
    {
        UseAndCoolDown(TwoLeft);
        _now += TimeSpan.FromSeconds(2) - Frame; // the last "2" was seen 2 s before the flash

        Show(FlashR);

        Assert.False(LastReady.Skipped);
    }

    [Fact]
    public void A_flash_soon_after_the_number_said_2_is_a_skip()
    {
        UseAndCoolDown(TwoLeft);
        _now += TimeSpan.FromSeconds(0.3);

        Show(FlashR);

        Assert.True(LastReady.Skipped);
    }

    [Fact]
    public void Without_a_number_read_a_flash_after_the_cell_went_dark_is_not_a_skip()
    {
        // The dark blink frame with its number covered: dark, but nothing to read.
        Show(Rest, 2);
        Show(FlashR);
        Show(Rest, 3);
        _detector.Process(Darkened(GoldenFrames.Load(Rest, _now)), _events);
        _now += Frame;
        _detector.Process(Darkened(GoldenFrames.Load(Rest, _now)), _events);
        _now += Frame;
        _detector.Process(Darkened(GoldenFrames.Load(Rest, _now)), _events);
        _now += Frame;
        Assert.Null(_detector.LastCells.Single().Cooldown);
        Assert.Contains(_events.Events, e => e is SkillUsed);

        Show(FlashR);

        Assert.False(LastReady.Skipped);
    }

    [Fact]
    public void Every_dark_frame_is_read_until_a_number_is_believed_then_only_every_so_often()
    {
        Show(Rest, 2);
        Show(FlashR);
        Show(Rest, 3);
        Show(EightLeft, 2); // read on both dark frames: believed

        Assert.Equal((8, 8), (_detector.LastCells.Single().Cooldown, _detector.LastCells.Single().CooldownRead));
        Show(EightLeft);
        Assert.Equal((8, (int?)null), (_detector.LastCells.Single().Cooldown, _detector.LastCells.Single().CooldownRead));
        _now += QuickslotReadyFlashDetector.ReadInterval;
        Show(EightLeft);
        Assert.Equal(8, _detector.LastCells.Single().CooldownRead);
    }

    [Fact]
    public void A_reset_one_frame_after_the_cell_went_dark_is_a_skip_by_the_single_read()
    {
        Show(Rest, 2);
        Show(FlashR);
        Show(Rest, 3);
        Show(EightLeft); // one dark frame: read once, not yet believed

        Assert.Equal((null, 8), (_detector.LastCells.Single().Cooldown, _detector.LastCells.Single().CooldownRead));
        Show(FlashR);

        Assert.True(LastReady.Skipped);
    }

    [Fact]
    public void The_number_is_forgotten_at_the_flash()
    {
        UseAndCoolDown(EightLeft);
        Show(FlashR);
        Show(Rest, 3);

        Assert.Null(_detector.LastCells.Single().Cooldown);
    }

    // The R cell at half brightness, a cooldown overlay with no number on it.
    private static CapturedFrame Darkened(CapturedFrame frame)
    {
        var pixels = frame.Pixels.ToArray();
        var box = GoldenCells.R720;
        for (var y = box.Y; y < box.Y + box.Height; y++)
        {
            for (var x = box.X; x < box.X + box.Width; x++)
            {
                var at = y * frame.Stride + x * CapturedFrame.BytesPerPixel;
                for (var c = 0; c < 3; c++)
                {
                    pixels[at + c] = (byte)(pixels[at + c] / 2);
                }
            }
        }
        return new CapturedFrame(frame.Width, frame.Height, frame.Stride, pixels, frame.Timestamp);
    }
}
