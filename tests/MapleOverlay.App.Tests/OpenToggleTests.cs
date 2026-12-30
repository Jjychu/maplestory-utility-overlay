using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using MapleOverlay.App.Alerts;
using MapleOverlay.App.Characters;
using MapleOverlay.App.Settings;
using MapleOverlay.App.Tray;
using MapleOverlay.Features.Common;
using MapleOverlay.Features.SkillNotifier;
using MapleOverlay.Features.Summons;
using MapleOverlay.TestSupport;

namespace MapleOverlay.App.Tests;

/// <summary>A button that opens a pop-up or menu closes it with the next click.</summary>
public class OpenToggleTests
{
    private static Window In(UIElement content) => new() { Content = content, Width = 900, Height = 700 };

    private static T Part<T>(FrameworkElement view, string name) where T : DependencyObject => (T)LogicalTreeHelper.FindLogicalNode(view, name);

    private static (Window Window, Button Button, Popup Popup) WithPopup()
    {
        var button = new Button { Content = "Open", Width = 80, Height = 30 };
        var popup = new Popup { PlacementTarget = button, Placement = PlacementMode.Bottom, StaysOpen = false, Child = new Border { Width = 60, Height = 60 } };
        button.Click += (_, _) => OpenToggle.Toggle(button, popup);
        return (In(new Grid { Children = { button } }), button, popup);
    }

    [Fact]
    public void A_popup() => StaThread.Run(() =>
    {
        var (window, button, popup) = WithPopup();
        Clicks.Toggle(window, () => button, () => popup.IsOpen);
        window.Close();
    });

    [Fact]
    public void A_menu_made_for_each_click() => StaThread.Run(() =>
    {
        var button = new Button { Content = "Open", Width = 80, Height = 30 };
        List<ContextMenu> menus = [];
        button.Click += (_, _) =>
        {
            menus.Add(new ContextMenu { PlacementTarget = button, Placement = PlacementMode.Bottom, Items = { new MenuItem { Header = "One" } } });
            OpenToggle.Toggle(button, menus[^1]);
        };
        var window = In(new Grid { Children = { button } });
        Clicks.Toggle(window, () => button, () => menus.Exists(m => m.IsOpen));
        window.Close();
    });

    [Fact]
    public void Closed_another_way_the_next_click_opens() => StaThread.Run(() =>
    {
        var (window, button, popup) = WithPopup();
        window.Show();
        Clicks.Click(button);
        popup.IsOpen = false; // Escape, an item, a click elsewhere
        Clicks.Wait();
        Clicks.Click(button);
        Assert.True(popup.IsOpen);
        window.Close();
    });

    [Fact]
    public void A_press_that_ends_without_a_click_closes_and_the_next_click_opens() => StaThread.Run(() =>
    {
        var (window, button, popup) = WithPopup();
        window.Show();
        button.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
        Clicks.Press(button);
        Assert.False(popup.IsOpen);
        Clicks.Key(button);
        Assert.True(popup.IsOpen);
        popup.IsOpen = false;
        window.Close();
    });

    [Fact]
    public void The_menus_of_the_skill_and_summon_pages() => StaThread.Run(() =>
    {
        foreach (var page in new FrameworkElement[] { new SkillNotifierSettingsView(new SkillNotifierSettings(), _ => { }, new FakeQuickslots()), new SummonSettingsView(new SummonSettings(), _ => { }) })
        {
            var window = In(page);
            Clicks.Toggle(window, () => Part<Button>(page, "MoreButton"), () => Part<Popup>(page, "MoreMenu").IsOpen);
            window.Close();
        }
    });

    [Fact]
    public void The_character_menu() => StaThread.Run(() =>
    {
        var window = new SettingsWindow([new SettingsPage("First", "page")]);
        window.SetCharacters(() => new CharacterMenu([("a", "Main")], "a", _ => { }, () => { }, () => { }, () => { }));
        Clicks.Toggle(window, () => (Button)window.FindName("CharacterMore"), () => ((Popup)window.FindName("CharacterMenuPopup")).IsOpen);
        window.Close();
    });

    [Fact]
    public void The_colour_picker() => StaThread.Run(() =>
    {
        var settings = new SkillNotifierSettings();
        var view = new ColorOptionsView(settings.AddSkill("One")!, settings);
        var more = ((Panel)view.Children[1]).Children.OfType<StackPanel>().SelectMany(p => p.Children.OfType<Button>()).Single(b => Equals(b.Content, "+"));
        var window = In(view);
        Clicks.Toggle(window, () => more);
        window.Close();
    });

    [Fact]
    public void The_menu_of_a_detected_name() => StaThread.Run(() =>
    {
        var section = new InMemorySettingsSection(CharacterDetectSettings.SectionKey);
        var settings = new CharacterDetectSettings();
        settings.Remember("Pebbleton", "c1");
        section.Set(settings);
        var view = new CharacterDetectSettingsView(section, () => [("c1", "Main")], () => { });
        view.NamesCard.IsExpanded = true;
        var window = In(view);
        window.Show();
        Clicks.Wait();
        Clicks.Toggle(window, () => (Button)((Border)((StackPanel)view.Tags.Children[0]).Children[0]).Child);
        window.Close();
    });

    [Fact]
    public void A_drop_down_box_of_the_theme() => StaThread.Run(() =>
    {
        var box = new ComboBox { Width = 120, ItemsSource = new[] { "One", "Two" } };
        var window = In(new Grid { Children = { box } });
        window.Resources.MergedDictionaries.Add(new ResourceDictionary { Source = new Uri("/MapleOverlay;component/Theme/Theme.xaml", UriKind.Relative) });
        if (Environment.GetEnvironmentVariable("MAPLEOVERLAY_LIVE_CLICKS") != "1")
        {
            return; // it is WPF's own, with nothing here to raise events for
        }
        window.Show();
        Clicks.Wait();
        foreach (var open in new[] { true, false, true, false })
        {
            WindowMouse.Click(box);
            Assert.Equal(open, box.IsDropDownOpen);
        }
        window.Close();
    });
}
