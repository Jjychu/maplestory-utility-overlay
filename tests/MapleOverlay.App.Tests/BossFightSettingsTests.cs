using MapleOverlay.App.Settings;
using MapleOverlay.TestSupport;
using MapleOverlay.Vision.BossBar;

namespace MapleOverlay.App.Tests;

public class BossFightSettingsTests
{
    [Fact]
    public void The_end_wait_starts_at_20_seconds_and_the_slider_saves_and_reports_a_change() => StaThread.Run(() =>
    {
        var section = new InMemorySettingsSection(BossFightSettings.SectionKey);
        TimeSpan? reported = null;
        var view = new BossFightSettingsView(section, endAfter => reported = endAfter);
        Assert.Equal(20, view.EndAfter.Value);

        view.EndAfter.Value = 45;

        Assert.Equal(45, section.Get<BossFightSettings>().EndAfterSeconds);
        Assert.Equal(TimeSpan.FromSeconds(45), reported);
        Assert.Equal(45, new BossFightSettingsView(section).EndAfter.Value);
    });

    [Fact]
    public void A_saved_value_out_of_range_is_kept_within_the_trackers_limits()
    {
        Assert.Equal(BossFightTracker.MinEndAfter, new BossFightSettings { EndAfterSeconds = 0 }.EndAfter);
        Assert.Equal(BossFightTracker.MaxEndAfter, new BossFightSettings { EndAfterSeconds = 9999 }.EndAfter);
    }
}
