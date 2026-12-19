using MapleOverlay.App.Settings;
using MapleOverlay.Core.Detection;
using MapleOverlay.TestSupport;

namespace MapleOverlay.App.Tests;

public class ReadRateSettingsTests
{
    [Fact]
    public void The_slider_starts_at_15_and_runs_from_8_to_30() => StaThread.Run(() =>
    {
        var view = new ReadRateSettingsView(new InMemorySettingsSection(ReadRateSettings.SectionKey));

        Assert.Equal(15, view.Rate.Value);
        Assert.Equal(8, view.Rate.Minimum);
        Assert.Equal(30, view.Rate.Maximum);
    });

    [Fact]
    public void Moving_the_slider_saves_the_value_and_reports_it_at_once() => StaThread.Run(() =>
    {
        var section = new InMemorySettingsSection(ReadRateSettings.SectionKey);
        double? reported = null;
        var view = new ReadRateSettingsView(section, fps => reported = fps);

        view.Rate.Value = 24;

        Assert.Equal(24, section.Get<ReadRateSettings>().FramesPerSecond);
        Assert.Equal(24, reported);
        Assert.Equal(24, new ReadRateSettingsView(section).Rate.Value);
    });

    [Theory]
    [InlineData(0)]
    [InlineData(7)]
    [InlineData(31)]
    [InlineData(-3)]
    [InlineData(9999)]
    public void A_saved_value_out_of_range_means_15(int saved)
    {
        Assert.Equal(15, new ReadRateSettings { FramesPerSecond = saved }.Rate);

        var section = new InMemorySettingsSection(ReadRateSettings.SectionKey);
        section.Set(new ReadRateSettings { FramesPerSecond = saved });
        StaThread.Run(() => Assert.Equal(15, new ReadRateSettingsView(section).Rate.Value));
    }

    [Fact]
    public void Nothing_saved_means_15() =>
        Assert.Equal(ReadRate.Default, new InMemorySettingsSection(ReadRateSettings.SectionKey).Get<ReadRateSettings>().Rate);
}
