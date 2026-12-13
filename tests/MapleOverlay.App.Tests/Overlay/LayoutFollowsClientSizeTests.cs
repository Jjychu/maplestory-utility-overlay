using System.Windows;
using System.Windows.Controls;
using MapleOverlay.App.Alerts;
using MapleOverlay.App.Modules;
using MapleOverlay.App.Overlay;
using MapleOverlay.Core;
using MapleOverlay.Core.Alerts;
using MapleOverlay.Core.Events;
using MapleOverlay.TestSupport;

namespace MapleOverlay.App.Tests.Overlay;

public class LayoutFollowsClientSizeTests
{
    private static readonly PixelRect P720 = new(0, 0, 1280, 720);
    private static readonly PixelRect P1440 = new(0, 0, 2560, 1440);
    private static readonly PixelRect P1080 = new(0, 0, 1920, 1080);

    private readonly InMemorySettingsSection _section = new(WidgetLayout.SectionKey);

    private WidgetLayout Layout(PixelRect client)
    {
        var layout = new WidgetLayout(_section);
        layout.SetClientSize(client);
        return layout;
    }

    private void SaveOld(string id, int x, int y) => _section.Set(new Dictionary<string, object>
    {
        ["widgets"] = new Dictionary<string, object> { [id] = new { x, y, scale = 1.5 } },
    });

    [Fact]
    public void Positions_and_sizes_grow_with_the_client_height_and_switching_back_is_exact_without_saving()
    {
        var layout = Layout(P720);
        layout.SetPosition("a", new PixelPoint(101, 333));
        layout.SetScale("a", 1.5, default);
        var saves = _section.SaveCount;

        layout.SetClientSize(P1440);
        Assert.Equal(new PixelPoint(202, 666), layout.GetPosition("a", 0));
        Assert.Equal(2, layout.SizeFactor);
        Assert.Equal(1.5, layout.GetScale("a")); // the player's own scale is unchanged

        foreach (var size in new[] { new PixelRect(0, 0, 1366, 768), P1080, new PixelRect(0, 0, 800, 600), P720 })
        {
            layout.SetClientSize(size);
        }
        Assert.Equal(new PixelPoint(101, 333), layout.GetPosition("a", 0));
        Assert.Equal(1, layout.SizeFactor);
        Assert.Equal(saves, _section.SaveCount);
    }

    [Theory]
    [InlineData(10, 20, 10, 20)]            // hugging the top-left
    [InlineData(1200, 660, 1520, 660)]      // hugging the bottom-right: still 80 x 60 from that corner
    [InlineData(616, 336, 776, 336)]        // centred: still 24 left of and above the centre
    public void Each_axis_stays_anchored_to_its_edge_or_the_centre_when_the_shape_changes(int x, int y, int newX, int newY)
    {
        var layout = Layout(P720);
        layout.SetPosition("a", new PixelPoint(x, y));

        layout.SetClientSize(new PixelRect(0, 0, 1600, 720)); // wider, same height

        Assert.Equal(new PixelPoint(newX, newY), layout.GetPosition("a", 0));
    }

    [Fact]
    public void Old_entries_load_unmoved_at_the_first_size_seen_which_is_saved_once()
    {
        SaveOld("a", 1100, 600);
        var saves = _section.SaveCount;

        var layout = Layout(P720);

        Assert.Equal(new PixelPoint(1100, 600), layout.GetPosition("a", 0));
        Assert.Equal(1, layout.SizeFactor);
        Assert.Equal(saves + 1, _section.SaveCount);

        var restarted = Layout(P1440);
        Assert.Equal(new PixelPoint(2200, 1200), restarted.GetPosition("a", 0));
        Assert.Equal(2, restarted.SizeFactor);
        Assert.Equal(saves + 1, _section.SaveCount);
    }

    [Fact]
    public void A_size_an_old_entry_lies_outside_of_does_not_become_the_base()
    {
        SaveOld("a", 2200, 1200);

        var layout = Layout(P720);
        Assert.Equal(1, layout.SizeFactor);
        Assert.Equal(new PixelPoint(2200, 1200), layout.GetPosition("a", 0));
        Assert.Equal(0, _section.Get<WidgetLayout.LayoutData>().BaseHeight);

        layout.SetClientSize(P1440);
        Assert.Equal(1440, _section.Get<WidgetLayout.LayoutData>().BaseHeight);
        layout.SetClientSize(P720);
        Assert.Equal(new PixelPoint(1100, 600), layout.GetPosition("a", 0));
    }

    [Fact]
    public void An_empty_size_is_ignored()
    {
        var layout = Layout(default);
        Assert.Equal(0, _section.SaveCount);

        layout.SetClientSize(P720);
        layout.SetPosition("a", new PixelPoint(100, 100));
        layout.SetClientSize(new PixelRect(0, 0, 0, 0));

        Assert.Equal(new PixelPoint(100, 100), layout.GetPosition("a", 0));
        Assert.Equal(720, _section.Get<WidgetLayout.LayoutData>().BaseHeight);
    }

    [Fact]
    public void A_widget_moved_at_another_size_is_remembered_at_that_size_and_unsaved_ones_scale_their_default_slot()
    {
        var layout = Layout(P720);
        layout.SetClientSize(P1440);
        Assert.Equal(new PixelPoint(32, 160), layout.GetPosition("b", 1));

        layout.SetPosition("a", new PixelPoint(400, 300));
        Assert.Equal(new PixelPoint(400, 300), layout.GetPosition("a", 0));
        layout.SetClientSize(P720);

        Assert.Equal(new PixelPoint(200, 150), layout.GetPosition("a", 0));
        Assert.Equal(720, _section.Get<WidgetLayout.LayoutData>().BaseHeight); // never moves
    }

    [Fact]
    public void The_controller_moves_and_resizes_widgets_when_the_game_size_changes()
    {
        var tracker = new StubGameWindowTracker(new GameWindowState(GameWindowStatus.Visible, P720));
        var view = new FakeView();
        var registry = new ModuleRegistry();
        registry.Register(new TestModule("a", () => new object()));
        var context = new ModuleContext(new EventBus(new ManualUiDispatcher()), new FakeClock(),
            new InMemorySettingsSection(), new FakeAlertServices(), new FakeTemplateImages());
        SaveOld("a", 1100, 600);
        var overlay = new OverlayController(registry, _ => context,
            new ModuleEnablement(new InMemorySettingsSection(ModuleEnablement.SectionKey)), new WidgetLayout(_section),
            tracker, view);
        overlay.Start();
        Assert.Equal((new PixelPoint(1100, 600), 1d), (view.Position, view.Factor));
        var saves = _section.SaveCount;

        tracker.Update(new GameWindowState(GameWindowStatus.Visible, P1440));
        Assert.Equal((new PixelPoint(2200, 1200), 2d), (view.Position, view.Factor));

        tracker.Update(new GameWindowState(GameWindowStatus.Minimized, new PixelRect(0, 0, 160, 28)));
        tracker.Update(GameWindowState.NotFound);
        Assert.Equal(2, view.Factor);

        tracker.Update(new GameWindowState(GameWindowStatus.Visible, P720));
        Assert.Equal((new PixelPoint(1100, 600), 1d), (view.Position, view.Factor));
        Assert.Equal(saves, _section.SaveCount);
        overlay.Dispose();
    }

    [Fact]
    public void The_window_multiplies_widgets_but_not_edit_items_by_the_size_factor()
    {
        StaThread.Run(() =>
        {
            var window = new OverlayWindow();
            window.AddWidget("a", "Module a", new TextBlock(), new PixelPoint(1, 2), 1.5);
            window.AddEditItem("alerts.banner", "Alert banner", new TextBlock(), new PixelPoint(3, 4), 2, resizable: true);

            window.SetSizeFactor(2);
            window.AddWidget("b", "Module b", new TextBlock(), new PixelPoint(5, 6), 4);
            window.MoveWidget("a", new PixelPoint(7, 8));

            var a = window.HostFor("a")!;
            Assert.Equal((1.5, 3d), (a.Scale, a.DrawnScale));
            Assert.Equal(new PixelPoint(7, 8), a.Position);
            Assert.Equal((4d, 8d), (window.HostFor("b")!.Scale, window.HostFor("b")!.DrawnScale)); // limits are on the player's scale
            Assert.Equal(2, window.HostFor("alerts.banner")!.DrawnScale);
            window.Close();
        });
    }

    [Fact]
    public void A_dragged_banner_spot_follows_the_client_size_and_a_preset_is_placed_for_it()
    {
        var alerts = new InMemorySettingsSection(AlertSettings.SectionKey);
        alerts.Set(new AlertSettings { BannerPlacement = BannerPlacement.TopCenter }); // the preset these expect
        var position = new BannerPosition(alerts, Layout(P720));
        var presetAt1440 = position.AnchorFor(P1440);
        Assert.Equal(new PixelRect((2560 - 378) / 2, 24, 378, 84), presetAt1440.Rect);

        position.MoveTo(new PixelPoint(1091, 678), P720); // the bottom-right corner
        var saves = _section.SaveCount;

        Assert.Equal(new PixelRect(2182, 1356, 378, 84), position.AnchorFor(P1440).Rect);
        Assert.Equal(new PixelRect(1091, 678, 189, 42), position.AnchorFor(P720).Rect);
        Assert.Equal(saves, _section.SaveCount);
    }

    [Fact]
    public void Resizing_the_banner_at_another_resolution_keeps_its_place()
    {
        var alerts = new InMemorySettingsSection(AlertSettings.SectionKey);
        var position = new BannerPosition(alerts, Layout(P720));
        position.MoveTo(new PixelPoint(300, 300), P720);
        var before = position.AnchorFor(P1080).Rect;

        position.ResizeTo(3, P1080);

        var after = position.AnchorFor(P1080).Rect;
        Assert.Equal((before.X, before.Y), (after.X, after.Y));
        Assert.Equal(3, position.Scale);
    }

    private sealed class FakeView : IOverlayView
    {
        public PixelPoint Position { get; private set; }

        public double Factor { get; private set; } = 1;

        public event EventHandler<WidgetMovedEventArgs>? WidgetMoved
        {
            add { }
            remove { }
        }

        public event EventHandler<WidgetResizedEventArgs>? WidgetResized
        {
            add { }
            remove { }
        }

        public event EventHandler? EditDoneRequested
        {
            add { }
            remove { }
        }

        public void ShowGameWindow(GameWindowState state)
        {
        }

        public void AddWidget(string moduleId, string displayName, object? widget, PixelPoint position, double scale = 1) =>
            Position = position;

        public void RemoveWidget(string moduleId)
        {
        }

        public void MoveWidget(string moduleId, PixelPoint position) => Position = position;

        public void SetSizeFactor(double factor) => Factor = factor;

        public void SetEditMode(bool editing)
        {
        }
    }
}
