using System.Windows;
using System.Windows.Controls;
using MapleOverlay.App.Alerts;
using MapleOverlay.App.Overlay;
using MapleOverlay.Core.Alerts;
using MapleOverlay.TestSupport;

namespace MapleOverlay.App.Tests.Alerts;

public class BannerAnchorTests
{
    private static readonly BannerMetrics M720 = BannerMetrics.For(720); // 189 x 42 reference banner

    [Theory]
    [InlineData(BannerPlacement.TopLeft)]
    [InlineData(BannerPlacement.TopCenter)]
    [InlineData(BannerPlacement.Center)]
    [InlineData(BannerPlacement.MiddleRight)]
    [InlineData(BannerPlacement.BottomLeft)]
    [InlineData(BannerPlacement.BottomRight)]
    public void A_preset_puts_the_reference_banner_where_the_old_placement_did(BannerPlacement placement)
    {
        var anchor = BannerLayout.Anchor(1280, 720, M720, placement, custom: new PixelPoint(5, 5), scale: 1.5);

        var expected = BannerLayout.Position(new PixelRect(0, 0, 1280, 720), 189, 42, placement, 1.5);
        Assert.Equal(new PixelRect(expected.X, expected.Y, 189, 42), anchor.Rect); // a saved spot is ignored for presets
        Assert.Equal(BannerLayout.Column(placement), anchor.Column);
        Assert.Equal(BannerLayout.Row(placement), anchor.Row);
    }

    [Theory]
    [InlineData(100, 600, 0, 2)]  // bottom-left third: lines up on the left, grows upwards
    [InlineData(545, 30, 1, 0)]   // top middle
    [InlineData(1050, 340, 2, 1)] // right edge, middle band
    public void A_dragged_spot_lines_up_by_the_third_of_the_window_it_is_in(int x, int y, int column, int row)
    {
        var anchor = BannerLayout.Anchor(1280, 720, M720, BannerPlacement.Custom, new PixelPoint(x, y));

        Assert.Equal(new PixelRect(x, y, 189, 42), anchor.Rect);
        Assert.Equal((column, row), (anchor.Column, anchor.Row));
    }

    [Fact]
    public void A_dragged_spot_is_kept_inside_the_window_and_custom_without_one_is_just_above_the_centre()
    {
        var off = BannerLayout.Anchor(1280, 720, M720, BannerPlacement.Custom, new PixelPoint(5000, -40));
        Assert.Equal(new PixelRect(1280 - 189, 0, 189, 42), off.Rect);

        var none = BannerLayout.Anchor(1280, 720, M720, BannerPlacement.Custom, custom: null);
        Assert.Equal(BannerLayout.Anchor(1280, 720, M720, BannerPlacement.AboveCenter, null), none);
    }
}

public class BannerArrangeTests
{
    private static readonly (int, int)[] Three = [(200, 40), (300, 40), (200, 60)];

    [Fact]
    public void Stacked_hangs_down_from_a_top_spot_a_gap_apart_lined_up_by_the_column()
    {
        var centre = new BannerAnchor(new PixelRect(500, 20, 200, 40), Column: 1, Row: 0);
        var places = BannerLayout.Arrange(Three, centre, BannerCombine.Stacked, gap: 6, overlapStep: 12, 1280, 720);

        Assert.Equal([new PixelPoint(500, 20), new PixelPoint(450, 66), new PixelPoint(500, 112)], places);

        var right = centre with { Column = 2 };
        var rightEdges = BannerLayout.Arrange(Three, right, BannerCombine.Stacked, 6, 12, 1280, 720).Zip(Three, (p, s) => p.X + s.Item1);
        Assert.Equal([700, 700, 700], rightEdges); // right edges line up with the spot's
    }

    [Fact]
    public void Bottom_spots_end_at_the_spot_so_the_newest_banner_is_there_and_older_ones_move_up()
    {
        var bottom = new BannerAnchor(new PixelRect(24, 650, 200, 40), Column: 0, Row: 2);

        var one = BannerLayout.Arrange([(200, 40)], bottom, BannerCombine.Stacked, 6, 12, 1280, 720);
        var two = BannerLayout.Arrange([(200, 40), (200, 40)], bottom, BannerCombine.Stacked, 6, 12, 1280, 720);

        Assert.Equal(new PixelPoint(24, 650), one[0]);
        Assert.Equal([new PixelPoint(24, 604), new PixelPoint(24, 650)], two);
    }

    [Fact]
    public void Overlap_offsets_each_newer_banner_a_little_and_on_top_puts_them_all_at_the_spot()
    {
        var top = new BannerAnchor(new PixelRect(500, 20, 200, 40), Column: 1, Row: 0);

        var overlap = BannerLayout.Arrange(Three, top, BannerCombine.Overlap, 6, overlapStep: 12, 1280, 720);
        Assert.Equal([20, 32, 44], overlap.Select(p => p.Y));

        var onTop = BannerLayout.Arrange(Three, top, BannerCombine.OnTop, 6, 12, 1280, 720);
        Assert.Equal([20, 20, 20], onTop.Select(p => p.Y));
        Assert.Equal([500, 450, 500], onTop.Select(p => p.X));
    }

    [Fact]
    public void The_group_is_kept_inside_the_window()
    {
        var nearBottom = new BannerAnchor(new PixelRect(1200, 700, 200, 40), Column: 0, Row: 0);
        var places = BannerLayout.Arrange(Three, nearBottom, BannerCombine.Stacked, 6, 12, 1280, 720);

        Assert.Equal(720 - (40 + 6 + 40 + 6 + 60), places[0].Y);
        Assert.All(places.Zip(Three), p => Assert.True(p.First.X >= 0 && p.First.X + p.Second.Item1 <= 1280));
        Assert.Empty(BannerLayout.Arrange([], nearBottom, BannerCombine.Stacked, 6, 12, 1280, 720));
    }
}

public class BannerStackLeavingTests
{
    [Fact]
    public void An_expired_banner_keeps_its_place_until_removed_and_its_key_can_take_the_place_back()
    {
        var stack = new BannerStack<object>();
        object a = new(), b = new(), c = new(), a2 = new();
        stack.Put("a", a);
        stack.Put("b", b);
        stack.Put("c", c);

        Assert.True(stack.Expire(b));
        Assert.True(stack.IsLeaving(b));
        Assert.Equal(new[] { a, b, c }, stack.Items.Select(i => i.Item)); // still holds its place while fading

        Assert.True(stack.Remove(b));
        Assert.False(stack.Expire(b));
        Assert.Equal(new[] { a, c }, stack.Items.Select(i => i.Item));

        Assert.True(stack.Expire(a));
        Assert.Same(a, stack.Put("a", a2)); // shown again while fading: takes over its place
        Assert.False(stack.IsLeaving(a2));
        Assert.Equal(new[] { a2, c }, stack.Items.Select(i => i.Item));
    }

    [Fact]
    public void Remove_all_except_clears_the_spot_for_an_on_top_banner()
    {
        var stack = new BannerStack<object>();
        object a = new(), b = new(), c = new();
        stack.Put("a", a);
        stack.Put("b", b);
        stack.Expire(a);
        stack.Put("c", c);

        Assert.Equal(new[] { a, b }, stack.RemoveAllExcept(c));
        Assert.Equal(new[] { c }, stack.Items.Select(i => i.Item));
        Assert.False(stack.IsLeaving(a));
    }
}

public class BannerPositionTests
{
    private static readonly PixelRect Game = new(300, 200, 1280, 720);

    [Fact]
    public void Dragging_saves_the_spot_in_the_overlay_layout_and_switches_to_custom_and_a_preset_snaps_back()
    {
        var alerts = new InMemorySettingsSection(AlertSettings.SectionKey);
        alerts.Set(new AlertSettings { BannerPlacement = BannerPlacement.TopCenter }); // the preset these expect
        var layoutSection = new InMemorySettingsSection(WidgetLayout.SectionKey);
        var position = new BannerPosition(alerts, new WidgetLayout(layoutSection));
        var preset = position.AnchorFor(Game);

        position.MoveTo(new PixelPoint(60, 500));

        Assert.Equal(BannerPlacement.Custom, alerts.Get<AlertSettings>().BannerPlacement);
        Assert.Equal(new PixelPoint(60, 500), new WidgetLayout(layoutSection).TryGetPosition(BannerPosition.LayoutKey));
        Assert.Equal(new PixelRect(60, 500, 189, 42), position.AnchorFor(Game).Rect); // relative to the client area

        alerts.Set(new AlertSettings { BannerPlacement = BannerPlacement.TopCenter });
        Assert.Equal(preset, position.AnchorFor(Game));
        alerts.Set(new AlertSettings { BannerPlacement = BannerPlacement.Custom });
        Assert.Equal(60, position.AnchorFor(Game).Rect.X); // the dragged spot is remembered

        var saves = alerts.SaveCount;
        position.MoveTo(new PixelPoint(70, 500));
        Assert.Equal(saves, alerts.SaveCount); // already custom: only the layout changes
    }

    [Fact]
    public void Edit_item_shows_a_placeholder_banner_of_the_reference_size_at_the_current_spot()
    {
        StaThread.Run(() =>
        {
            var alerts = new InMemorySettingsSection(AlertSettings.SectionKey);
            var layout = new WidgetLayout(new InMemorySettingsSection(WidgetLayout.SectionKey));
            var item = new BannerEditItem(new BannerPosition(alerts, layout));

            var (preview, at) = item.CreatePreview(Game, 1.25);

            var plate = Assert.IsType<Border>(preview);
            Assert.Equal(189 / 1.25, plate.Width, 6);
            Assert.Equal(42 / 1.25, plate.Height, 6);
            Assert.Equal(1, plate.Opacity);
            Assert.Equal("Available", Assert.Single(((Grid)plate.Child).Children.OfType<TextBlock>()).Text);
            Assert.Single(((Grid)plate.Child).Children.OfType<Border>()); // the blank icon frame
            var expected = BannerLayout.Position(new PixelRect(0, 0, 1280, 720), 189, 42, BannerPlacement.AboveCenter, 1.25);
            Assert.Equal(expected, at);
            Assert.Contains('.', BannerPosition.LayoutKey); // module ids have no dots, so it can't clash with a widget

            item.Moved(new PixelPoint(10, 20));
            Assert.Equal(new PixelPoint(10, 20), item.CreatePreview(Game, 1).Position);
        });
    }
}

public class BannerSettingsViewTests
{
    [Fact]
    public void Combine_choice_is_saved_and_the_test_buttons_show_banners_with_different_keys()
    {
        StaThread.Run(() =>
        {
            var settings = new InMemorySettingsSection(AlertSettings.SectionKey);
            var fake = new FakeAlertServices();
            var view = new BannerSettingsCard(settings, fake, () => { });
            Assert.Equal(BannerCombine.Stacked, view.CombineBox.SelectedValue);
            Assert.Equal(3, BannerSettingsCard.CombineChoices.Count);
            Assert.Contains(BannerPlacement.Custom, view.Placement.Items.OfType<BannerPlacement>());

            view.CombineBox.SelectedValue = BannerCombine.OnTop;
            Assert.Equal(BannerCombine.OnTop, settings.Get<AlertSettings>().BannerCombine);

            view.TestSeveral.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
            Assert.Equal("alerts-test-1", Assert.Single(fake.BannerKeys));
        });
    }
}

public class BannerEditItemOverlayTests
{
    private static readonly GameWindowState Game = new(GameWindowStatus.Visible, new PixelRect(100, 50, 1280, 720));

    [Fact]
    public void Edit_items_show_only_while_editing_and_moves_go_to_the_item_not_the_widget_layout()
    {
        var layoutSection = new InMemorySettingsSection(WidgetLayout.SectionKey);
        var view = new FakeView();
        var item = new FakeItem();
        var overlay = new OverlayController(new MapleOverlay.App.Modules.ModuleRegistry(), _ => throw new InvalidOperationException(),
            new ModuleEnablement(new InMemorySettingsSection(ModuleEnablement.SectionKey)), new WidgetLayout(layoutSection),
            new StubGameWindowTracker(Game), view, [item]);
        overlay.Start();
        Assert.Empty(view.Items);

        overlay.SetEditLayout(true);
        Assert.Equal(new PixelPoint(7, 8), view.Items[FakeItem.ItemId]);
        Assert.Equal((Game.ClientBounds, 1.5), item.LastArea);

        view.Drop(FakeItem.ItemId, new PixelPoint(40, 50));
        view.Resize(FakeItem.ItemId, 2);
        Assert.Equal(new PixelPoint(40, 50), item.MovedTo);
        Assert.Null(item.ResizedTo); // not resizable: resizes are ignored
        Assert.Empty(layoutSection.Get<WidgetLayout.LayoutData>().Widgets); // the item keeps its own position

        overlay.SetEditLayout(false);
        Assert.Empty(view.Items);
        overlay.Dispose();
    }

    [Fact]
    public void A_resizable_item_is_shown_at_its_scale_with_a_grip_and_gets_the_new_scale_then_is_shown_again()
    {
        var layoutSection = new InMemorySettingsSection(WidgetLayout.SectionKey);
        var view = new FakeView();
        var item = new FakeItem { Resizable = true, Scale = 1.5 };
        var overlay = new OverlayController(new MapleOverlay.App.Modules.ModuleRegistry(), _ => throw new InvalidOperationException(),
            new ModuleEnablement(new InMemorySettingsSection(ModuleEnablement.SectionKey)), new WidgetLayout(layoutSection),
            new StubGameWindowTracker(Game), view, [item]);
        overlay.Start();
        overlay.SetEditLayout(true);
        Assert.Equal((1.5, true), view.Hosted[FakeItem.ItemId]);
        var shown = item.Previews;

        view.Resize(FakeItem.ItemId, 9);

        Assert.Equal(WidgetLayout.MaxScale, item.ResizedTo); // clamped to 400 %
        Assert.Equal(shown + 1, item.Previews); // re-shown: a preset spot can depend on the size
        Assert.Empty(layoutSection.Get<WidgetLayout.LayoutData>().Widgets);
        overlay.Dispose();
    }

    private sealed class FakeItem : IEditLayoutItem
    {
        public const string ItemId = "alerts.banner";

        public string Id => ItemId;

        public bool Resizable { get; set; }

        public double Scale { get; set; } = 1;

        public double? ResizedTo { get; private set; }

        public int Previews { get; private set; }

        public void Resized(double scale) => ResizedTo = scale;

        public string DisplayName => "Alert banner";

        public (PixelRect, double)? LastArea { get; private set; }

        public PixelPoint? MovedTo { get; private set; }

        public (object Preview, PixelPoint Position) CreatePreview(PixelRect clientArea, double pixelScale)
        {
            LastArea = (clientArea, pixelScale);
            Previews++;
            return (new object(), new PixelPoint(7, 8));
        }

        public void Moved(PixelPoint position) => MovedTo = position;
    }

    private sealed class FakeView : IOverlayView
    {
        public Dictionary<string, PixelPoint> Items { get; } = [];

        public Dictionary<string, (double Scale, bool Resizable)> Hosted { get; } = [];

        public event EventHandler<WidgetMovedEventArgs>? WidgetMoved;

        public event EventHandler<WidgetResizedEventArgs>? WidgetResized;

        public event EventHandler? EditDoneRequested
        {
            add { }
            remove { }
        }

        public double OverlayPixelScale => 1.5;

        public void ShowGameWindow(GameWindowState state)
        {
        }

        public void AddWidget(string moduleId, string displayName, object? widget, PixelPoint position, double scale = 1)
        {
        }

        public void AddEditItem(string id, string displayName, object preview, PixelPoint position, double scale = 1, bool resizable = false)
        {
            Items[id] = position;
            Hosted[id] = (scale, resizable);
        }

        public void RemoveWidget(string moduleId) => Items.Remove(moduleId);

        public void SetEditMode(bool editing)
        {
        }

        public void Drop(string id, PixelPoint position) => WidgetMoved?.Invoke(this, new WidgetMovedEventArgs(id, position));

        public void Resize(string id, double scale) => WidgetResized?.Invoke(this, new WidgetResizedEventArgs(id, scale));
    }
}

public class BannerPlaceholderHostTests
{
    [Fact]
    public void A_non_resizable_edit_item_is_draggable_but_has_no_resize_grip()
    {
        StaThread.Run(() =>
        {
            var window = new OverlayWindow();
            window.AddEditItem("alerts.banner", "Alert banner", new TextBlock { Text = "Available" }, new PixelPoint(10, 20));
            window.SetEditMode(true);
            var host = window.HostFor("alerts.banner")!;

            Assert.False(host.Resizable);
            Assert.True(host.IsHitTestVisible);
            Assert.Equal(Visibility.Visible, host.Visibility);
            Assert.Equal(Visibility.Collapsed, host.Grip.Visibility);
            window.Close();
        });
    }
}

public class BannerPerSourceTests
{
    private static readonly PixelRect Game = new(0, 0, 1280, 720);

    [Fact]
    public void Each_source_keeps_its_own_placement_and_a_drag_only_changes_that_banner()
    {
        var alerts = new InMemorySettingsSection(AlertSettings.SectionKey);
        var layoutSection = new InMemorySettingsSection(WidgetLayout.SectionKey);
        var layout = new WidgetLayout(layoutSection);
        var summon = new BannerPosition(alerts, layout, BannerPosition.SummonLayoutKey, BannerPlacement.BelowCenter, BannerKind.Summon);
        var burst = new BannerPosition(alerts, layout, BannerPosition.BurstLayoutKey, BannerPlacement.TopCenter, BannerKind.Burst);
        var skill = new BannerPosition(alerts, layout);

        Assert.Equal(BannerPlacement.BelowCenter, summon.Placement);
        summon.SetPlacement(BannerPlacement.BottomLeft);
        burst.MoveTo(new PixelPoint(40, 50), Game);

        var saved = alerts.Get<AlertSettings>();
        Assert.Equal(BannerPlacement.BottomLeft, saved.SummonBanner.Placement);
        Assert.Equal(BannerPlacement.Custom, saved.BurstBanner.Placement);
        Assert.Equal(BannerPlacement.AboveCenter, skill.Placement); // the skill banner is untouched
        Assert.Equal(BannerPlacement.BottomLeft, summon.Placement);
    }

    [Fact]
    public void Reset_in_edit_layout_sends_summon_and_burst_back_to_their_starting_spot()
    {
        StaThread.Run(() =>
        {
            var alerts = new InMemorySettingsSection(AlertSettings.SectionKey);
            var layout = new WidgetLayout(new InMemorySettingsSection(WidgetLayout.SectionKey));
            var position = new BannerPosition(alerts, layout, BannerPosition.SummonLayoutKey, BannerPlacement.BelowCenter, BannerKind.Summon);
            var item = new BannerEditItem(position, "Summon banner", "Summon ending");
            var undo = item.Snapshot();
            position.SetPlacement(BannerPlacement.TopLeft);

            undo();
            Assert.Equal(BannerPlacement.BelowCenter, position.Placement);
            position.SetPlacement(BannerPlacement.TopLeft);
            item.Reset();
            Assert.Equal(BannerPlacement.BelowCenter, position.Placement);
        });
    }

    [Fact]
    public void Character_banner_has_no_settings_only_a_dragged_spot()
    {
        var alerts = new InMemorySettingsSection(AlertSettings.SectionKey);
        var layout = new WidgetLayout(new InMemorySettingsSection(WidgetLayout.SectionKey));
        var position = new BannerPosition(alerts, layout, BannerPosition.CharacterLayoutKey, BannerPlacement.BottomCenter, BannerKind.Character);
        var before = alerts.SaveCount;

        Assert.Equal(BannerPlacement.BottomCenter, position.Placement);
        position.MoveTo(new PixelPoint(10, 20), Game);

        Assert.Equal(before, alerts.SaveCount); // nothing saved on the Banners settings
        Assert.Equal(BannerPlacement.Custom, position.Placement);
        var rect = position.AnchorFor(Game).Rect;
        Assert.Equal(new PixelPoint(10, 20), new PixelPoint(rect.X, rect.Y));
    }

    [Fact]
    public void The_banners_page_has_one_card_per_source_listed_with_the_first_shown_and_each_saving_on_its_own()
    {
        StaThread.Run(() =>
        {
            var settings = new InMemorySettingsSection(AlertSettings.SectionKey);
            var fake = new FakeAlertServices();
            var cards = new[] { BannerKind.Skill, BannerKind.Summon, BannerKind.Burst, BannerKind.BossBind, BannerKind.Fight }
                .Select(k => new BannerSettingsCard(settings, fake, () => { }, k)).ToArray();
            var page = new MapleOverlay.App.Settings.BannersSettingsView(cards);

            Assert.True(cards[0].IsExpanded);
            Assert.Equal(0, page.Shown);
            Assert.Equal(["Skill Notifier", "Summons", "Burst / Mini burst", "Boss bind", "Damage Graph"], cards.Select(c => ((TextBlock)((DockPanel)c.Header).Children[1]).Text));
            Assert.NotNull(page);

            cards[1].Placement.SelectedItem = BannerPlacement.TopRight;
            cards[1].CombineBox.SelectedValue = BannerCombine.OnTop;
            cards[2].BannerSeconds.Value = 4;
            Assert.True(cards[2].BannerSeconds.IsEnabled);

            var saved = settings.Get<AlertSettings>();
            Assert.Equal(BannerPlacement.TopRight, saved.SummonBanner.Placement);
            Assert.Equal(BannerCombine.OnTop, saved.SummonBanner.Combine);
            Assert.Equal(BannerPlacement.AboveCenter, saved.BannerPlacement);
            Assert.Equal(BannerCombine.Stacked, saved.BannerCombine);
        });
    }

    [Fact]
    public void Boss_bind_card_starts_at_1_5_s_and_saves_Test_and_Reset_work()
    {
        StaThread.Run(() =>
        {
            var settings = new InMemorySettingsSection(AlertSettings.SectionKey);
            var fake = new FakeAlertServices();
            var card = new BannerSettingsCard(settings, fake.BossBindBanner, () => { }, BannerKind.BossBind);

            Assert.Equal(0, settings.SaveCount); // loading saves nothing
            Assert.Equal(1.5, card.BannerSeconds.Value);
            Assert.Equal(BannerPlacement.TopCenter, card.Placement.SelectedItem);
            Assert.Equal(BannerCombine.OnTop, card.CombineBox.SelectedValue);
            Assert.Equal("Top center, 1.5 s", card.Summary.Text);
            Assert.Equal(1.5, settings.Get<AlertSettings>().BossBindBanner.Seconds);

            card.Placement.SelectedItem = BannerPlacement.BottomRight;
            card.CombineBox.SelectedValue = BannerCombine.Stacked;
            Assert.True(card.BannerSeconds.SmallChange <= 0.5); // 1.5 s is a step of the box (the value saves when it rests)
            var saved = settings.Get<AlertSettings>();
            Assert.Equal(BannerPlacement.BottomRight, saved.BossBindBanner.Placement);
            Assert.Equal(BannerCombine.Stacked, saved.BossBindBanner.Combine);
            Assert.Equal(1.5, saved.BossBindBanner.Seconds);
            Assert.Equal(1.5, saved.BannerSeconds); // the other sources are untouched
            Assert.Equal(1.5, saved.SummonBanner.Seconds);

            card.Test.RaiseEvent(new System.Windows.RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
            Assert.Single(fake.BossBindBanner.Banners);

            card.Reset.RaiseEvent(new System.Windows.RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
            var back = settings.Get<AlertSettings>().BossBindBanner;
            Assert.Null(back.Placement);
            Assert.Equal(1.5, back.Seconds);
            Assert.Equal(BannerCombine.OnTop, back.Combine);
        });
    }

    [Fact]
    public void The_damage_graphs_banner_has_a_card_and_a_spot_of_its_own() => StaThread.Run(() =>
    {
        var settings = new InMemorySettingsSection(AlertSettings.SectionKey);
        var fake = new FakeAlertServices();
        var card = new BannerSettingsCard(settings, fake.FightBanner, () => { }, BannerKind.Fight);
        Assert.Equal("Top right, 1.5 s", card.Summary.Text);
        card.Placement.SelectedItem = BannerPlacement.BottomLeft;
        card.Test.RaiseEvent(new System.Windows.RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
        Assert.Single(fake.FightBanner.Banners);
        var saved = settings.Get<AlertSettings>();
        Assert.Equal((BannerPlacement.BottomLeft, null), (saved.FightBanner.Placement, saved.BossBindBanner.Placement));

        var position = new BannerPosition(settings, new WidgetLayout(new InMemorySettingsSection(WidgetLayout.SectionKey)), BannerPosition.FightLayoutKey, BannerPlacement.TopRight, BannerKind.Fight);
        Assert.Equal(BannerPlacement.BottomLeft, position.Placement);
        position.MoveTo(new PixelPoint(40, 50), Game);
        Assert.Equal(BannerPlacement.Custom, settings.Get<AlertSettings>().FightBanner.Placement);
    });

    [Fact]
    public void Boss_bind_banner_position_keeps_its_own_placement()
    {
        var alerts = new InMemorySettingsSection(AlertSettings.SectionKey);
        var layout = new WidgetLayout(new InMemorySettingsSection(WidgetLayout.SectionKey));
        var position = new BannerPosition(alerts, layout, BannerPosition.BossBindLayoutKey, BannerPlacement.TopCenter, BannerKind.BossBind);

        Assert.Equal(BannerPlacement.TopCenter, position.Placement);
        position.SetPlacement(BannerPlacement.BottomLeft);
        Assert.Equal(BannerPlacement.BottomLeft, alerts.Get<AlertSettings>().BossBindBanner.Placement);
        position.MoveTo(new PixelPoint(40, 50), Game);
        Assert.Equal(BannerPlacement.Custom, position.Placement);
    }
}
