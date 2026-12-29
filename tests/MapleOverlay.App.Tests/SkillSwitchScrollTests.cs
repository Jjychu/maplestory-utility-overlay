using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using MapleOverlay.App.Alerts;
using MapleOverlay.App.Settings;
using MapleOverlay.Core;
using MapleOverlay.Core.Alerts;
using MapleOverlay.Features.SkillNotifier;
using MapleOverlay.TestSupport;

namespace MapleOverlay.App.Tests;

/// <summary>Going to another skill while scrolled down leaves the page where it is, without a jump up and back.</summary>
public class SkillSwitchScrollTests
{
    private sealed class Alerts : IAlertServices
    {
        private readonly FakeAlertServices _fake = new();
        public IBannerService Banner => _fake.Banner;
        public IFlashService Flash => _fake.Flash;
        public ISoundService Sound => _fake.Sound;
        public object? CreateSoundOptions(ISoundChoice choice, string name) => new SoundOptionsView(choice, Sound, name);
        public object? CreateColorOptions(IGlowColorChoice choice, IRecentColors recent, IReadOnlyList<string>? presets = null, IIconSource? icon = null) =>
            new ColorOptionsView(choice, recent, presets, icon);
        public object? CreateGlowPreview(IGlowPreviewChoice choice) => new GlowPreview(choice);
        public object? CreateScreenGlowOptions(IScreenGlowChoice choice, IRecentColors recent, IIconSource? icon = null) =>
            new ScreenGlowOptionsView(choice, recent, icon: icon);
    }

    [Theory]
    [InlineData("AlertsTab", true)]
    [InlineData("GlowTab", true)]
    [InlineData("BorderTab", true)]
    [InlineData("AlertsTab", false)]
    [InlineData("GlowTab", false)]
    public void The_page_does_not_move(string tab, bool sameKind) => StaThread.Run(() =>
    {
        var settings = new SkillNotifierSettings();
        var first = settings.AddSkill("One")!;
        first.Slot = new QuickslotSlot(0, 0);
        (first.Glow, first.BorderGlow) = (true, true);
        var second = settings.AddSkill("Two")!;
        second.Slot = new QuickslotSlot(0, 1);
        (second.Glow, second.BorderGlow) = (sameKind, sameKind); // with them off, its page is shorter
        var quickslots = new FakeQuickslots();
        quickslots.SetUp(8);
        var view = new SkillNotifierSettingsView(settings, _ => { }, quickslots, alerts: new Alerts());
        var window = new SettingsWindow([new SettingsPage("Skill Notifier", view)], new AppSettingsPages())
        {
            WindowStartupLocation = WindowStartupLocation.Manual, Left = -3000, Top = 0, Height = 420, ShowInTaskbar = false, ShowActivated = false,
        };
        window.Resources.MergedDictionaries.Add(new ResourceDictionary { Source = new Uri("/MapleOverlay;component/Theme/Theme.xaml", UriKind.Relative) });
        window.Show();
        void Idle() => view.Dispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);
        view.Select(first);
        Idle();
        ((RadioButton)LogicalTreeHelper.FindLogicalNode(view, tab)).IsChecked = true;
        Idle();
        var scroller = (ScrollViewer)window.FindName("PageScroller");
        scroller.ScrollToEnd();
        Idle();
        var at = scroller.VerticalOffset;
        Assert.True(at > 50, $"nothing to scroll: {at}");
        var seen = new List<double>();
        scroller.ScrollChanged += (_, e) => seen.Add(e.VerticalOffset);

        foreach (var skill in new[] { second, first, second })
        {
            view.Select(skill);
            Idle();
        }

        Assert.All(seen, offset => Assert.Equal(at, offset, 1.0));
        Assert.Equal(at, scroller.VerticalOffset, 1.0);
        window.Close();
    });
}
