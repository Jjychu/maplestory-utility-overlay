using System.Windows;
using System.Windows.Controls;
using MapleOverlay.App.Settings;
using MapleOverlay.App.Theme;
using MapleOverlay.App.Updates;
using MapleOverlay.App.Overlay;
using MapleOverlay.App.QuickMenu;
using MapleOverlay.TestSupport;

namespace MapleOverlay.App.Tests;

/// <summary>The Compact style's shell: the icon rail, plain Home rows and folding General sections.</summary>
[Collection(AppThemeCollection.Name)]
public sealed class CompactShellTests
{
    private static SettingsWindow Window(params SettingsPage[] pages) => new(pages, new AppSettingsPages());

    private static void WithCompact(Action action) => StaThread.Run(() =>
    {
        try
        {
            _ = Application.Current;
            AppTheme.Apply(ThemeKind.Dark, AccentColor.Default, StyleKind.Compact);
            action();
        }
        finally
        {
            AppTheme.Apply(ThemeKind.Dark, AccentColor.Default);
        }
    });

    [Fact]
    public void The_normal_style_has_no_rail() => StaThread.Run(() =>
    {
        var window = Window(new SettingsPage("Home", "text"));
        Assert.Equal(Visibility.Collapsed, ((UIElement)window.FindName("RailHeader")).Visibility);
        Assert.Equal(200, ((ColumnDefinition)window.FindName("SidebarColumn")).Width.Value);
        window.Close();
    });

    [Fact]
    public void Compact_starts_with_a_narrow_icon_rail_and_a_click_expands_it_and_back() => WithCompact(() =>
    {
        var window = Window(new SettingsPage("Home", "text"), new SettingsPage("General", "text"));
        var column = (ColumnDefinition)window.FindName("SidebarColumn");
        var list = (ListBox)window.FindName("PageList");
        var toggle = (Button)window.FindName("RailToggle");

        Assert.Equal(Visibility.Visible, ((UIElement)window.FindName("RailHeader")).Visibility);
        Assert.True(column.Width.Value < 80);
        Assert.False(window.RailExpanded);

        toggle.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Assert.Equal(200, column.Width.Value);
        Assert.True(window.RailExpanded);

        toggle.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Assert.True(column.Width.Value < 80);
        Assert.False(window.RailExpanded);
        Assert.Equal(0, list.SelectedIndex);
        window.Close();
    });

    [Fact]
    public void Compact_keeps_the_characters_in_the_rail_as_a_letter_button_until_it_is_expanded() => WithCompact(() =>
    {
        var window = Window(new SettingsPage("Home", "text"));
        window.SetCharacters(() => new MapleOverlay.App.Tray.CharacterMenu([("a", "Khali"), ("b", "Mage")], "a", _ => { }, () => { }, () => { }, () => { }));
        var badge = (Button)window.FindName("CharacterBadge");
        var row = (UIElement)window.FindName("CharacterRow");

        Assert.Equal(Visibility.Visible, badge.Visibility);
        Assert.Equal("K", badge.Content);
        Assert.Equal(Visibility.Collapsed, row.Visibility);

        ((Button)window.FindName("RailToggle")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Assert.Equal(Visibility.Collapsed, badge.Visibility);
        Assert.Equal(Visibility.Visible, row.Visibility);
        window.Close();
    });

    [Fact]
    public void Every_page_has_an_icon_and_unknown_ones_fall_back_to_a_letter()
    {
        foreach (var title in new[] { "Home", "Detection", "Skill Notifier", "Summon Notifier", "Fatal Tracker", "Boss Bind", "General", "Banners", "Boss fights" })
        {
            Assert.True(PageIcons.IsGlyph(title), title);
        }
        Assert.Equal("X", PageIcons.For("xylophone"));
    }

    [Fact]
    public void Compact_home_has_the_same_rows_as_the_normal_one() => StaThread.Run(() =>
    {
        HomeState State() => new("Found", false, "Missing: Buff bar", true, [], "15 columns", true, true, "On", "Ctrl + /", false);
        var actions = new HomeActions(() => { }, () => { }, () => { }, () => { }, () => { });

        var normal = new HomeView(State, actions);
        var compact = new HomeView(State, actions, compact: true);

        Assert.Equal(7, normal.Children.Count);
        Assert.Equal(normal.Children.Count, compact.Children.Count);
    });

    [Fact]
    public void Compact_general_folds_every_section_but_appearance() => StaThread.Run(() =>
    {
        var appearance = new AppearanceSettingsView(new InMemorySettingsSection(AppearanceSettings.SectionKey));
        var view = new GeneralSettingsView(
            new OverlaySettingsView(new InMemorySettingsSection("overlay")),
            new MapleOverlay.App.Calibration.CalibrationPromptSettingsView(new InMemorySettingsSection(MapleOverlay.App.Calibration.RecalibrationPromptSettings.SectionKey)),
            new UpdatesSettingsView(new InMemorySettingsSection("updates"), ReleaseVersion.Parse("1.0.0")),
            new QuickMenuSettingsView(new InMemorySettingsSection(QuickMenuSettings.SectionKey), new Win32Elevation()),
            new Troubleshooting(() => false, _ => { }, () => { }, () => { }),
            appearance, compact: true);

        var sections = view.Children.OfType<Expander>().ToList();
        Assert.Equal(["Appearance", "Overlay", "Quick Menu", "Calibration Prompt", "Updates", "Troubleshooting"], sections.Select(s => (string)s.Header));
        Assert.Equal(["Appearance"], sections.Where(s => s.IsExpanded).Select(s => (string)s.Header));
    });

    private static SettingsPage TitledPage(string title, PageSwitch? pageSwitch)
    {
        var content = new StackPanel();
        content.Children.Add(SettingsUi.Title(title));
        return new SettingsPage(title, content) { Switch = pageSwitch };
    }

    [Fact]
    public void Compact_puts_a_checkbox_right_after_the_title_of_a_page_with_a_switch() => WithCompact(() =>
    {
        var on = true;
        var home = TitledPage("Home", null);
        var skills = TitledPage("Skill Notifier", new PageSwitch(() => on, v => on = v));
        var window = Window(home, skills);
        var list = (ListBox)window.FindName("PageList");
        list.SelectedIndex = 0;
        Assert.IsType<TextBlock>(((StackPanel)home.Content).Children[0]);
        list.SelectedIndex = 1;
        list.SelectedIndex = 0;
        list.SelectedIndex = 1; // once only
        var row = Assert.IsType<StackPanel>(((StackPanel)skills.Content).Children[0]);
        Assert.IsType<TextBlock>(row.Children[0]);
        var box = Assert.IsType<CheckBox>(row.Children[1]);
        Assert.True(box.IsChecked);
        box.IsChecked = false;
        Assert.False(on);
        window.Close();
    });

    [Fact]
    public void Normal_adds_no_page_checkbox() => StaThread.Run(() =>
    {
        var skills = TitledPage("Skill Notifier", new PageSwitch(() => true, _ => { }));
        var window = Window(TitledPage("Home", null), skills);
        ((ListBox)window.FindName("PageList")).SelectedIndex = 1;
        Assert.IsType<TextBlock>(((StackPanel)skills.Content).Children[0]);
        window.Close();
    });
}
