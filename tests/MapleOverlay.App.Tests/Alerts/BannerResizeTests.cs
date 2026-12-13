using System.Windows;
using System.Windows.Controls;
using MapleOverlay.App.Alerts;
using MapleOverlay.App.Overlay;
using MapleOverlay.Core.Alerts;
using MapleOverlay.TestSupport;

namespace MapleOverlay.App.Tests.Alerts;

public class BannerResizeTests
{
    private static readonly PixelRect Game = new(300, 200, 1280, 720);

    [Fact]
    public void The_scale_multiplies_every_size_from_the_game_window_height()
    {
        var m = BannerMetrics.For(720);
        Assert.Equal(m, BannerMetrics.ForScaled(720, 1));

        var big = BannerMetrics.ForScaled(720, 2);
        Assert.Equal(84, big.Height);
        Assert.Equal(2 * m.MinWidth, big.MinWidth);
        Assert.Equal(BannerMetrics.For(1440), big); // 200 % at 720p is the 1440p banner
        Assert.True(big.FontSize > m.FontSize && big.Gap > m.Gap && big.IconSize > m.IconSize);

        Assert.Equal(21, BannerMetrics.ForScaled(720, 0.5).Height);
        Assert.Equal(BannerMetrics.ForScaled(720, WidgetLayout.MaxScale), BannerMetrics.ForScaled(720, 50)); // clamped to 400 %
        Assert.Equal(m, BannerMetrics.ForScaled(720, double.NaN));
    }

    [Fact]
    public void The_scale_is_saved_with_the_banners_layout_entry_and_survives_placement_changes()
    {
        var alerts = new InMemorySettingsSection(AlertSettings.SectionKey);
        alerts.Set(new AlertSettings { BannerPlacement = BannerPlacement.TopCenter }); // the preset these expect
        var layoutSection = new InMemorySettingsSection(WidgetLayout.SectionKey);
        var position = new BannerPosition(alerts, new WidgetLayout(layoutSection));
        Assert.Equal(1, position.Scale); // nothing saved: 100 %

        position.ResizeTo(1.5, Game);

        Assert.Equal(1.5, new WidgetLayout(layoutSection).GetScale(BannerPosition.LayoutKey));
        Assert.Equal(BannerPlacement.TopCenter, alerts.Get<AlertSettings>().BannerPlacement); // resizing doesn't switch to Custom
        var rect = position.AnchorFor(Game).Rect;
        Assert.Equal((284, 63), (rect.Width, rect.Height)); // 150 % of the 189 x 42 banner

        position.MoveTo(new PixelPoint(40, 600));
        alerts.Set(new AlertSettings { BannerPlacement = BannerPlacement.BottomRight });
        Assert.Equal(1.5, position.Scale); // dragging and picking a preset keep the size
        Assert.Equal(63, position.MetricsFor(Game).Height);
    }

    [Fact]
    public void Old_layout_entries_without_a_scale_mean_100_percent()
    {
        var layoutSection = new InMemorySettingsSection(WidgetLayout.SectionKey);
        layoutSection.Set(new Dictionary<string, object> { ["widgets"] = new Dictionary<string, object> { [BannerPosition.LayoutKey] = new { x = 10, y = 20 } } });
        var position = new BannerPosition(new InMemorySettingsSection(AlertSettings.SectionKey), new WidgetLayout(layoutSection));

        Assert.Equal(1, position.Scale);
        Assert.Equal(BannerMetrics.For(720), position.MetricsFor(Game));
    }

    [Fact]
    public void A_scaled_banner_is_placed_by_its_scaled_size_in_every_combine_mode()
    {
        var alerts = new InMemorySettingsSection(AlertSettings.SectionKey);
        var position = new BannerPosition(alerts, new WidgetLayout(new InMemorySettingsSection(WidgetLayout.SectionKey)));
        position.ResizeTo(2, Game);
        alerts.Set(new AlertSettings { BannerPlacement = BannerPlacement.BottomCenter });

        var anchor = position.AnchorFor(Game);
        var m = position.MetricsFor(Game);
        Assert.Equal((378, 84), (anchor.Rect.Width, anchor.Rect.Height));
        Assert.Equal(720 - 24 - 84, anchor.Rect.Y);

        var sizes = new[] { (m.MinWidth, m.Height), (m.MinWidth, m.Height) };
        var stacked = BannerLayout.Arrange(sizes, anchor, BannerCombine.Stacked, m.Gap, 0, 1280, 720);
        var overlap = BannerLayout.Arrange(sizes, anchor, BannerCombine.Overlap, m.Gap, (int)Math.Round(m.Height * BannerLayout.OverlapShare), 1280, 720);
        Assert.Equal(m.Height + m.Gap, stacked[1].Y - stacked[0].Y);
        Assert.Equal(25, overlap[1].Y - overlap[0].Y); // 30 % of the 84 px panel
    }

    [Fact]
    public void The_placeholder_is_built_at_100_percent_and_shown_at_the_saved_scale_with_a_grip()
    {
        StaThread.Run(() =>
        {
            var alerts = new InMemorySettingsSection(AlertSettings.SectionKey);
            alerts.Set(new AlertSettings { BannerPlacement = BannerPlacement.TopCenter }); // the preset these expect
            var layoutSection = new InMemorySettingsSection(WidgetLayout.SectionKey);
            var item = new BannerEditItem(new BannerPosition(alerts, new WidgetLayout(layoutSection)));
            Assert.True(item.Resizable);

            var (preview, _) = item.CreatePreview(Game, 1);
            item.Resized(2);

            Assert.Equal(189, ((Border)preview).Width, 6); // the overlay scales it, so the grip readout is right
            Assert.Equal(2, item.Scale);
            var (_, at) = item.CreatePreview(Game, 1);
            Assert.Equal(new PixelPoint((1280 - 378) / 2, 24), at); // the top-centre spot of the bigger banner

            var window = new OverlayWindow();
            window.AddEditItem(item.Id, item.DisplayName, preview, at, item.Scale, item.Resizable);
            window.SetEditMode(true);
            var host = window.HostFor(item.Id)!;
            Assert.Equal(2, host.Scale);
            Assert.Equal(Visibility.Visible, host.Grip.Visibility);
            window.Close();
        });
    }
}
