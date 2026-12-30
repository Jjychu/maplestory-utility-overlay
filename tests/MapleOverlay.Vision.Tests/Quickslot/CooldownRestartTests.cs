using MapleOverlay.Core.Detection;
using MapleOverlay.Core.Events;
using MapleOverlay.Vision.Quickslot;

namespace MapleOverlay.Vision.Tests.Quickslot;

/// <summary>A cooldown number that goes up is a use. Golden screenshots of R: 8 s left in 03, 2 s in 04.</summary>
public class CooldownRestartTests
{
    private const string Rest = "10_720p_quickslots-at-rest_favorites-no-fatal.png";
    private const string EightLeft = "03_720p_boss-bar_buff-timers.png";
    private const string TwoLeft = "04_720p_quickslot-5s-blink-dark-R.png";

    private static readonly TimeSpan Frame = TimeSpan.FromSeconds(1.0 / 15);

    private readonly RecordingPublisher _events = new();
    private CooldownRestartDetector _detector = Detector();
    private TimeSpan _now;

    private static CooldownRestartDetector Detector(params QuickslotLook[] looks) =>
        new(new QuickslotWatchConfig([new WatchedQuickslotCell("skill-r", GoldenCells.R720, Looks: looks)]));

    private void Show(string file, int frames)
    {
        for (var i = 0; i < frames; i++)
        {
            _detector.Process(GoldenFrames.Load(file, _now), _events);
            _now += Frame;
        }
    }

    [Fact]
    public void Going_from_2_to_8_without_a_flash_is_a_use()
    {
        Show(TwoLeft, 8);
        var last = _now - Frame;
        Show(EightLeft, 8);

        var use = Assert.IsType<CooldownRestarted>(Assert.Single(_events.Events));
        Assert.Equal("skill-r", use.SkillId);
        Assert.InRange(use.LastSeen, last - CooldownRestartDetector.ReadInterval - Frame, last);
        Assert.InRange(use.Timestamp, last, last + CooldownRestartDetector.ReadInterval + Frame + Frame);
    }

    [Fact]
    public void A_time_at_rest_between_the_two_changes_nothing()
    {
        Show(TwoLeft, 8);
        Show(Rest, 40);
        Show(EightLeft, 8);

        Assert.IsType<CooldownRestarted>(Assert.Single(_events.Events));
    }

    [Fact]
    public void A_first_number_one_that_falls_and_one_seen_on_a_single_frame_are_no_uses()
    {
        Show(EightLeft, 8);
        Show(Rest, 8);
        Show(TwoLeft, 8);
        Show(EightLeft, 1);
        Show(TwoLeft, 8);

        Assert.Empty(_events.Events);
    }

    [Fact]
    public void After_a_time_unseen_the_first_number_only_tells_where_it_stands()
    {
        Show(TwoLeft, 8);
        _now += CooldownRestartDetector.UnseenFor + Frame;
        Show(EightLeft, 8);

        Assert.Empty(_events.Events);
    }

    [Fact]
    public void A_cell_with_two_skills_is_left_out()
    {
        _detector = Detector(new QuickslotLook("skill-r", null), new QuickslotLook("other", null));
        Show(TwoLeft, 8);
        Show(EightLeft, 8);

        Assert.Empty(_events.Events);
    }
}
