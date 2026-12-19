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
        ReadRateSettings? reported = null;
        var view = new ReadRateSettingsView(section, saved => reported = saved);

        view.Rate.Value = 24;
        view.BuffBar.Value = 10;
        view.BindWait.Value = 0.25;

        var saved = section.Get<ReadRateSettings>();
        Assert.Equal(24, saved.FramesPerSecond);
        Assert.Equal(10, saved.BuffBarChecksPerSecond);
        Assert.Equal(0.25, saved.BindEndWaitSeconds);
        Assert.Equal(24, reported!.Rate);
        Assert.Equal(24, new ReadRateSettingsView(section).Rate.Value);
        Assert.Equal(10, new ReadRateSettingsView(section).BuffBar.Value);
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
    public void Nothing_saved_means_todays_behaviour()
    {
        var saved = new InMemorySettingsSection(ReadRateSettings.SectionKey).Get<ReadRateSettings>();

        Assert.Equal(ReadRate.Default, saved.Rate);
        Assert.Equal(30, saved.QuickslotChecks);
        Assert.Equal(30, saved.BuffBarChecks);
        Assert.Equal(30, saved.BossBarChecks);
        Assert.Equal(2.5, saved.MissingBuffSearches);
        Assert.Equal(7.5, saved.FatalSearches);
        Assert.Equal(0.4, saved.BindEndWait);
    }

    [Fact]
    public void Other_saved_values_out_of_range_mean_their_default()
    {
        var saved = new ReadRateSettings
        {
            QuickslotChecksPerSecond = 0, BuffBarChecksPerSecond = 99, BossBarChecksPerSecond = -1,
            MissingBuffSearchesPerSecond = 0, FatalSearchesPerSecond = double.NaN, BindEndWaitSeconds = 50,
        };

        Assert.Equal(30, saved.QuickslotChecks);
        Assert.Equal(30, saved.BuffBarChecks);
        Assert.Equal(30, saved.BossBarChecks);
        Assert.Equal(2.5, saved.MissingBuffSearches);
        Assert.Equal(7.5, saved.FatalSearches);
        Assert.Equal(0.4, saved.BindEndWait);
    }
}
