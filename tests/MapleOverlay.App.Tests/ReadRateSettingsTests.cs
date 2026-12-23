using MapleOverlay.App.Settings;
using MapleOverlay.Core.Detection;
using MapleOverlay.TestSupport;

namespace MapleOverlay.App.Tests;

public class ReadRateSettingsTests
{
    [Fact]
    public void The_name_check_interval_is_saved_reported_and_reset() => StaThread.Run(() =>
    {
        var section = new InMemorySettingsSection(ReadRateSettings.SectionKey);
        double reported = 0;
        var view = new ReadRateSettingsView(section, saved => reported = saved.NameCheck);
        Assert.Equal(1, view.NameCheck.Value);

        view.NameCheck.Value = 2.5;
        Assert.Equal(2.5, reported);
        Assert.Equal(2.5, section.Get<ReadRateSettings>().NameCheck);

        view.NameCheck.Value = 1;
        Assert.Equal(1, reported);
    });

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
        Assert.Equal(15, saved.QuickslotChecks);
        Assert.Equal(15, saved.BuffBarChecks);
        Assert.Equal(15, saved.BossBarChecks);
        Assert.Equal(2.5, saved.MissingBuffSearches);
        Assert.Equal(7.5, saved.FatalSearches);
        Assert.Equal(0.4, saved.BindEndWait);
    }

    [Fact]
    public void Other_saved_values_out_of_range_mean_every_read_or_their_default()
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

    [Fact]
    public void Reset_all_puts_every_setting_back_to_its_default() => StaThread.Run(() =>
    {
        var section = new InMemorySettingsSection(ReadRateSettings.SectionKey);
        var view = new ReadRateSettingsView(section);
        view.Rate.Value = 30;
        view.Quickslots.Value = 5;
        view.MissingBuff.Value = 10;
        view.BindWait.Value = 1;

        var reset = view.Children.OfType<System.Windows.Controls.Button>().Single(b => (string)b.Content == "Reset all");
        reset.RaiseEvent(new System.Windows.RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));

        var saved = section.Get<ReadRateSettings>();
        Assert.Equal(15, saved.FramesPerSecond);
        Assert.Equal(15, saved.QuickslotChecksPerSecond);
        Assert.Equal(2.5, saved.MissingBuffSearchesPerSecond);
        Assert.Equal(0.4, saved.BindEndWaitSeconds);
        Assert.Equal(15, view.Rate.Value);
    });

    [Fact]
    public void A_rows_reset_button_resets_only_that_row() => StaThread.Run(() =>
    {
        var section = new InMemorySettingsSection(ReadRateSettings.SectionKey);
        var view = new ReadRateSettingsView(section);
        view.Rate.Value = 25;
        view.Fatal.Value = 3;

        var row = (System.Windows.Controls.DockPanel)view.Fatal.Parent;
        var reset = row.Children.OfType<System.Windows.Controls.Button>().Single();
        reset.RaiseEvent(new System.Windows.RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));

        var saved = section.Get<ReadRateSettings>();
        Assert.Equal(7.5, saved.FatalSearchesPerSecond);
        Assert.Equal(25, saved.FramesPerSecond);
    });

    [Fact]
    public void The_search_sliders_reach_the_most_the_read_rate_allows() => StaThread.Run(() =>
    {
        var view = new ReadRateSettingsView(new InMemorySettingsSection(ReadRateSettings.SectionKey));

        Assert.Equal(30, view.MissingBuff.Maximum);
        Assert.Equal(30, view.Fatal.Maximum);
        view.MissingBuff.Value = 30;
        Assert.Equal(30, new ReadRateSettings { MissingBuffSearchesPerSecond = 30 }.MissingBuffSearches);
    });

    [Fact]
    public void A_group_set_above_the_read_rate_is_labelled_every_read() => StaThread.Run(() =>
    {
        var view = new ReadRateSettingsView(new InMemorySettingsSection(ReadRateSettings.SectionKey));
        view.Rate.Value = 10;
        view.Quickslots.Value = 20;
        var label = ((System.Windows.Controls.DockPanel)view.Quickslots.Parent).Children
            .OfType<System.Windows.Controls.TextBlock>().Last();

        Assert.Equal("every read", label.Text);

        view.Rate.Value = 30;
        Assert.Equal("20 /s", label.Text);
    });

    [Fact]
    public void The_bind_end_wait_slider_has_the_shortest_wait_on_the_right() => StaThread.Run(() =>
    {
        var section = new InMemorySettingsSection(ReadRateSettings.SectionKey);
        var view = new ReadRateSettingsView(section);

        Assert.True(view.BindWait.IsDirectionReversed);
        Assert.Equal(0.1, view.BindWait.Minimum);
        Assert.Equal(2, view.BindWait.Maximum);
        Assert.False(view.BuffBar.IsDirectionReversed);

        view.BindWait.Value = 0.1; // the right end
        Assert.Equal(0.1, section.Get<ReadRateSettings>().BindEndWaitSeconds);
    });

    [Fact]
    public void The_tip_suggests_lowering_the_reads_when_every_part_checks_less_often() => StaThread.Run(() =>
    {
        var view = new ReadRateSettingsView(new InMemorySettingsSection(ReadRateSettings.SectionKey));
        var tip = view.Children.OfType<System.Windows.Controls.TextBlock>().Single(t => t.Text.StartsWith("Tip:") || t.Text.Length == 0);
        Assert.Equal(System.Windows.Visibility.Collapsed, tip.Visibility); // 15 reads, parts at 15

        view.Rate.Value = 30;
        Assert.Equal(System.Windows.Visibility.Visible, tip.Visibility);
        Assert.Contains("15", tip.Text);

        view.Quickslots.Value = 30;
        Assert.Equal(System.Windows.Visibility.Collapsed, tip.Visibility); // one part can use every read

        view.Quickslots.Value = 10;
        view.BuffBar.Value = 10;
        view.BossBar.Value = 10;
        view.Rate.Value = 12;
        Assert.Contains("10", tip.Text);
        view.Rate.Value = 9;
        Assert.Equal(System.Windows.Visibility.Collapsed, tip.Visibility); // reads can't go lower than the parts anyway
    });

    [Fact]
    public void Missing_buff_search_has_a_red_exclamation_mark_that_warns_about_cpu() => StaThread.Run(() =>
    {
        var view = new ReadRateSettingsView(new InMemorySettingsSection(ReadRateSettings.SectionKey));

        var mark = Assert.IsType<System.Windows.Controls.TextBlock>(view.MissingBuffWarning);
        Assert.Equal("!", mark.Text);
        Assert.Equal(System.Windows.Media.Brushes.Red, mark.Foreground);
        Assert.Contains("CPU", (string)mark.ToolTip);
        Assert.Same(((System.Windows.Controls.DockPanel)view.MissingBuff.Parent), mark.Parent);
    });

    [Fact]
    public void A_search_at_the_cap_says_every_read_or_every_check_by_what_limits_it() => StaThread.Run(() =>
    {
        var view = new ReadRateSettingsView(new InMemorySettingsSection(ReadRateSettings.SectionKey));
        var label = ((System.Windows.Controls.DockPanel)view.Fatal.Parent).Children
            .OfType<System.Windows.Controls.TextBlock>().Last();
        view.Fatal.Value = 30;

        Assert.Equal("every read", label.Text); // the buff bar checks every read (15 of 15)

        view.Rate.Value = 30;
        view.BuffBar.Value = 10;
        Assert.Equal("every check", label.Text); // limited by the buff bar's 10 a second, not the reads
    });
}
