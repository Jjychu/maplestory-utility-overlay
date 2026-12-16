using MapleOverlay.App.Pipeline;
using MapleOverlay.Calibration;
using MapleOverlay.Core;
using MapleOverlay.Core.Detection;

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

    private static CapturedFrame WholeFrame(string file, double seconds = 0)
    {
        var image = TemplateImage.LoadPng(RepoFiles.Screenshot(file));
        return new CapturedFrame(image.Width, image.Height, image.Width * 4, image.Pixels, TimeSpan.FromSeconds(seconds));
    }

    // What capture leaves of a frame it read only in places: the rest is noise.
    private static CapturedFrame ReadOnlyIn(CapturedFrame frame, IReadOnlyList<ClientRect> regions)
    {
        var pixels = new byte[frame.Pixels.Length];
        new Random(7).NextBytes(pixels);
        foreach (var r in regions)
        {
            for (var y = r.Y; y < r.Bottom; y++)
            {
                frame.Pixels.Span.Slice(y * frame.Stride + r.X * 4, r.Width * 4).CopyTo(pixels.AsSpan(y * frame.Stride + r.X * 4));
            }
        }
        return new CapturedFrame(frame.Width, frame.Height, frame.Stride, pixels, frame.Timestamp, regions);
    }

    [Theory]
    [InlineData("08_1440p_no-boss-bar_cooldowns_buff-timers.png", "default", "ideal")]
    [InlineData("28_1440p-default_layout_quickslots-left_8col.png", "ideal", "default")]
    [InlineData("23_1080p-ideal_layout_quickslots-right_15col.png", "default", "ideal")]
    public void Finds_a_switched_ui_size_from_a_frame_read_only_where_the_bar_can_be(string file, string was, string now)
    {
        var whole = WholeFrame(file);
        var area = UiScaleWatcher.Area(new PixelSize(whole.Width, whole.Height))!.Value;
        var bar = new QuickslotBarSetup(
            file.Contains("right") ? QuickslotAlignment.Right : QuickslotAlignment.Left, file.Contains("8col") ? 8 : 15);
        var watcher = new UiScaleWatcher();

        var reports = Enumerable.Range(0, UiScaleWatcher.Agreeing).Select(i =>
        {
            var frame = ReadOnlyIn(WholeFrame(file, i * 4), [area]);
            return watcher.Sample(frame) is { } sample ? watcher.Look(sample, was, bar) : "no sample";
        }).ToList();

        Assert.Equal(now, reports[^1]);
    }

    [Fact]
    public void A_sample_is_the_search_area_not_the_whole_frame_and_comes_every_few_seconds()
    {
        var watcher = new UiScaleWatcher();
        var frame = WholeFrame("08_1440p_no-boss-bar_cooldowns_buff-timers.png");

        var first = watcher.Sample(frame);

        Assert.NotNull(first);
        Assert.True(first.Image.Width * first.Image.Height < frame.Width * frame.Height / 8);
        Assert.Equal(first.Area.Size, first.Image.Size);
        Assert.Null(watcher.Sample(WholeFrame("08_1440p_no-boss-bar_cooldowns_buff-timers.png", 1)));
        Assert.NotNull(watcher.Sample(WholeFrame("08_1440p_no-boss-bar_cooldowns_buff-timers.png", 4)));
    }

    [Fact]
    public void A_frame_that_was_not_read_where_the_bar_can_be_is_not_sampled_and_keeps_the_turn()
    {
        var watcher = new UiScaleWatcher();
        var whole = WholeFrame("08_1440p_no-boss-bar_cooldowns_buff-timers.png");
        var elsewhere = ReadOnlyIn(whole, [new ClientRect(0, 0, 100, 100)]);

        Assert.Null(watcher.Sample(elsewhere));
        Assert.NotNull(watcher.Sample(whole)); // same moment: it wasn't used up
    }

    [Fact]
    public void Sizes_where_the_ratios_look_the_same_need_nothing_read()
    {
        Assert.Null(UiScaleWatcher.Area(new PixelSize(1280, 720)));
        Assert.NotNull(UiScaleWatcher.Area(Size));
    }
}
