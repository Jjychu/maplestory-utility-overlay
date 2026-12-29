using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Threading;
using MapleOverlay.Core;
using MapleOverlay.Features.SkillNotifier;
using MapleOverlay.TestSupport;

namespace MapleOverlay.App.Tests;

/// <summary>The selected skill's icon opens the quickslot grid on its own, to go to another skill.</summary>
public class SkillIconPopupTests
{
    private static T Part<T>(SkillNotifierSettingsView view, string name) where T : DependencyObject =>
        (T)LogicalTreeHelper.FindLogicalNode(view, name);

    private static void Click(Button button) => button.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));

    private static (SkillNotifierSettingsView View, WatchedSkill First, WatchedSkill Second, WatchedSkill Look) Page(int columns)
    {
        var settings = new SkillNotifierSettings();
        var first = settings.AddSkill("One")!;
        first.Slot = new QuickslotSlot(0, 0);
        var second = settings.AddSkill("Two")!;
        second.Slot = new QuickslotSlot(1, 3);
        var look = settings.AddSkill("Two alt")!;
        (look.Slot, look.AlternativeOf) = (second.Slot, second.Id);
        var quickslots = new FakeQuickslots();
        if (columns > 0)
        {
            quickslots.SetUp(columns);
        }
        var view = new SkillNotifierSettingsView(settings, _ => { }, quickslots);
        // A popup opens only from a page that is loaded.
        new Window { Content = view, Width = 900, Height = 900, Left = -3000, Top = 0, ShowInTaskbar = false, ShowActivated = false }.Show();
        view.Dispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);
        return (view, first, second, look);
    }

    [Fact]
    public void The_icon_opens_the_grid_and_a_skill_in_it_is_gone_to() => StaThread.Run(() =>
    {
        var (view, first, second, _) = Page(8);
        view.Select(first);
        var popup = Part<Popup>(view, "SkillPopup");
        var grid = Part<UniformGrid>(view, "SkillPopupGrid");

        Click(Part<Button>(view, "SkillIconButton"));

        Assert.True(popup.IsOpen);
        Assert.Equal(16, grid.Children.Count);
        Click(grid.Children.OfType<Button>().Single(c => ReferenceEquals(c.Tag, second)));
        Assert.Same(second, view.Selected);
        Assert.False(popup.IsOpen);
        Assert.Equal(new QuickslotSlot(0, 0), first.Slot); // it goes to a skill, it moves none
        Window.GetWindow(view)!.Close();
    });

    [Fact]
    public void On_an_alternative_look_the_popup_shows_the_alternative_looks() => StaThread.Run(() =>
    {
        var (view, _, _, look) = Page(8);
        view.Select(look);

        Click(Part<Button>(view, "SkillIconButton"));

        var skills = Part<UniformGrid>(view, "SkillPopupGrid").Children.OfType<Button>().Select(c => c.Tag).OfType<WatchedSkill>();
        Assert.Same(look, Assert.Single(skills));
        Part<Popup>(view, "SkillPopup").IsOpen = false;
        Window.GetWindow(view)!.Close();
    });

    [Fact]
    public void The_switch_changes_the_popups_set_and_leaves_the_page_until_a_skill_is_clicked() => StaThread.Run(() =>
    {
        var (view, first, _, look) = Page(8);
        view.Select(first);
        Click(Part<Button>(view, "SkillIconButton"));
        var alt = Part<RadioButton>(view, "SkillPopupAlt");
        Assert.True(Part<RadioButton>(view, "SkillPopupMain").IsChecked);

        alt.IsChecked = true;
        alt.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));

        Assert.False(Part<RadioButton>(view, "SkillPopupMain").IsChecked);
        Assert.Same(first, view.Selected);
        Assert.True(Part<Popup>(view, "SkillPopup").IsOpen);
        Click(Part<UniformGrid>(view, "SkillPopupGrid").Children.OfType<Button>().Single(c => ReferenceEquals(c.Tag, look)));
        Assert.Same(look, view.Selected);
        Assert.False(Part<Popup>(view, "SkillPopup").IsOpen);
        Window.GetWindow(view)!.Close();
    });

    // What a press does before any click: it goes down through the window to what is pressed.
    private static void Press(UIElement on) => on.RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice, 0, MouseButton.Left)
    {
        RoutedEvent = Mouse.PreviewMouseDownEvent,
    });

    [Fact]
    public void Clicking_the_icon_again_closes_the_popup_and_the_click_after_that_opens_it() => StaThread.Run(() =>
    {
        var (view, first, _, _) = Page(8);
        view.Select(first);
        var icon = Part<Button>(view, "SkillIconButton");
        var popup = Part<Popup>(view, "SkillPopup");

        foreach (var open in new[] { true, false, true, false })
        {
            Press(icon);
            Assert.Equal(!open, popup.IsOpen); // the press leaves it to the click
            Click(icon);
            Assert.Equal(open, popup.IsOpen);
        }
        Window.GetWindow(view)!.Close();
    });

    [Fact]
    public void A_press_elsewhere_closes_the_popup_and_one_in_it_does_not() => StaThread.Run(() =>
    {
        var (view, first, _, _) = Page(8);
        view.Select(first);
        var popup = Part<Popup>(view, "SkillPopup");
        Click(Part<Button>(view, "SkillIconButton"));

        Press(Part<RadioButton>(view, "SkillPopupAlt"));
        Assert.True(popup.IsOpen);
        Press(Part<Button>(view, "AddButton"));
        Assert.False(popup.IsOpen);
        Window.GetWindow(view)!.Close();
    });

    [Fact]
    public void The_popup_is_placed_right_of_the_icon()
    {
        var place = Assert.Single(SkillNotifierSettingsView.BesideIcon(new Size(500, 100), new Size(40, 40), default));
        Assert.True(place.Point.X >= 40);
        Assert.Equal(0, place.Point.Y);
    }

    [Fact]
    public void Without_a_bar_the_icon_opens_nothing() => StaThread.Run(() =>
    {
        var (view, first, _, _) = Page(0);
        view.Select(first);

        Click(Part<Button>(view, "SkillIconButton"));

        Assert.False(Part<Popup>(view, "SkillPopup").IsOpen);
        Window.GetWindow(view)!.Close();
    });
}
