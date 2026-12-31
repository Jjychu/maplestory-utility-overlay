using System.Windows.Controls;
using MapleOverlay.App.Settings;
using MapleOverlay.Features.Common;
using MapleOverlay.TestSupport;
using MapleOverlay.Vision.BossBar;

namespace MapleOverlay.App.Tests;

public class BossFightSettingsTests
{
    [Fact]
    public void The_end_wait_starts_at_15_seconds_and_the_slider_saves_and_reports_a_change() => StaThread.Run(() =>
    {
        var section = new InMemorySettingsSection(BossFightSettings.SectionKey);
        TimeSpan? reported = null;
        var view = new BossFightSettingsView(section, endAfter => reported = endAfter);
        Assert.Equal(15, view.EndAfter.Value);

        view.EndAfter.Value = 45;

        Assert.Equal(45, section.Get<BossFightSettings>().EndAfterSeconds);
        Assert.Equal(TimeSpan.FromSeconds(45), reported);
        Assert.Equal(45, new BossFightSettingsView(section).EndAfter.Value);
    });

    [Fact]
    public void The_slider_and_the_box_move_together_within_the_trackers_limits() => StaThread.Run(() =>
    {
        var section = new InMemorySettingsSection(BossFightSettings.SectionKey);
        var view = new BossFightSettingsView(section);
        var row = Assert.IsType<SettingRow>(Assert.Single(view.Children));
        var pair = Assert.IsType<SliderBox>(row.Control);
        var slider = pair.Children.OfType<Slider>().Single();
        Assert.Same(view.EndAfter, pair.Box);
        Assert.Equal("Fight Ends After", row.Label);
        Assert.Equal((5d, 120d, 1d, 15d), (slider.Minimum, slider.Maximum, slider.TickFrequency, slider.Value));

        slider.Value = 30;
        Assert.Equal("30 s", view.EndAfter.Text);
        Assert.Equal(30, section.Get<BossFightSettings>().EndAfterSeconds);

        view.EndAfter.Type("500");
        Assert.Equal(120, slider.Value);
        Assert.Equal(120, section.Get<BossFightSettings>().EndAfterSeconds);
    });

    [Fact]
    public void A_saved_value_out_of_range_is_kept_within_the_trackers_limits()
    {
        Assert.Equal(BossFightTracker.MinEndAfter, new BossFightSettings { EndAfterSeconds = 0 }.EndAfter);
        Assert.Equal(BossFightTracker.MaxEndAfter, new BossFightSettings { EndAfterSeconds = 9999 }.EndAfter);
    }
}
