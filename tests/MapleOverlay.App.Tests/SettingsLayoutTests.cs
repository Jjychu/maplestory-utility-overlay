using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using MapleOverlay.App.Alerts;
using MapleOverlay.App.Calibration;
using MapleOverlay.App.Overlay;
using MapleOverlay.App.QuickMenu;
using MapleOverlay.App.Settings;
using MapleOverlay.App.Updates;
using MapleOverlay.Features.Fatal;
using MapleOverlay.Features.SkillNotifier;
using MapleOverlay.TestSupport;

namespace MapleOverlay.App.Tests;

/// <summary>No settings page may be cut off at the settings window's minimum width.</summary>
public class SettingsLayoutTests
{
    /// <summary>The page area at the window's MinWidth of 640 (less borders, margins, page list and scroll bar), rounded down.</summary>
    private const double NarrowestPage = 390;

    [Fact]
    public void Alerts_page_fits_the_narrowest_window()
    {
        StaThread.Run(() => AssertFits(new AlertsSettingsView(new InMemorySettingsSection("alerts"), new FakeAlertServices())));
    }

    [Fact]
    public void General_page_fits_the_narrowest_window()
    {
        StaThread.Run(() =>
        {
            var prompt = new InMemorySettingsSection(RecalibrationPromptSettings.SectionKey);
            prompt.Set(new RecalibrationPromptSettings { SilencedSizes = ["1024x768", "800x600", "1366x768", "1920x1080", "2560x1440"] });
            AssertFits(new GeneralSettingsView(
                new OverlaySettingsView(new InMemorySettingsSection("overlay")),
                new CalibrationPromptSettingsView(prompt),
                new UpdatesSettingsView(new InMemorySettingsSection("updates"), ReleaseVersion.Parse("1.0.0")),
                new QuickMenuSettingsView(new InMemorySettingsSection(QuickMenuSettings.SectionKey), new Win32Elevation())));
        });
    }

    [Fact]
    public void Fatal_page_fits_the_narrowest_window()
    {
        StaThread.Run(() =>
        {
            var settings = new FatalSettings();
            settings.AddLeadAlert(5);
            AssertFits(new FatalSettingsView { DataContext = settings });
        });
    }

    [Fact]
    public void Skill_notifier_page_fits_the_narrowest_window()
    {
        StaThread.Run(() =>
        {
            var settings = new SkillNotifierSettings();
            settings.AddSkill("A skill with a rather long name that the player typed in");
            var view = new SkillNotifierSettingsView(settings, _ => { });
            Assert.True(AssertFits(view) > 30);
        });
    }

    /// <summary>Lays the page out at the narrowest width and checks every control ends inside it. Returns how many were checked.</summary>
    private static int AssertFits(FrameworkElement page)
    {
        page.Measure(new Size(NarrowestPage, double.PositiveInfinity));
        page.Arrange(new Rect(0, 0, NarrowestPage, page.DesiredSize.Height));
        page.UpdateLayout();

        var checkedCount = 0;
        var pending = new Stack<DependencyObject>([page]);
        while (pending.Count > 0)
        {
            var next = pending.Pop();
            if (next is FrameworkElement { IsVisible: var _, Visibility: Visibility.Visible } element
                && element is Control or TextBlock && element != page)
            {
                var bounds = element.TransformToAncestor(page).TransformBounds(new Rect(element.RenderSize));
                Assert.True(bounds.Right <= NarrowestPage + 0.5, $"{Describe(element)} ends at {bounds.Right:0} of {NarrowestPage}");
                checkedCount++;
            }
            if (next is TextBoxBase or ComboBox or Slider)
            {
                continue; // their insides scroll or overlap by design
            }
            for (var i = 0; i < VisualTreeHelper.GetChildrenCount(next); i++)
            {
                pending.Push(VisualTreeHelper.GetChild(next, i));
            }
        }
        return checkedCount;
    }

    private static string Describe(FrameworkElement element) => element switch
    {
        TextBlock text => $"Text '{text.Text}'",
        ContentControl { Content: string content } => $"{element.GetType().Name} '{content}'",
        _ => element.GetType().Name,
    };
}
