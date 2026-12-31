using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using MapleOverlay.App.Alerts;
using MapleOverlay.App.Overlay;
using MapleOverlay.Core.Alerts;
using MapleOverlay.TestSupport;

namespace MapleOverlay.App.Tests.Alerts;

/// <summary>The same skill ready again while its banner shows: sideways copies, a counter, or replace.</summary>
public class BannerRepeatTests
{
    [Fact]
    public void Setting_defaults_to_sideways_overlap_and_reads_leniently()
    {
        Assert.Equal(BannerRepeat.Counter, new AlertSettings().BannerRepeat);
        var section = new InMemorySettingsSection(AlertSettings.SectionKey);
        section.Set(new Dictionary<string, object?> { ["bannerRepeat"] = "counter", ["volume"] = 0.25 });
        Assert.Equal(BannerRepeat.Counter, section.Get<AlertSettings>().BannerRepeat);
        section.Set(new Dictionary<string, object?> { ["bannerRepeat"] = "bogus", ["volume"] = 0.25 });
        Assert.Equal(BannerRepeat.SidewaysOverlap, section.Get<AlertSettings>().BannerRepeat);
        Assert.Equal(0.25, section.Get<AlertSettings>().Volume);
    }

    [Theory]
    [InlineData(0, 100, new[] { 100, 117, 134 })]   // lined up on the left: newer copies go right
    [InlineData(1, 500, new[] { 500, 517, 534 })]   // centre: right
    [InlineData(2, 900, new[] { 900, 883, 866 })]   // lined up on the right: left
    [InlineData(1, 1060, new[] { 1060, 1043, 1026 })] // no room on the right: left instead
    [InlineData(2, 10, new[] { 10, 27, 44 })]       // no room on the left: right instead
    public void Sideways_copies_step_toward_the_side_that_stays_on_screen(int column, int baseX, int[] expected)
    {
        Assert.Equal(expected, BannerLayout.RepeatOffsets(baseX, 200, 3, 17, column, 1280));
    }

    [Fact]
    public void Sideways_copies_never_leave_the_area()
    {
        var xs = BannerLayout.RepeatOffsets(0, 1270, 3, 17, 0, 1280);
        Assert.All(xs, x => Assert.InRange(x, 0, 10));
        Assert.Empty(BannerLayout.RepeatOffsets(0, 100, 0, 17, 0, 1280));
    }

    [Fact]
    public void The_counter_sits_left_of_the_banner_and_moves_right_near_the_left_edge()
    {
        Assert.Equal(500 - 6 - 40, BannerLayout.CounterX(500, 200, 40, 6, 1280));
        Assert.Equal(24 + 200 + 6, BannerLayout.CounterX(24, 200, 40, 6, 1280)); // no room on the left
        Assert.Equal(1280 - 40, BannerLayout.CounterX(10, 1300, 40, 6, 1280)); // never off screen
    }

    private static (BannerService Service, InMemorySettingsSection Alerts, FakeFocus Focus) Make(BannerRepeat repeat, BannerCombine combine = BannerCombine.Stacked)
    {
        var alerts = new InMemorySettingsSection(AlertSettings.SectionKey);
        alerts.Set(new AlertSettings { BannerRepeat = repeat, BannerCombine = combine });
        var layout = new WidgetLayout(new InMemorySettingsSection(WidgetLayout.SectionKey));
        layout.SetScale(BannerPosition.LayoutKey, 1.5, new PixelPoint(0, 0));
        var focus = new FakeFocus();
        var service = new BannerService(alerts, () => new PixelRect(0, 0, 1280, 720), Dispatcher.CurrentDispatcher, new BannerPosition(alerts, layout), focus);
        return (service, alerts, focus);
    }

    private static void Run(Action action) => StaThread.Run(() =>
    {
        try
        {
            action();
        }
        finally
        {
            Dispatcher.CurrentDispatcher.InvokeShutdown();
        }
    });

    [Fact]
    public void Sideways_piles_up_copies_of_the_same_skill_up_to_the_cap()
    {
        Run(() =>
        {
            var (service, _, focus) = Make(BannerRepeat.SidewaysOverlap);
            service.ShowNow("Available", null, "skill-a");
            service.ShowNow("Available", null, "skill-b");
            service.ShowNow("Available", null, "skill-a");
            Assert.Equal((1, 2, false), service.Inspect("skill-a"));

            for (var i = 0; i < 5; i++)
            {
                service.ShowNow("Available", null, "skill-a");
            }
            Assert.Equal(BannerLayout.MaxRepeatCopies, service.Inspect("skill-a")!.Value.Copies); // capped
            Assert.Equal(2, service.Count); // still one slot per skill

            focus.Set(false); // focus loss takes the copies too
            Assert.Null(service.Inspect("skill-a"));
            Assert.Equal(0, service.Count);
            service.Dispose();
        });
    }

    [Fact]
    public void Counter_counts_repeats_and_replace_keeps_one_plain_banner()
    {
        Run(() =>
        {
            var (counter, _, _) = Make(BannerRepeat.Counter, BannerCombine.OnTop);
            counter.ShowNow("Available", null, "skill-a");
            Assert.Equal((1, 1, false), counter.Inspect("skill-a"));
            counter.ShowNow("Available", null, "skill-a");
            counter.ShowNow("Available", null, "skill-a");
            Assert.Equal((3, 1, true), counter.Inspect("skill-a"));
            counter.ShowNow("Available", null, "skill-b"); // on top: the other skill takes the spot
            Assert.Null(counter.Inspect("skill-a"));
            counter.ShowNow("Available", null, "skill-a");
            Assert.Equal((1, 1, false), counter.Inspect("skill-a")); // gone, so the count starts over
            counter.Dispose();

            var (replace, _, _) = Make(BannerRepeat.Replace);
            replace.ShowNow("Available", null, "skill-a");
            replace.ShowNow("Available", null, "skill-a");
            Assert.Equal((1, 1, false), replace.Inspect("skill-a"));
            replace.Dispose();
        });
    }

    [Fact]
    public void Untagged_banners_always_replace()
    {
        Run(() =>
        {
            var (service, _, _) = Make(BannerRepeat.Counter);
            service.ShowNow("Test", null, null);
            service.ShowNow("Test", null, null);
            Assert.Equal((1, 1, false), service.Inspect(null));
            service.Dispose();
        });
    }

    [Fact]
    public void The_counter_badge_matches_the_scaled_banner_and_reads_nx()
    {
        StaThread.Run(() =>
        {
            var metrics = BannerMetrics.ForScaled(720, 2);
            var root = BannerService.BuildBanner("Available", null, metrics, 1, 3, out var counter, out _);
            var badge = Assert.IsType<Border>(counter);
            Assert.Equal(metrics.Height, badge.Height, 6);
            Assert.Equal("3x", Assert.IsType<TextBlock>(badge.Child).Text);
            Assert.Equal(metrics.FontSize, ((TextBlock)badge.Child).FontSize, 6);

            root.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            var plate = BannerService.BuildContent("Available", null, metrics);
            plate.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            Assert.Equal(plate.DesiredSize, root.DesiredSize); // the counter takes no layout room

            BannerService.BuildBanner("Available", null, metrics, 1, 1, out var none, out _);
            Assert.Null(none);
        });
    }

    [Fact]
    public void The_banner_card_saves_the_repeat_choice_and_test_repeat_uses_one_key()
    {
        StaThread.Run(() =>
        {
            var settings = new InMemorySettingsSection(AlertSettings.SectionKey);
            var fake = new FakeAlertServices();
            var view = new BannerSettingsCard(settings, fake, () => { });
            Assert.Equal(BannerRepeat.Counter, view.RepeatBox.SelectedValue);

            view.RepeatBox.SelectedValue = BannerRepeat.SidewaysOverlap;
            Assert.Equal(BannerRepeat.SidewaysOverlap, settings.Get<AlertSettings>().BannerRepeat);

            view.TestRepeat.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
            Assert.Equal("alerts-test-repeat", Assert.Single(fake.BannerKeys));
        });
    }

    private sealed class FakeFocus : IGameFocus
    {
        public bool IsGameFocused { get; private set; } = true;

        public event EventHandler<bool>? GameFocusChanged;

        public void Set(bool focused)
        {
            IsGameFocused = focused;
            GameFocusChanged?.Invoke(this, focused);
        }
    }
}
