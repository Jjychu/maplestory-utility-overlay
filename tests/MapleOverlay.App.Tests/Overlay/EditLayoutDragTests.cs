using System.Windows;
using System.Windows.Controls;
using MapleOverlay.App.Modules;
using MapleOverlay.App.Overlay;
using MapleOverlay.Core.Events;
using MapleOverlay.TestSupport;

namespace MapleOverlay.App.Tests.Overlay;

/// <summary>Dragging in the real overlay window, with the mouse's positions given by the test.</summary>
public class EditLayoutDragTests
{
    private static Canvas Guides(EditLayoutScene scene) => (Canvas)scene.Window.FindName("GuideLines");

    [Fact]
    public void A_drag_near_the_middle_snaps_shows_its_line_and_saves_the_snapped_spot() => StaThread.Run(() =>
    {
        var scene = new EditLayoutScene();
        var fatal = scene.Fatal;
        scene.Save("layout-1-start");

        scene.Window.BeginDrag(fatal, new Point(530, 260));
        scene.Window.DragTo(new Point(530 + 100, 260 - 50), snap: true); // 4 to the right of centred
        Assert.Equal(EditLayoutScene.Width / 2, EditLayoutScene.Bounds(fatal).X + 24, 3);
        Assert.NotEmpty(Guides(scene).Children);
        scene.Save("layout-2-screen-centre");

        scene.Window.EndDrag(save: true);
        Assert.Empty(Guides(scene).Children);
        var moved = Assert.Single(scene.Moves);
        Assert.Equal((int)Math.Round(616 * scene.Window.PixelScale), moved.Position.X);
        scene.Window.Close();
    });

    [Fact]
    public void A_drag_lines_up_with_another_item() => StaThread.Run(() =>
    {
        var scene = new EditLayoutScene();
        var target = EditLayoutScene.Bounds(scene.Charges);

        scene.Window.BeginDrag(scene.Fatal, new Point(520, 250));
        scene.Window.DragTo(new Point(1000, target.Y + 4), snap: true);

        Assert.Equal(target.Y, EditLayoutScene.Bounds(scene.Fatal).Y, 3);
        scene.Save("layout-3-another-item");
        scene.Window.Close();
    });

    [Fact]
    public void Without_snapping_it_goes_exactly_where_the_mouse_is() => StaThread.Run(() =>
    {
        var scene = new EditLayoutScene();

        scene.Window.BeginDrag(scene.Fatal, new Point(520, 250));
        scene.Window.DragTo(new Point(620, 200), snap: false);

        Assert.Equal(new Point(620, 200), EditLayoutScene.Bounds(scene.Fatal).TopLeft);
        Assert.Empty(Guides(scene).Children);
        scene.Window.Close();
    });

    [Fact]
    public void The_middle_lines_show_only_while_editing() => StaThread.Run(() =>
    {
        var scene = new EditLayoutScene();
        var lines = (Canvas)scene.Window.FindName("CenterLines");
        Assert.Equal((Visibility.Visible, 2), (lines.Visibility, lines.Children.Count));

        scene.Window.SetEditMode(false);
        Assert.Equal(Visibility.Collapsed, lines.Visibility);
        scene.Window.Close();
    });

    /// <summary>A box from left of Fatal to right of the charge icon, over the two banners as well.</summary>
    private static void SelectAll(EditLayoutScene scene)
    {
        scene.Window.BeginSelectionBox(new Point(460, 200));
        scene.Window.DragSelectionBox(new Point(910, 510));
    }

    [Fact]
    public void A_box_selects_what_it_touches_and_a_press_on_an_empty_spot_drops_it() => StaThread.Run(() =>
    {
        var scene = new EditLayoutScene();
        var box = (Border)scene.Window.FindName("SelectionBox");

        scene.Window.BeginSelectionBox(new Point(900, 500));
        scene.Window.DragSelectionBox(new Point(730, 400)); // up and to the left, over the corner of the summon banner
        Assert.Equal([scene.SummonBanner, scene.Charges], scene.Window.SelectedHosts);
        Assert.Equal(Visibility.Visible, box.Visibility);
        scene.Window.EndSelectionBox();
        Assert.Equal(2, scene.Window.SelectedHosts.Count);
        Assert.Equal(Visibility.Collapsed, box.Visibility);

        scene.Window.BeginSelectionBox(new Point(100, 500));
        scene.Window.EndSelectionBox();
        Assert.Empty(scene.Window.SelectedHosts);
        scene.Window.Close();
    });

    [Fact]
    public void A_selection_moves_together_snaps_by_the_dragged_item_only_and_every_spot_is_saved() => StaThread.Run(() =>
    {
        var scene = new EditLayoutScene();
        SelectAll(scene);
        scene.Save("select-1-box");
        scene.Window.EndSelectionBox();
        scene.Save("select-2-selected");
        WidgetHost[] all = [scene.Fatal, scene.Charges, scene.SkillBanner, scene.SummonBanner];
        var before = all.Select(EditLayoutScene.Bounds).ToList();
        var pixels = all.ToDictionary(h => h.ModuleId, h => h.Position);

        scene.Window.BeginDrag(scene.Charges, new Point(860, 440));
        // Here the middle of the box around them all is 2.5 from the middle of the screen: only the held icon counts.
        scene.Window.DragTo(new Point(860 - 62, 440 + 60), snap: true);
        Assert.Equal(before[1].X - 62, EditLayoutScene.Bounds(scene.Charges).X, 3);
        Assert.Empty(Guides(scene).Children);
        var toCentre = EditLayoutScene.Width / 2 - (before[1].X + before[1].Width / 2);
        scene.Window.DragTo(new Point(860 + toCentre + 4, 440 + 100), snap: true);
        scene.Save("select-3-moved");
        var moved = all.Select(h => EditLayoutScene.Bounds(h).TopLeft).Zip(before, (now, was) => now - was.TopLeft).ToList();
        Assert.All(moved, d => Assert.Equal((toCentre, 100), (Math.Round(d.X, 3), Math.Round(d.Y, 3))));

        scene.Window.EndDrag(save: true);
        Assert.Equal(4, scene.Moves.Count);
        Assert.Single(scene.Moves.Select(m => (m.Position.X - pixels[m.ModuleId].X, m.Position.Y - pixels[m.ModuleId].Y)).Distinct());
        Assert.Equal(4, scene.Window.SelectedHosts.Count); // still selected, to move on
        scene.Window.Close();
    });

    [Fact]
    public void A_selection_stops_at_the_edge_without_being_squeezed() => StaThread.Run(() =>
    {
        var scene = new EditLayoutScene();
        SelectAll(scene);
        scene.Window.EndSelectionBox();
        var apart = EditLayoutScene.Bounds(scene.Charges).TopLeft - EditLayoutScene.Bounds(scene.Fatal).TopLeft;

        scene.Window.BeginDrag(scene.Fatal, new Point(530, 260));
        scene.Window.DragTo(new Point(5000, -5000), snap: true);

        Assert.Equal(EditLayoutScene.Width, EditLayoutScene.Bounds(scene.Charges).Right, 3);
        Assert.Equal(0, new[] { scene.Fatal, scene.SkillBanner }.Min(h => EditLayoutScene.Bounds(h).Y), 3);
        Assert.Equal(apart, EditLayoutScene.Bounds(scene.Charges).TopLeft - EditLayoutScene.Bounds(scene.Fatal).TopLeft);
        scene.Window.Close();
    });

    [Fact]
    public void Dragging_an_item_outside_the_selection_moves_and_selects_only_that() => StaThread.Run(() =>
    {
        var scene = new EditLayoutScene();
        scene.Window.BeginSelectionBox(new Point(900, 500));
        scene.Window.DragSelectionBox(new Point(730, 400));
        scene.Window.EndSelectionBox();

        scene.Window.BeginDrag(scene.Fatal, new Point(530, 260));
        scene.Window.DragTo(new Point(330, 300), snap: false);
        scene.Window.EndDrag(save: true);

        Assert.Equal([scene.Fatal], scene.Window.SelectedHosts);
        Assert.Equal("fatal", Assert.Single(scene.Moves).ModuleId);
        scene.Window.Close();
    });

    [Fact]
    public void An_item_hosted_anew_stays_selected_and_leaving_edit_mode_drops_the_selection() => StaThread.Run(() =>
    {
        var scene = new EditLayoutScene();
        SelectAll(scene);
        scene.Window.AddWidget("fatal", "Fatal", new Border { Width = 48, Height = 48 }, new PixelPoint(10, 10));
        Assert.True(scene.Fatal.IsSelected);

        scene.Window.SetEditMode(false);
        Assert.Empty(scene.Window.SelectedHosts);
        Assert.Equal(Visibility.Collapsed, ((Border)scene.Window.FindName("SelectionBox")).Visibility);
        scene.Window.Close();
    });

    [Fact]
    public void Losing_the_dragged_item_puts_the_rest_of_the_selection_back() => StaThread.Run(() =>
    {
        var scene = new EditLayoutScene();
        SelectAll(scene);
        scene.Window.EndSelectionBox();
        var before = EditLayoutScene.Bounds(scene.Charges);

        scene.Window.BeginDrag(scene.Fatal, new Point(530, 260));
        scene.Window.DragTo(new Point(630, 300), snap: false);
        scene.Window.RemoveWidget("fatal");

        Assert.Equal(before, EditLayoutScene.Bounds(scene.Charges));
        Assert.Empty(scene.Moves);
        scene.Window.Close();
    });

    [Theory]
    [InlineData("Cancel", 300)]
    [InlineData("Reset Positions", WidgetLayout.DefaultMargin)]
    public void Cancel_and_reset_undo_a_move_of_several(string button, int x) => StaThread.Run(() =>
    {
        var layout = new WidgetLayout(new InMemorySettingsSection(WidgetLayout.SectionKey));
        string[] ids = ["a", "b"];
        var registry = new ModuleRegistry();
        foreach (var id in ids)
        {
            registry.Register(new TestModule(id, () => new Border { Width = 40, Height = 40 }));
            layout.SetPosition(id, new PixelPoint(300, id == "a" ? 200 : 300));
        }
        var window = new OverlayWindow();
        using var overlay = new OverlayController(
            registry,
            _ => new ModuleContext(new EventBus(new ManualUiDispatcher()), new FakeClock(), new InMemorySettingsSection(), new FakeAlertServices(), new FakeTemplateImages()),
            new ModuleEnablement(new InMemorySettingsSection(ModuleEnablement.SectionKey)), layout,
            new StubGameWindowTracker(GameWindowState.NotFound), window);
        overlay.Start();
        overlay.SetEditLayout(true);
        EditLayoutScene.Layout(window);
        window.BeginSelectionBox(new Point(1, 1));
        window.DragSelectionBox(new Point(1200, 700));
        window.EndSelectionBox();
        window.BeginDrag(window.HostFor("a")!, new Point(0, 0));
        window.DragTo(new Point(200, 100), snap: false);
        window.EndDrag(save: true);
        Assert.All(ids, id => Assert.True(layout.GetPosition(id, 0).X > 300));

        var bar = (WrapPanel)window.FindName("EditButtons");
        bar.Children.OfType<Button>().Single(b => (string)b.Content == button)
            .RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));

        Assert.All(ids, id => Assert.Equal((x, x), (layout.GetPosition(id, 0).X, window.HostFor(id)!.Position.X)));
        window.Close();
    });

    private static double Height(WidgetHost host) => EditLayoutScene.Bounds(host).Height;

    private static TextBlock Note(EditLayoutScene scene) => (TextBlock)scene.Window.FindName("EditNote");

    [Fact]
    public void Matching_gives_every_kind_of_item_the_same_height() => StaThread.Run(() =>
    {
        var scene = new EditLayoutScene();
        scene.Charges.Scale = 2;
        scene.Layout();
        SelectAll(scene);
        scene.Window.EndSelectionBox();
        scene.Save("size-1-before");

        scene.Window.MatchSizes(scene.Charges);
        scene.Layout();

        WidgetHost[] all = [scene.Fatal, scene.Charges, scene.SkillBanner, scene.SummonBanner];
        Assert.All(all, h => Assert.Equal(96, Height(h), 1));
        Assert.Equal(Visibility.Collapsed, Note(scene).Visibility);
        scene.Save("size-2-matched");
        scene.Window.Close();
    });

    [Fact]
    public void What_a_limit_keeps_from_matching_goes_as_far_as_it_can_and_is_named() => StaThread.Run(() =>
    {
        var scene = new EditLayoutScene();
        scene.Window.AddWidget("tiny", "Tiny", new Border { Width = 10, Height = 10 }, new PixelPoint(100, 100));
        scene.Layout();
        scene.Window.BeginSelectionBox(new Point(1, 1));
        scene.Window.DragSelectionBox(new Point(1279, 719));
        scene.Window.EndSelectionBox();

        scene.Window.MatchSizes(scene.Fatal);
        scene.Layout();
        Assert.Equal(WidgetLayout.MaxScale, scene.Window.HostFor("tiny")!.Scale);
        Assert.Equal(48, Height(scene.Charges), 1);
        Assert.Equal("Tiny stopped at 400%, the largest size.", Note(scene).Text.Replace(" %", "%"));
        scene.Save("size-3-limit");

        scene.Window.BeginSelectionBox(new Point(1, 1)); // the next thing done takes the note away
        Assert.Equal(Visibility.Collapsed, Note(scene).Visibility);
        scene.Window.Close();
    });

    [Fact]
    public void Dragging_the_corner_of_an_item_outside_the_selection_resizes_only_that() => StaThread.Run(() =>
    {
        var scene = new EditLayoutScene();
        scene.Window.BeginSelectionBox(new Point(900, 500));
        scene.Window.DragSelectionBox(new Point(730, 400));
        scene.Window.EndSelectionBox();

        scene.Window.BeginResize(scene.Fatal, new Point(0, 0));
        scene.Window.ResizeTo(scene.Fatal, new Point(48, 48), snap: true);
        scene.Window.EndResize();
        scene.Layout();

        Assert.Equal(96, Height(scene.Fatal), 1);
        Assert.Equal(48, Height(scene.Charges), 1);
        Assert.Equal([scene.Fatal], scene.Window.SelectedHosts);
        scene.Window.Close();
    });

    [Fact]
    public void Resizing_together_shows_every_size_and_losing_the_dragged_item_puts_the_rest_back() => StaThread.Run(() =>
    {
        var scene = new EditLayoutScene();
        SelectAll(scene);
        scene.Window.EndSelectionBox();

        scene.Window.BeginResize(scene.Fatal, new Point(0, 0));
        scene.Window.ResizeTo(scene.Fatal, new Point(24, 24), snap: true);
        scene.Layout();
        Assert.Equal(72, Height(scene.Charges), 1);
        Assert.True(scene.Charges.IsResizing);
        scene.Save("size-4-together");

        scene.Window.RemoveWidget("fatal");
        Assert.Equal((1d, false), (scene.Charges.Scale, scene.Charges.IsResizing));
        scene.Window.Close();
    });

    /// <summary>Drags the held item's corner until it is <paramref name="height"/> high.</summary>
    private static void ResizeToHeight(EditLayoutScene scene, WidgetHost host, double height, bool snap = true)
    {
        var by = height - host.BaseHeight * host.DrawnScale; // not the host's own height: the grip makes a tiny one larger
        scene.Window.BeginResize(host, new Point(0, 0));
        scene.Window.ResizeTo(host, new Point(by * host.BaseWidth / host.BaseHeight, by), snap);
        scene.Layout();
    }

    private static int Bars(EditLayoutScene scene) =>
        Guides(scene).Children.OfType<System.Windows.Shapes.Line>().Count(l => l.X1 == l.X2 && l.StrokeThickness == 2);

    private static List<string> BarTexts(EditLayoutScene scene) =>
        [.. Guides(scene).Children.OfType<TextBlock>().Select(t => t.Text.Replace(" %", "%"))];

    /// <summary>Makes the scene's banners count as banners, as the controller does.</summary>
    private static void AsBanners(EditLayoutScene scene)
    {
        scene.Window.SetCombining(scene.SkillBanner.ModuleId, true, []);
        scene.Window.SetCombining(scene.SummonBanner.ModuleId, true, []);
    }

    [Fact]
    public void Resizing_locks_onto_another_items_size_lets_go_further_on_and_saves_it() => StaThread.Run(() =>
    {
        var scene = new EditLayoutScene();
        scene.Charges.Scale = 2;
        scene.Layout();
        var saved = new List<WidgetResizedEventArgs>();
        scene.Window.WidgetResized += (_, e) => saved.Add(e);

        scene.Window.BeginResize(scene.Fatal, new Point(0, 0));
        scene.Window.ResizeTo(scene.Fatal, new Point(41, 41), snap: true); // 7 short of 96
        Assert.Equal(89 / 48d, scene.Fatal.Scale, 6);
        Assert.Empty(Guides(scene).Children);

        foreach (var near in new[] { 43, 53 })
        {
            scene.Window.ResizeTo(scene.Fatal, new Point(near, near), snap: true);
            scene.Layout();
            Assert.Equal(2, scene.Fatal.Scale, 6);
            Assert.Equal(2, Bars(scene)); // the held one and the one it matches
        }
        scene.Save("lock-1-icons");

        scene.Window.ResizeTo(scene.Fatal, new Point(55, 55), snap: true);
        scene.Layout();
        Assert.Equal(103 / 48d, scene.Fatal.Scale, 6);
        Assert.Empty(Guides(scene).Children);

        scene.Window.ResizeTo(scene.Fatal, new Point(50, 50), snap: true);
        scene.Window.EndResize();
        Assert.Empty(Guides(scene).Children);
        Assert.Equal(2, Assert.Single(saved).Scale, 6);
        scene.Window.Close();
    });

    [Fact]
    public void With_Alt_a_resize_follows_the_mouse_exactly() => StaThread.Run(() =>
    {
        var scene = new EditLayoutScene();
        scene.Charges.Scale = 2;
        scene.Layout();

        ResizeToHeight(scene, scene.Fatal, 94, snap: false);

        Assert.Equal(94, Height(scene.Fatal), 1);
        Assert.Empty(Guides(scene).Children);
        scene.Window.Close();
    });

    [Fact]
    public void A_banner_locks_onto_another_banners_percentage_and_onto_a_widgets_height() => StaThread.Run(() =>
    {
        var scene = new EditLayoutScene();
        AsBanners(scene);
        scene.Window.MoveWidget(scene.SkillBanner.ModuleId, new PixelPoint(150, 180));
        scene.SummonBanner.Scale = 1.5;
        scene.Charges.Scale = 3;
        scene.Layout();
        var banner = scene.SkillBanner;

        ResizeToHeight(scene, banner, banner.BaseHeight * 1.51);
        Assert.Equal(1.5, banner.Scale, 6);
        Assert.Equal(["150%", "150%"], BarTexts(scene));
        scene.Save("lock-2-banners");
        scene.Window.EndResize();

        ResizeToHeight(scene, banner, 144.5);
        Assert.Equal(144, Height(banner), 1);
        Assert.Equal(2, Bars(scene));
        Assert.Empty(BarTexts(scene));
        scene.Save("lock-3-banner-and-icon");
        scene.Window.Close();
    });

    [Fact]
    public void A_size_past_the_limits_or_the_screen_is_not_locked_onto() => StaThread.Run(() =>
    {
        var scene = new EditLayoutScene();
        scene.Window.AddWidget("tiny", "Tiny", new Border { Width = 11, Height = 11 }, new PixelPoint(100, 100));
        scene.Layout();
        var tiny = scene.Window.HostFor("tiny")!;
        ResizeToHeight(scene, tiny, 49); // 48 would be 436 %
        Assert.Equal(WidgetLayout.MaxScale, tiny.Scale);
        Assert.Empty(Guides(scene).Children);
        scene.Window.EndResize();

        scene.Charges.Scale = 2;
        scene.Window.MoveWidget("fatal", new PixelPoint((int)(400 * scene.Window.PixelScale), (int)((EditLayoutScene.Height - 94) * scene.Window.PixelScale)));
        scene.Layout();
        ResizeToHeight(scene, scene.Fatal, 95);
        Assert.Equal(94, Height(scene.Fatal), 0);
        Assert.Empty(Guides(scene).Children);
        scene.Window.Close();
    });

    [Fact]
    public void Several_selected_lock_onto_items_outside_the_selection_only() => StaThread.Run(() =>
    {
        var scene = new EditLayoutScene();
        scene.Window.RemoveWidget(scene.SkillBanner.ModuleId); // in the way of the box
        AddIcon(scene, "in", 700, 250, 1.5);
        AddIcon(scene, "out", 1000, 250, 2);
        AddIcon(scene, "out2", 1100, 420, 2);
        scene.Window.BeginSelectionBox(new Point(510, 200));
        scene.Window.DragSelectionBox(new Point(800, 270));
        scene.Window.EndSelectionBox();
        Assert.Equal(["fatal", "in"], scene.Window.SelectedHosts.Select(h => h.ModuleId).Order());

        scene.Window.BeginResize(scene.Fatal, new Point(0, 0));
        scene.Window.ResizeTo(scene.Fatal, new Point(23, 23), snap: true); // near the other selected one's old size
        Assert.Equal(71 / 48d, scene.Fatal.Scale, 6);
        Assert.Empty(Guides(scene).Children);

        scene.Window.ResizeTo(scene.Fatal, new Point(46, 46), snap: true);
        scene.Layout();
        Assert.Equal((2d, 2d), (Math.Round(scene.Fatal.Scale, 6), Math.Round(scene.Window.HostFor("in")!.Scale, 6)));
        Assert.Equal(3, Bars(scene)); // the held one and both outside
        scene.Save("lock-4-several");

        scene.Window.RemoveWidget("fatal");
        Assert.Empty(Guides(scene).Children);
        scene.Window.Close();
    });

    [Fact]
    public void A_hidden_item_is_not_locked_onto() => StaThread.Run(() =>
    {
        var scene = new EditLayoutScene();
        var hidden = new Border { Width = 48, Height = 48 };
        scene.Window.AddWidget("hidden", "Hidden", hidden, new PixelPoint(100, 100), 2);
        scene.Layout();
        hidden.Visibility = Visibility.Collapsed;
        scene.Layout();

        ResizeToHeight(scene, scene.Fatal, 94);

        Assert.Equal(94, Height(scene.Fatal), 1);
        scene.Window.Close();
    });

    private static void AddIcon(EditLayoutScene scene, string id, int x, int y, double scale)
    {
        scene.Window.AddWidget(id, id, new Border { Width = 48, Height = 48, Background = System.Windows.Media.Brushes.SeaGreen },
            new PixelPoint((int)(x * scene.Window.PixelScale), (int)(y * scene.Window.PixelScale)), scale);
        scene.Layout();
    }
}
