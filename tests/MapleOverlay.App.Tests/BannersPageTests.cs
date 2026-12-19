using System.Windows;
using System.Windows.Controls;
using MapleOverlay.App.Alerts;
using MapleOverlay.App.Settings;
using MapleOverlay.Core;
using MapleOverlay.Core.Alerts;
using MapleOverlay.Features.SkillNotifier;
using MapleOverlay.TestSupport;

namespace MapleOverlay.App.Tests;

/// <summary>The banner settings have their own page under App, and a skill's "Banner defaults" opens it.</summary>
public class BannersPageTests
{
    [Fact]
    public void Banners_page_shows_the_banner_card_with_its_buttons()
    {
        StaThread.Run(() =>
        {
            var settings = new InMemorySettingsSection(AlertSettings.SectionKey);
            var card = new BannerSettingsCard(settings, new FakeAlertServices(), () => { });
            var page = new BannersSettingsView(card);

            Assert.Equal(0, page.Shown);
            Assert.Same(card, ((ContentControl)((Grid)page.Children[2]).Children[1]).Content);
            Assert.True(card.IsExpanded);
            Assert.NotNull(card.Reset);
            Assert.NotNull(card.Test);
        });
    }

    [Fact]
    public void Banner_defaults_button_asks_the_app_for_the_banners_page()
    {
        StaThread.Run(() =>
        {
            var settings = new SkillNotifierSettings();
            settings.AddSkill("W");
            var actions = new RecordingActions();
            var view = new SkillNotifierSettingsView(settings, _ => { }, actions: actions);
            view.Select(settings.Skills[0]);
            view.Measure(new Size(700, double.PositiveInfinity));
            view.Arrange(new Rect(0, 0, 700, 800));
            view.UpdateLayout();

            var button = (Button)LogicalTreeHelper.FindLogicalNode(view, "BannerDefaultsButton");
            button.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));

            Assert.Equal([AppPages.Banners], actions.Opened);
        });
    }

    private sealed class RecordingActions : IAppActions
    {
        public List<string> Opened { get; } = [];

        public void EditLayout()
        {
        }

        public void Calibrate()
        {
        }

        public void OpenSettingsPage(string title) => Opened.Add(title);
    }
}
