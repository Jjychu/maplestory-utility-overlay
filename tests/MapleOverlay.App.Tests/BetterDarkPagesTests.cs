using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using MapleOverlay.App.Settings;
using MapleOverlay.App.Theme;

namespace MapleOverlay.App.Tests;

/// <summary>What Better dark changes on the pages themselves (the other looks are tested as they were).</summary>
[Collection(AppThemeCollection.Name)]
public sealed class BetterDarkPagesTests
{
    private static void Pump(Dispatcher dispatcher) => dispatcher.Invoke(() => { }, DispatcherPriority.ContextIdle);

    [Fact]
    public void A_slider_row_shows_a_value_box_when_compact_and_the_slider_when_roomy() => StaThread.Run(() =>
    {
        try
        {
            AppTheme.Apply(ThemeKind.BetterDark, AccentColor.Default);
            var readout = new TextBlock { Text = "170%" };
            DockPanel.SetDock(readout, Dock.Right);
            var slider = new Slider { Minimum = 25, Maximum = 300, Value = 170 };
            SliderBoxes.SetWatched(slider, true);
            var row = new DockPanel { Children = { readout, slider } };
            var window = new Window { Content = row, Width = 300, Height = 100 };
            SettingsLayout.SetIsRoomy(window, false);
            window.Show();
            Pump(window.Dispatcher);

            Assert.Equal(Visibility.Collapsed, slider.Visibility);
            Assert.Equal(Visibility.Collapsed, readout.Visibility);
            var box = Assert.Single(row.Children.OfType<Border>());
            Assert.Equal("170%", Assert.IsType<TextBlock>(box.Child).Text);

            SettingsLayout.SetIsRoomy(window, true);
            Pump(window.Dispatcher);
            Assert.Equal(Visibility.Visible, slider.Visibility);
            Assert.Equal(Visibility.Visible, readout.Visibility);
            Assert.Equal(Visibility.Collapsed, box.Visibility);

            SettingsLayout.SetIsRoomy(window, false);
            Pump(window.Dispatcher);
            Assert.Equal(Visibility.Collapsed, slider.Visibility);
            Assert.Equal(Visibility.Visible, box.Visibility);
            window.Close();
        }
        finally
        {
            AppTheme.Apply(ThemeKind.Dark, AccentColor.Default);
        }
    });

    [Fact]
    public void Other_looks_keep_every_slider() => StaThread.Run(() =>
    {
        AppTheme.Apply(ThemeKind.Dark, AccentColor.Default);
        var readout = new TextBlock { Text = "1" };
        DockPanel.SetDock(readout, Dock.Right);
        var slider = new Slider();
        SliderBoxes.SetWatched(slider, true);
        var row = new DockPanel { Children = { readout, slider } };
        var window = new Window { Content = row, Width = 300, Height = 100 };
        window.Show();
        Pump(window.Dispatcher);
        Assert.Equal(Visibility.Visible, slider.Visibility);
        Assert.Empty(row.Children.OfType<Border>());
        window.Close();
    });

    [Fact]
    public void Home_shows_a_next_step_card_and_grouped_overlay_controls_in_better_dark_only() => StaThread.Run(() =>
    {
        HomeView Make() => new(
            () => new HomeState("Found, 1280×720", false, "2 missing", true, [new CalibrationItem("Buff bar", false, false)],
                "Left aligned, 15 columns", true, true, "On", "Pause"),
            new HomeActions(() => { }, () => { }, () => { }, () => { }));
        static IEnumerable<string> Texts(DependencyObject root)
        {
            foreach (var child in LogicalTreeHelper.GetChildren(root).OfType<DependencyObject>())
            {
                if (child is TextBlock t)
                {
                    yield return t.Text;
                }
                else if (child is ContentControl { Content: string s })
                {
                    yield return s;
                }
                foreach (var inner in Texts(child))
                {
                    yield return inner;
                }
            }
        }
        try
        {
            AppTheme.Apply(ThemeKind.BetterDark, AccentColor.Default);
            var better = Texts(Make()).ToList();
            Assert.Contains("NEXT STEP", better);
            Assert.Contains("Overlay controls", better);
            Assert.Contains("Calibrate", better);
            Assert.Contains("Realign quickslot bar", better);
            Assert.Contains("Change key", better);

            AppTheme.Apply(ThemeKind.Dark, AccentColor.Default);
            var dark = Texts(Make()).ToList();
            Assert.DoesNotContain("NEXT STEP", dark);
            Assert.Contains("Quickslot Bar", dark);
        }
        finally
        {
            AppTheme.Apply(ThemeKind.Dark, AccentColor.Default);
        }
    });

    [Fact]
    public void Only_home_has_the_workspace_heading_and_other_looks_do_not_see_it() 
    {
        var home = new SettingsPage("Home", "x") { WorkspaceHeading = "Workspace" };
        var other = new SettingsPage("Detection", "x");
        Assert.Equal("Workspace", home.ThemedGroup);
        Assert.Null(home.Group);
        Assert.Null(other.ThemedGroup);
        Assert.Equal("Features", (other with { Group = "Features" }).ThemedGroup);
    }
}
