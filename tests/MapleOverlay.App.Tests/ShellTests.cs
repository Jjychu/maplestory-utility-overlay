using System.Windows;
using System.Windows.Controls;
using MapleOverlay.App.Settings;
using MapleOverlay.App.Theme;
using MapleOverlay.App.Updates;
using MapleOverlay.App.Overlay;
using MapleOverlay.App.QuickMenu;
using MapleOverlay.TestSupport;

namespace MapleOverlay.App.Tests;

/// <summary>The settings window's shell: the sidebar, the Home rows and the folding General sections.</summary>
[Collection(AppThemeCollection.Name)]
public sealed class ShellTests
{
    [Fact]
    public void The_window_has_the_full_sidebar_and_no_switch_beside_page_titles() => StaThread.Run(() =>
    {
        var content = new StackPanel();
        content.Children.Add(SettingsUi.Title("Skill Notifier"));
        var skills = new SettingsPage("Skill Notifier", content) { Switch = new PageSwitch(() => true, _ => { }) };
        var window = new SettingsWindow([new SettingsPage("Home", "text"), skills], new AppSettingsPages());
        ((ListBox)window.FindName("PageList")).SelectedIndex = 1;
        Assert.Equal(200, ((ColumnDefinition)window.FindName("SidebarColumn")).Width.Value);
        Assert.IsType<TextBlock>(content.Children[0]);
        window.Close();
    });

    [Fact]
    public void Home_lists_its_seven_rows_and_the_active_alerts() => StaThread.Run(() =>
    {
        HomeState State() => new("Found", false, "Missing: Buff Bar", true, [], "15 columns", true, true, "On", "Ctrl + /", false);
        var actions = new HomeActions(() => { }, () => { }, () => { }, () => { }, () => { });

        Assert.Equal(8, new HomeView(State, actions).Children.Count);
    });

    [Fact]
    public void General_folds_every_section_but_appearance() => StaThread.Run(() =>
    {
        var appearance = new AppearanceSettingsView(new InMemorySettingsSection(AppearanceSettings.SectionKey));
        var view = new GeneralSettingsView(
            new OverlaySettingsView(new InMemorySettingsSection("overlay")),
            new MapleOverlay.App.Calibration.CalibrationPromptSettingsView(new InMemorySettingsSection(MapleOverlay.App.Calibration.RecalibrationPromptSettings.SectionKey)),
            new UpdatesSettingsView(new InMemorySettingsSection("updates"), ReleaseVersion.Parse("1.0.0")),
            new QuickMenuSettingsView(new InMemorySettingsSection(QuickMenuSettings.SectionKey), new Win32Elevation()),
            new Troubleshooting(() => false, _ => { }, () => { }, () => { }),
            appearance);

        var sections = view.Children.OfType<Expander>().ToList();
        Assert.Equal(["Appearance", "Overlay", "Quick Menu", "Calibration Prompt", "Updates", "Troubleshooting"], sections.Select(s => (string)s.Header));
        Assert.Equal(["Appearance"], sections.Where(s => s.IsExpanded).Select(s => (string)s.Header));
    });
}
