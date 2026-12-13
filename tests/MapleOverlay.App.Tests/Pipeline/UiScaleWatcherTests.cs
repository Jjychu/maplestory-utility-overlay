using MapleOverlay.App.Pipeline;
using MapleOverlay.Calibration;

namespace MapleOverlay.App.Tests.Pipeline;

public class UiScaleWatcherTests
{
    private static readonly PixelSize Size = new(2560, 1440);
    private static readonly QuickslotBarSetup Bar = new(QuickslotAlignment.Left, 15);

    private static string? Look(UiScaleWatcher watcher, string found, string current, QuickslotBarSetup? seen = null) =>
        watcher.Observe(Size, (found, seen ?? Bar), current, Bar);

    [Fact]
    public void Reports_a_switch_only_after_it_is_seen_several_times_in_a_row()
    {
        var watcher = new UiScaleWatcher();

        Assert.Null(Look(watcher, "ideal", "default"));
        Assert.Null(Look(watcher, "ideal", "default"));
        Assert.Null(Look(watcher, "default", "default")); // the run is broken
        Assert.Null(Look(watcher, "ideal", "default"));
        Assert.Null(Look(watcher, "ideal", "default"));
        Assert.Equal("ideal", Look(watcher, "ideal", "default"));
    }

    [Fact]
    public void Ignores_a_bar_that_is_not_the_confirmed_one()
    {
        var watcher = new UiScaleWatcher();
        for (var i = 0; i < UiScaleWatcher.Agreeing + 1; i++)
        {
            Assert.Null(Look(watcher, "ideal", "default", new(QuickslotAlignment.Right, 15)));
            Assert.Null(Look(watcher, "ideal", "default", new(QuickslotAlignment.Left, 4)));
        }
    }

    [Theory]
    [InlineData("08_1440p_no-boss-bar_cooldowns_buff-timers.png", "default", "ideal")]
    [InlineData("28_1440p-default_layout_quickslots-left_8col.png", "ideal", "default")]
    [InlineData("24_1080p-ideal_layout_quickslots-left_8col.png", "default", "ideal")]
    [InlineData("22_1080p-default_layout_quickslots-left_8col.png", "ideal", "default")]
    [InlineData("20_1080p-default_layout_quickslots-right_15col.png", "ideal", "default")]
    [InlineData("23_1080p-ideal_layout_quickslots-right_15col.png", "default", "ideal")]
    public void Finds_a_switched_ui_size_on_real_screenshots(string file, string was, string now)
    {
        var frame = TemplateImage.LoadPng(RepoFiles.Screenshot(file));
        var bar = new QuickslotBarSetup(
            file.Contains("right") ? QuickslotAlignment.Right : QuickslotAlignment.Left, file.Contains("8col") ? 8 : 15);
        var watcher = new UiScaleWatcher();

        var reports = Enumerable.Range(0, UiScaleWatcher.Agreeing).Select(_ => watcher.Look(frame, was, bar)).ToList();
        Assert.Equal(now, reports[^1]);
        Assert.Null(watcher.Look(frame, now, bar)); // and then it stays
    }

    [Fact]
    public void Sizes_where_the_ratios_look_the_same_are_not_watched()
    {
        Assert.False(UiLayout.UiScalesDiffer(new(1280, 720)));
        Assert.False(UiLayout.UiScalesDiffer(new(1366, 768)));
        Assert.True(UiLayout.UiScalesDiffer(Size));
    }
}
