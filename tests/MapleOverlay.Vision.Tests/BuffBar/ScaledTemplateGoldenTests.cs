using MapleOverlay.Calibration;
using MapleOverlay.Calibration.Wizard;
using MapleOverlay.Core.Events;
using MapleOverlay.Vision.BuffBar;

namespace MapleOverlay.Vision.Tests.BuffBar;

/// <summary>
/// An icon calibrated at one size, scaled to another (<see cref="TemplateScaling"/>), is found in the maintainer's
/// screenshots at the other size. 720p default is the 1x art and 1440p ideal is that art doubled, so the two scale
/// into each other exactly. Measured on screenshots at every size from 1024x768 to 2560x1440, scaled buff icons matched
/// at 0.8-1.0 (see decisions.md).
/// </summary>
public class ScaledTemplateGoldenTests
{
    private static CalibrationProfile WithoutTemplates(CalibrationProfile profile) =>
        new(profile.Key, profile.IconSize, profile.Regions, []);

    private static (BuffBarDetector Detector, RecordingPublisher Events, IReadOnlyList<ScaledIcon> Scaled) ScaledDetector(
        string targetDefinition, string sourceDefinition)
    {
        var completed = TemplateScaling.Complete(WithoutTemplates(Golden.Profile(targetDefinition)), [Golden.Profile(sourceDefinition)]);
        return (Golden.Detector(completed.Profile), new RecordingPublisher(), completed.Scaled);
    }

    [Fact]
    public void The_720p_fatal_scaled_up_is_found_in_the_1440p_ideal_screenshot()
    {
        var (detector, events, scaled) = ScaledDetector(Golden.Profile1440, Golden.Profile720);

        detector.Process(Golden.Frame(Golden.Screenshot("08_1440p_no-boss-bar_cooldowns_buff-timers.png"), 2.5), events);

        Assert.Equal(2, Assert.Single(scaled).Ratio);
        Assert.IsType<BuffAppeared>(Assert.Single(events.Events));
        var match = Assert.Single(detector.LastMatches);
        Assert.Equal((1490, 1186, 64), (match.X, match.Y, match.Width));
        Assert.True(match.Score > TemplateScaling.WeakScore, $"Score {match.Score:F3}.");
    }

    [Fact]
    public void The_1440p_fatal_scaled_down_is_found_in_the_720p_screenshot()
    {
        var (detector, events, _) = ScaledDetector(Golden.Profile720, Golden.Profile1440);

        detector.Process(Golden.Frame(Golden.Screenshot("03_720p_boss-bar_buff-timers.png"), 2.5), events);

        Assert.IsType<BuffAppeared>(Assert.Single(events.Events));
        var match = Assert.Single(detector.LastMatches);
        Assert.Equal((713, 593, 32), (match.X, match.Y, match.Width));
        Assert.True(match.Score > TemplateScaling.WeakScore, $"Score {match.Score:F3}.");
    }

    [Theory]
    [InlineData(Golden.Profile1440, Golden.Profile720, "14_1440p_quickslots-at-rest_favorites-no-fatal.png")]
    [InlineData(Golden.Profile720, Golden.Profile1440, "10_720p_quickslots-at-rest_favorites-no-fatal.png")]
    public void A_scaled_icon_is_not_found_where_the_buff_is_absent(string target, string source, string screenshot)
    {
        var (detector, events, _) = ScaledDetector(target, source);

        detector.Process(Golden.Frame(Golden.Screenshot(screenshot)), events);

        Assert.Empty(events.Events);
        Assert.True(Assert.Single(detector.LastMatches).Score < 0.55f);
    }
}
