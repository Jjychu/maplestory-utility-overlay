using MapleOverlay.Calibration;
using MapleOverlay.Core.Calibration;
using MapleOverlay.Core.Events;

namespace MapleOverlay.Vision.Tests.BuffBar;

public class BuffCoverGuardTests
{
    private const string Shot = "03_720p_boss-bar_buff-timers.png";

    [Fact]
    public void A_covered_favorites_panel_does_not_report_its_buff_gone()
    {
        var (detector, clear, covered, events) = Setup();

        for (var i = 0; i < 3; i++)
        {
            detector.Process(Golden.Frame(clear, i), events);
        }
        for (var i = 3; i < 13; i++)
        {
            detector.Process(Golden.Frame(covered, i), events);
        }
        detector.Process(Golden.Frame(clear, 13), events);

        Assert.IsType<BuffAppeared>(Assert.Single(events.Events));
    }

    [Fact]
    public void A_cover_that_stays_is_reported_in_the_end()
    {
        var (detector, clear, covered, events) = Setup();

        detector.Process(Golden.Frame(clear), events);
        foreach (var second in new[] { 1, 2, 32, 33, 34 })
        {
            detector.Process(Golden.Frame(covered, second), events);
        }

        Assert.IsType<BuffDisappeared>(events.Events[^1]);
    }

    [Fact]
    public void A_cover_long_after_an_earlier_one_is_held_too()
    {
        var (detector, clear, covered, events) = Setup();

        detector.Process(Golden.Frame(clear, 0), events);
        detector.Process(Golden.Frame(covered, 1), events);
        detector.Process(Golden.Frame(clear, 2), events);
        foreach (var second in new[] { 40, 41, 42, 43 })
        {
            detector.Process(Golden.Frame(covered, second), events);
        }

        Assert.IsType<BuffAppeared>(Assert.Single(events.Events));
    }

    private static (MapleOverlay.Vision.BuffBar.BuffBarDetector, TemplateImage, TemplateImage, RecordingPublisher) Setup()
    {
        var profile = Golden.Profile(Golden.Profile720);
        Assert.True(profile.TryGetRegion(KnownRegions.BuffFavorites, out var favorites));
        var clear = Golden.Screenshot(Shot);
        return (Golden.Detector(profile), clear, Golden.Cover(clear, favorites), new RecordingPublisher());
    }
}
