using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Threading;
using MapleOverlay.App.Alerts;
using MapleOverlay.App.Modules;
using MapleOverlay.App.Overlay;
using MapleOverlay.App.Settings;
using MapleOverlay.Core;
using MapleOverlay.Core.Alerts;
using MapleOverlay.Core.Events;
using MapleOverlay.TestSupport;

namespace MapleOverlay.App.Tests.Overlay;

/// <summary>Banners the player put on one spot: in the layout, in edit layout, as they show and on the Banners page.</summary>
public class CombinedBannersTests
{
    private const string Skill = BannerPosition.LayoutKey, Summon = BannerPosition.SummonLayoutKey, Burst = BannerPosition.BurstLayoutKey;

    [Fact]
    public void Groups_join_whole_come_apart_and_an_item_is_only_in_one()
    {
        var layout = new WidgetLayout(new InMemorySettingsSection(WidgetLayout.SectionKey));
        Assert.Empty(layout.GroupOf("a"));
        layout.Combine(["a"]);
        Assert.Empty(layout.Groups); // one is no group

        layout.Combine(["a", "b"]);
        layout.Combine(["c", "d"]);
        Assert.Equal(2, layout.Groups.Count);
        layout.Combine(["d", "b"]);
        Assert.Equal(["c", "d", "a", "b"], Assert.Single(layout.Groups));

        layout.Separate("b");
        Assert.Empty(layout.Groups);
    }

    [Fact]
    public void A_file_with_odd_groups_loads_what_makes_sense()
    {
        var section = new InMemorySettingsSection(WidgetLayout.SectionKey);
        section.Set(new WidgetLayout.LayoutData { Combined = [["a", "", "b"], ["b", "c"], null!, ["d", "d"]] });

        Assert.Equal(["a", "b"], Assert.Single(new WidgetLayout(section).Groups));
    }

    /// <summary>The real overlay window without ever showing it, run by the real controller with the real banners.</summary>
    private sealed class Stage : IDisposable
    {
        public Stage()
        {
            Window = new OverlayWindow();
            // So much that it is 1280 x 720 units on this screen, as the pictures are drawn.
            var game = new PixelRect(0, 0, (int)(1280 * Window.PixelScale), (int)(720 * Window.PixelScale));
            Tracker = new StubGameWindowTracker(new GameWindowState(GameWindowStatus.Visible, game));
            Layout = new WidgetLayout(new InMemorySettingsSection(WidgetLayout.SectionKey));
            Alerts = AlertServices.Create(Settings, Tracker, Layout);
            Window.Resources.MergedDictionaries.Add((ResourceDictionary)Application.LoadComponent(
                new Uri("/MapleOverlay;component/Theme/Theme.xaml", UriKind.Relative)));
            IEditLayoutItem?[] items = [Alerts.BannerEditItem, Alerts.SummonBannerEditItem, Alerts.BurstBannerEditItem];
            Controller = new OverlayController(
                new ModuleRegistry(),
                _ => new ModuleContext(new EventBus(new ManualUiDispatcher()), new FakeClock(), new InMemorySettingsSection(), new FakeAlertServices(), new FakeTemplateImages()),
                new ModuleEnablement(new InMemorySettingsSection(ModuleEnablement.SectionKey)), Layout, Tracker, new Unshown(Window), [.. items.OfType<IEditLayoutItem>()]);
            Alerts.SeparateRequested = Controller.Separate;
            Controller.CombinedChanged += (_, _) => Alerts.RefreshCombined();
            Controller.Start();
        }

        public InMemorySettingsSection Settings { get; } = new(AlertSettings.SectionKey);

        public StubGameWindowTracker Tracker { get; }

        public WidgetLayout Layout { get; }

        public AlertServices Alerts { get; }

        public OverlayWindow Window { get; }

        public OverlayController Controller { get; }

        public void Edit()
        {
            Controller.SetEditLayout(true);
            EditLayoutScene.Layout(Window);
        }

        public void SelectAll()
        {
            Window.BeginSelectionBox(new Point(1, 1));
            Window.DragSelectionBox(new Point(1279, 719));
            Window.EndSelectionBox();
        }

        public Button Button(string content) =>
            ((WrapPanel)Window.FindName("EditButtons")).Children.OfType<Button>().Single(b => (string)b.Content == content);

        public void Click(string content)
        {
            Button(content).RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
            EditLayoutScene.Layout(Window);
        }

        public void Dispose()
        {
            Controller.Dispose();
            Window.Close();
        }
    }

    private sealed class Unshown(OverlayWindow window) : IOverlayView
    {
        public void ShowGameWindow(GameWindowState state)
        {
        }

        public double OverlayPixelScale => window.PixelScale;

        public void AddWidget(string moduleId, string displayName, object? widget, PixelPoint position, double scale = 1) =>
            window.AddWidget(moduleId, displayName, widget, position, scale);

        public void AddEditItem(string id, string displayName, object preview, PixelPoint position, double scale = 1, bool resizable = false) =>
            window.AddEditItem(id, displayName, preview, position, scale, resizable);

        public void SetCombining(string id, bool combinable, IReadOnlyList<EditItemName> members) => window.SetCombining(id, combinable, members);

        public void RemoveWidget(string moduleId) => window.RemoveWidget(moduleId);

        public void SetEditMode(bool editing) => window.SetEditMode(editing);

        public event EventHandler<WidgetMovedEventArgs>? WidgetMoved { add => window.WidgetMoved += value; remove => window.WidgetMoved -= value; }

        public event EventHandler<WidgetResizedEventArgs>? WidgetResized { add => window.WidgetResized += value; remove => window.WidgetResized -= value; }

        public event EventHandler? EditDoneRequested { add => window.EditDoneRequested += value; remove => window.EditDoneRequested -= value; }

        public event EventHandler? EditCancelRequested { add => window.EditCancelRequested += value; remove => window.EditCancelRequested -= value; }

        public event EventHandler? EditResetRequested { add => window.EditResetRequested += value; remove => window.EditResetRequested -= value; }

        public event EventHandler<string>? SettingsRequested { add => window.SettingsRequested += value; remove => window.SettingsRequested -= value; }

        public event EventHandler<CombineRequest>? CombineRequested { add => window.CombineRequested += value; remove => window.CombineRequested -= value; }

        public event EventHandler<IReadOnlyList<string>>? SeparateRequested { add => window.SeparateRequested += value; remove => window.SeparateRequested -= value; }
    }

    [Fact]
    public void Combining_leaves_one_placeholder_and_separating_brings_the_others_back_where_they_were() => StaThread.Run(() =>
    {
        using var stage = new Stage();
        stage.Edit();
        Assert.Equal(Visibility.Collapsed, stage.Button("Combine Banners").Visibility);
        stage.SelectAll();
        Assert.Equal(Visibility.Visible, stage.Button("Combine Banners").Visibility);
        Assert.Equal(Visibility.Collapsed, stage.Button("Separate Banners").Visibility);
        var burst = stage.Window.HostFor(Burst)!.Position;
        EditLayoutScene.Save(stage.Window, "combine-1-selected");

        stage.Click("Combine Banners");
        Assert.Equal([Skill, Summon, Burst], stage.Layout.GroupOf(Burst));
        Assert.NotNull(stage.Window.HostFor(Skill));
        Assert.Null(stage.Window.HostFor(Summon));
        Assert.Null(stage.Window.HostFor(Burst));
        Assert.Equal(Visibility.Collapsed, stage.Button("Combine Banners").Visibility);
        Assert.Equal(Visibility.Visible, stage.Button("Separate Banners").Visibility); // it is still selected
        EditLayoutScene.Save(stage.Window, "combine-2-combined");

        stage.Click("Separate Banners");
        Assert.Empty(stage.Layout.Groups);
        Assert.Equal(burst, stage.Window.HostFor(Burst)!.Position);
        Assert.NotNull(stage.Window.HostFor(Summon));
    });

    [Theory]
    [InlineData(1280)]
    [InlineData(683)] // 1024 pixels at 150 %
    [InlineData(400)]
    public void Every_button_stays_on_screen_with_all_of_them_showing(int width) => StaThread.Run(() =>
    {
        using var stage = new Stage();
        stage.Layout.Combine([Skill, Burst]);
        stage.Edit();
        stage.SelectAll();
        var root = (FrameworkElement)stage.Window.Content;
        root.Measure(new Size(width, 576));
        root.Arrange(new Rect(0, 0, width, 576));
        root.UpdateLayout();

        var buttons = ((WrapPanel)stage.Window.FindName("EditButtons")).Children.OfType<Button>().ToList();
        Assert.Equal(5, buttons.Count(b => b.IsVisible || b.Visibility == Visibility.Visible));
        Assert.All(buttons, b =>
        {
            var place = b.TransformToAncestor(root).TransformBounds(new Rect(b.RenderSize));
            Assert.True(place.Left >= 0 && place.Right <= width && place.Width > 40, $"{b.Content}: {place}");
        });
        EditLayoutScene.SavePage(root, $"bar-{width}", width, 576);
    });

    [Fact]
    public void A_click_on_the_combined_banner_offers_to_separate_it() => StaThread.Run(() =>
    {
        using var stage = new Stage();
        stage.Layout.Combine([Skill, Burst]);
        stage.Edit();
        Assert.Equal(Visibility.Collapsed, stage.Button("Separate Banners").Visibility);

        stage.Window.BeginDrag(stage.Window.HostFor(Skill)!, new Point(640, 250));
        stage.Window.EndDrag(save: true);

        Assert.Equal(Visibility.Visible, stage.Button("Separate Banners").Visibility);
    });

    [Theory]
    [InlineData("Cancel", false)] // back to the group there was
    [InlineData("Reset Positions", true)]
    public void Cancel_puts_the_groups_back_and_reset_takes_them_apart(string button, bool apart) => StaThread.Run(() =>
    {
        using var stage = new Stage();
        stage.Layout.Combine([Skill, Burst]);
        stage.Edit();
        stage.SelectAll();
        stage.Click("Combine Banners");
        Assert.Equal(3, stage.Layout.GroupOf(Skill).Count);

        stage.Click(button);

        Assert.Equal(apart ? [] : [Skill, Burst], stage.Layout.GroupOf(Skill));
    });

    private static List<Rect> Places(BannerService service)
    {
        EditLayoutScene.Settle();
        service.Drawn!.UpdateLayout();
        return [.. service.Drawn.Children.OfType<FrameworkElement>().Where(e => Panel.GetZIndex(e) >= 1000)
            .Select(e => new Rect(Canvas.GetLeft(e), Canvas.GetTop(e), e.DesiredSize.Width, e.DesiredSize.Height))];
    }

    [Theory]
    [InlineData(BannerCombine.Stacked, 3)]
    [InlineData(BannerCombine.Overlap, 3)]
    [InlineData(BannerCombine.OnTop, 1)]
    public void Combined_banners_share_the_first_ones_spot_the_way_the_player_chose(BannerCombine choice, int showing) => StaThread.Run(() =>
    {
        using var stage = new Stage();
        stage.Settings.Set(new AlertSettings { CombinedBanners = choice });
        stage.Layout.SetScale(Skill, 1.5, new PixelPoint(0, 0));
        stage.Layout.Combine([Skill, Summon, Burst]);
        var (skill, summon, burst) = ((BannerService)stage.Alerts.Banner, (BannerService)stage.Alerts.SummonBanner, (BannerService)stage.Alerts.BurstBanner);

        skill.ShowNow("Available", null, "same key");
        summon.ShowNow("Summon ending in 5s", null, "same key");
        burst.ShowNow("Burst ready", null, "same key");

        Assert.Equal((showing, 0, 0), (skill.Count, summon.Count, burst.Count));
        Assert.NotNull(burst.Inspect("same key"));
        var places = Places(skill);
        if (choice == BannerCombine.Stacked)
        {
            Assert.Equal(places.OrderBy(p => p.Y), places);
            Assert.All(places.Zip(places.Skip(1)), p => Assert.True(p.Second.Y >= p.First.Bottom, $"{p.First} and {p.Second}"));
        }
        EditLayoutScene.SaveOverGame(skill.Drawn!, $"combine-shown-{choice}");
        skill.DismissAll();
    });

    [Fact]
    public void A_source_that_shows_one_banner_at_a_time_still_does_while_combined() => StaThread.Run(() =>
    {
        using var stage = new Stage();
        var settings = new AlertSettings();
        settings.SplitBannerSources();
        settings.BurstBanner.Combine = BannerCombine.OnTop;
        stage.Settings.Set(settings);
        stage.Layout.Combine([Skill, Burst]);
        var (skill, burst) = ((BannerService)stage.Alerts.Banner, (BannerService)stage.Alerts.BurstBanner);

        skill.ShowNow("Available", null, "a");
        burst.ShowNow("Burst ready", null, "burst");
        burst.ShowNow("Mini burst ready", null, "mini");

        Assert.NotNull(skill.Inspect("a"));
        Assert.Null(burst.Inspect("burst"));
        Assert.NotNull(burst.Inspect("mini"));
        skill.DismissAll();
    });

    [Fact]
    public void Combined_banners_keep_their_own_sources_style() => StaThread.Run(() =>
    {
        using var stage = new Stage();
        var settings = new AlertSettings();
        settings.SplitBannerSources();
        settings.SummonBanner.Style = BannerStyle.Ribbon;
        settings.SummonBanner.Opacity = 60;
        stage.Settings.Set(settings);
        stage.Layout.Combine([Skill, Summon]);
        var skill = (BannerService)stage.Alerts.Banner;

        skill.ShowNow("Available", null, "a");
        ((BannerService)stage.Alerts.SummonBanner).ShowNow("Summon ending in 5s", null, "b");

        // Every style but the usual one draws a backdrop.
        static bool Styled(DependencyObject at) => at.GetType().Name == "Backdrop" || LogicalTreeHelper.GetChildren(at).OfType<DependencyObject>().Any(Styled);
        Assert.Equal([false, true], skill.Drawn!.Children.OfType<FrameworkElement>().Select(Styled));
        EditLayoutScene.SaveOverGame(skill.Drawn, "combined-styles");
        skill.DismissAll();
    });

    [Fact]
    public void Combined_banners_keep_their_own_sources_entry_animation() => StaThread.Run(() =>
    {
        using var stage = new Stage();
        var settings = new AlertSettings();
        settings.SplitBannerSources();
        settings.SummonBanner.SkipEntry = true;
        stage.Settings.Set(settings);
        stage.Layout.Combine([Skill, Summon]);
        var skill = (BannerService)stage.Alerts.Banner;

        skill.ShowNow("Available", null, "a");
        ((BannerService)stage.Alerts.SummonBanner).ShowNow("Summon ending in 5s", null, "b");

        Assert.Equal([true, false], skill.Drawn!.Children.OfType<FrameworkElement>().Select(AlertAnimations.AnyAnimated));
        skill.DismissAll();
    });

    [Fact]
    public void Each_banner_shows_as_solid_as_its_own_source_is_set() => StaThread.Run(() =>
    {
        using var stage = new Stage();
        var cards = stage.Alerts.CreateBannerCards().OfType<BannerSettingsCard>().ToList();
        var settings = new AlertSettings { BannerOpacity = 5 };
        Assert.Equal(AlertSettings.MinBannerOpacity, settings.BannerOpacity); // never too faint to see
        settings.SplitBannerSources();
        settings.BannerOpacity = 100;
        settings.SummonBanner.Opacity = 40;
        settings.BannerSkipEntry = settings.SummonBanner.SkipEntry = true; // a banner fading in reads fainter than it is set
        stage.Settings.Set(settings);
        stage.Layout.Combine([Skill, Summon]);
        var (skill, summon) = ((BannerService)stage.Alerts.Banner, (BannerService)stage.Alerts.SummonBanner);

        skill.ShowNow("Available", null, "a");
        summon.ShowNow("Summon ending in 5s", null, "b");
        Assert.Equal(2, Places(skill).Count);
        Assert.Equal([1d, 0.4], skill.Drawn!.Children.OfType<Grid>().Select(g => ((UIElement)g.Children[0]).Opacity));
        Assert.All(skill.Drawn.Children.OfType<Grid>(), g => Assert.Equal(1, g.Opacity)); // left to the fades
        EditLayoutScene.SaveOverGame(skill.Drawn, "opacity-shown");
        skill.DismissAll();

        cards[1].Reload();
        Assert.Equal(40, cards[1].BannerOpacity.Value);
        cards[1].Reset.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
        Assert.Equal(100, stage.Settings.Get<AlertSettings>().SummonBanner.Opacity);
    });

    [Fact]
    public void A_held_banner_comes_down_also_after_the_banners_were_separated() => StaThread.Run(() =>
    {
        void Wait() => Dispatcher.CurrentDispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);
        using var stage = new Stage();
        stage.Layout.Combine([Skill, Burst]);
        var (skill, burst) = ((BannerService)stage.Alerts.Banner, (BannerService)stage.Alerts.BurstBanner);
        burst.Hold("Restart", "held");
        Wait();
        Assert.Equal(1, skill.Count);

        stage.Layout.Separate(Burst);
        burst.Dismiss("held");
        var until = DateTime.UtcNow.AddSeconds(5);
        while (skill.Count > 0 && DateTime.UtcNow < until)
        {
            Wait();
        }

        Assert.Equal(0, skill.Count);
    });

    [Fact]
    public void The_Combined_tab_saves_the_choice_lists_the_groups_and_separates_them() => StaThread.Run(() =>
    {
        using var stage = new Stage();
        stage.Layout.Combine([Skill, Summon]);
        var cards = stage.Alerts.CreateBannerCards();
        var page = new BannersSettingsView([.. cards]);
        page.Resources.MergedDictionaries.Add((ResourceDictionary)Application.LoadComponent(
            new Uri("/MapleOverlay;component/Theme/Theme.xaml", UriKind.Relative)));
        page.SetResourceReference(Panel.BackgroundProperty, "Theme.Bg");
        page.SetResourceReference(TextBlock.ForegroundProperty, "Theme.Text");
        var combined = Assert.IsType<CombinedBannersCard>(cards[^1]);
        var sources = cards.OfType<BannerSettingsCard>().ToList();

        sources[1].BannerOpacity.Value = 60;
        page.Show(1);
        EditLayoutScene.SavePage(page, "combine-page-summons");
        Assert.False(sources[1].Placement.IsEnabled); // the skill banner's spot
        Assert.True(sources[0].Placement.IsEnabled && sources[2].Placement.IsEnabled);

        page.Show(cards.Count - 1);
        EditLayoutScene.SavePage(page, "combine-page-combined");
        combined.CombineBox.SelectedValue = BannerCombine.OnTop;
        Assert.Equal(BannerCombine.OnTop, stage.Settings.Get<AlertSettings>().CombinedBanners);

        Assert.IsType<StackPanel>(Assert.Single(combined.Rows.Children.OfType<UIElement>())).Children.OfType<Button>().Single().RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
        Assert.Empty(stage.Layout.Groups);
        Assert.True(sources[1].Placement.IsEnabled);
        Assert.False(combined.Test.IsEnabled);
    });

    private static List<Button> Menu(Stage stage, string id)
    {
        var host = stage.Window.HostFor(id)!;
        stage.Window.OpenMenu(host, new Point(Canvas.GetLeft(host) + 60, Canvas.GetTop(host) + 25));
        EditLayoutScene.Layout(stage.Window);
        return [.. ((StackPanel)stage.Window.FindName("ItemMenuRows")).Children.OfType<Button>()];
    }

    private static void Pick(Stage stage, string id, string row)
    {
        Menu(stage, id).Single(b => (string)b.Content == row).RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
        EditLayoutScene.Layout(stage.Window);
    }

    [Fact]
    public void The_menu_combines_on_the_clicked_banners_spot_and_separates_again() => StaThread.Run(() =>
    {
        using var stage = new Stage();
        stage.Edit();
        var one = Menu(stage, Burst);
        Assert.Equal(["Burst Banner Settings", "Combine (Select 2 or More Banners First)", "Match Size (Select 2 or More First)", "Reset Size"], one.Select(b => b.Content));
        Assert.False(one[1].IsEnabled);
        Assert.False(one[2].IsEnabled);
        Assert.False(one[3].IsEnabled); // it has its usual size
        Assert.Equal([stage.Window.HostFor(Burst)!], stage.Window.SelectedHosts);

        stage.SelectAll();
        Menu(stage, Summon);
        EditLayoutScene.Save(stage.Window, "menu-1-several");
        var spot = stage.Window.HostFor(Summon)!.Position;
        Pick(stage, Summon, "Combine Selected Banners Here");
        Assert.Equal([Summon, Skill, Burst], stage.Layout.GroupOf(Skill));
        Assert.Equal(spot, stage.Window.HostFor(Summon)!.Position);

        var rows = Menu(stage, Summon).Select(b => (string)b.Content).ToList();
        Assert.Equal(["Summon Banner Settings", "Skill Notifier Banner Settings", "Burst Banner Settings", "Combined Banner Settings"], rows.Take(4));
        EditLayoutScene.Save(stage.Window, "menu-2-combined");
        Pick(stage, Summon, "Separate Banners");
        Assert.Empty(stage.Layout.Groups);
    });

    [Fact]
    public void Settings_from_the_menu_end_edit_layout_keep_the_moves_and_ask_for_that_item() => StaThread.Run(() =>
    {
        using var stage = new Stage();
        var asked = new List<(string Id, bool Editing)>();
        stage.Controller.ItemSettingsRequested += (_, id) => asked.Add((id, stage.Controller.IsEditingLayout));
        stage.Edit();
        var host = stage.Window.HostFor(Burst)!;
        stage.Window.BeginDrag(host, new Point(0, 0));
        stage.Window.DragTo(new Point(50, 200), snap: false);
        stage.Window.EndDrag(save: true);
        var moved = host.Position;

        Pick(stage, Burst, "Burst Banner Settings");

        Assert.Equal([(Burst, false)], asked); // the overlay lets clicks through before the window opens
        Assert.Equal(moved, stage.Layout.TryGetPosition(Burst));
        Assert.Equal(Visibility.Collapsed, ((Border)stage.Window.FindName("ItemMenu")).Visibility);
    });

    [Fact]
    public void Matching_and_resizing_together_give_banners_one_percentage_and_save_it_for_each() => StaThread.Run(() =>
    {
        using var stage = new Stage();
        stage.Layout.SetScale(Burst, 1.5, new PixelPoint(0, 0));
        string[] all = [Skill, Summon, Burst];
        stage.Edit();
        stage.SelectAll();

        Pick(stage, Burst, "Make Selected This Size");
        Assert.All(all, id => Assert.Equal((1.5, 1.5), (stage.Layout.GetScale(id), stage.Window.HostFor(id)!.Scale)));

        var host = stage.Window.HostFor(Summon)!;
        stage.Window.BeginResize(host, new Point(0, 0));
        stage.Window.ResizeTo(host, new Point(-host.ActualWidth / 3, -host.ActualHeight / 3), snap: false);
        Assert.All(all, id => Assert.Equal(1, stage.Window.HostFor(id)!.Scale, 2)); // as it is dragged
        Assert.All(all, id => Assert.Equal(1.5, stage.Layout.GetScale(id)));
        stage.Window.EndResize();
        Assert.All(all, id => Assert.Equal(1, stage.Layout.GetScale(id), 2));
        Assert.Single(all.Select(stage.Layout.GetScale).Distinct());

        stage.Click("Cancel");
        Assert.Equal([1, 1, 1.5], all.Select(stage.Layout.GetScale));
    });

    [Fact]
    public void The_menu_resets_the_size() => StaThread.Run(() =>
    {
        using var stage = new Stage();
        stage.Layout.SetScale(Summon, 2, new PixelPoint(100, 100));
        stage.Edit();

        Pick(stage, Summon, "Reset Size");
        Assert.Equal(1, stage.Layout.GetScale(Summon));
        Assert.Equal(1, stage.Window.HostFor(Summon)!.Scale);
    });

    [Fact]
    public void The_menu_stays_on_screen_at_the_corner() => StaThread.Run(() =>
    {
        using var stage = new Stage();
        stage.Edit();
        stage.Window.OpenMenu(stage.Window.HostFor(Skill)!, new Point(1278, 718));
        EditLayoutScene.Layout(stage.Window);

        var menu = (Border)stage.Window.FindName("ItemMenu");
        Assert.True(Canvas.GetLeft(menu) + menu.ActualWidth <= 1281 && Canvas.GetTop(menu) + menu.ActualHeight <= 721);
    });

    [Fact]
    public void Every_item_leads_to_its_page_and_the_banners_page_opens_its_card() => StaThread.Run(() =>
    {
        var charges = new Features.Charges.ChargeTrackerModule();
        IFeatureModule[] modules = [new Features.Fatal.FatalModule(), charges, new Features.DamageGraph.DamageGraphModule()];
        Assert.Equal((modules[0].DisplayName, null), App.PageOf("fatal", modules));
        Assert.Equal((charges.DisplayName, "x1"), App.PageOf($"{charges.Id}.x1", modules));
        Assert.Equal((modules[2].DisplayName, null), App.PageOf("damage-graph", modules));
        Assert.Equal((AppPages.Banners, Burst), App.PageOf(Burst, modules));
        Assert.Equal((GeneralSettingsView.Title, null), App.PageOf(BannerPosition.CharacterLayoutKey, modules));

        using var stage = new Stage();
        var page = new BannersSettingsView([.. stage.Alerts.CreateBannerCards()]);
        foreach (var (key, index) in new[] { (Burst, 2), (BannerPosition.FightLayoutKey, 4), (OverlayController.CombinedId, 5), (Skill, 0) })
        {
            page.ShowSection(key);
            Assert.Equal(index, page.Shown);
        }

        var a = charges.AddQuickslotSkill(new QuickslotSlot(0, 0), null)!;
        var b = charges.AddQuickslotSkill(new QuickslotSlot(0, 1), null)!;
        var view = new Features.Charges.ChargeSettingsView(charges, null);
        view.ShowSection(b.Id);
        Assert.Same(b, view.Selected);
        view.ShowSection("gone");
        Assert.Same(b, view.Selected);
        view.ShowSection(a.Id);
        Assert.Same(a, view.Selected);
    });
}
