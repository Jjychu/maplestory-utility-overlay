using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Threading;
using MapleOverlay.App.Alerts;
using MapleOverlay.Core;
using MapleOverlay.Core.Alerts;
using MapleOverlay.Features.SkillNotifier;
using MapleOverlay.TestSupport;

namespace MapleOverlay.App.Tests;

/// <summary>Clicking quickly through the skills on the Skill notifier page used to pile up radio groups until it lagged, then overflowed.</summary>
public class SkillPageClickThroughTests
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
    }

    private static int Count(DependencyObject d)
    {
        var n = 1;
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(d); i++) n += Count(VisualTreeHelper.GetChild(d, i));
        return n;
    }

    private static IEnumerable<T> All<T>(DependencyObject d) where T : DependencyObject
    {
        if (d is T t) yield return t;
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(d); i++)
            foreach (var x in All<T>(VisualTreeHelper.GetChild(d, i))) yield return x;
    }

    [Fact]
    public void Clicking_through_many_skills_stays_quick_and_does_not_overflow()
    {
        StaThread.Run(() =>
        {
            var settings = new SkillNotifierSettings();
            for (var i = 0; i < 12; i++)
            {
                var s = settings.AddSkill("Skill" + i)!;
                s.Slot = new QuickslotSlot(i % 2, i / 2);

            }
            var bar = new FakeQuickslots();
            bar.SetUp(15);
            var view = new SkillNotifierSettingsView(settings, _ => { }, bar, alerts: new Alerts());
            var window = new Window { Content = view, Width = 900, Height = 900, Left = -3000, Top = 0, ShowInTaskbar = false };
            window.Show();
            var d = window.Dispatcher;
            d.Invoke(() => { }, DispatcherPriority.ApplicationIdle);
            var times = new List<double>();
            for (var n = 0; n < 300; n++)
            {
                var sw = Stopwatch.StartNew();
                var cells = All<Button>(view).Where(b => b.Tag is WatchedSkill).ToList();
                var cell = cells[n % cells.Count];
                cell.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
                d.Invoke(() => { }, DispatcherPriority.ApplicationIdle);
                times.Add(sw.Elapsed.TotalMilliseconds);
            }
            GC.Collect(); GC.WaitForPendingFinalizers(); GC.Collect();
            // Every click rebuilds the skill's detail; it must not get slower as earlier copies pile up.
            Assert.True(times.TakeLast(50).Average() < times.Skip(20).Take(50).Average() * 3 + 20, $"{times.Skip(20).Take(50).Average():0.0} ms then {times.TakeLast(50).Average():0.0} ms");
            window.Close();
        });
    }

    /// <summary>Switching a skill's alert tabs (and a burst's early warning / ready parts) must not move the page below.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Switching_alert_tabs_keeps_the_skill_page_one_height(bool burst)
    {
        StaThread.Run(() =>
        {
            var settings = new SkillNotifierSettings();
            var skill = burst ? settings.BurstReady : settings.AddSkill("Skill")!;
            skill.Slot = new QuickslotSlot(0, 0);
            var bar = new FakeQuickslots();
            bar.SetUp(15);
            var view = new SkillNotifierSettingsView(settings, _ => { }, bar, alerts: new Alerts());
            var window = new Window { Content = new ScrollViewer { Content = view }, Width = 810, Height = 700, Left = -3000, Top = 0, ShowInTaskbar = false };
            window.Show();
            var d = window.Dispatcher;
            d.Invoke(() => { }, DispatcherPriority.ApplicationIdle);
            All<Button>(view).First(b => b.Tag == skill).RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
            d.Invoke(() => { }, DispatcherPriority.ApplicationIdle);

            var heights = new List<string>();
            foreach (var tab in All<RadioButton>(view).Where(r => r.GroupName.StartsWith("skill-alert")).ToList())
            {
                tab.IsChecked = true;
                d.Invoke(() => { }, DispatcherPriority.ApplicationIdle);
                heights.Add($"{tab.Tag}={((FrameworkElement)view.FindName("DetailHost")).ActualHeight:0}");
                foreach (var part in All<RadioButton>(view).Where(r => r.IsVisible && r.GroupName.Contains("-sub")).ToList())
                {
                    part.IsChecked = true;
                    d.Invoke(() => { }, DispatcherPriority.ApplicationIdle);
                    heights.Add($"{tab.Tag}/{part.Tag}={((FrameworkElement)view.FindName("DetailHost")).ActualHeight:0}");
                }
            }
            Assert.True(heights.Select(h => h.Split('=')[1]).Distinct().Count() == 1, string.Join(", ", heights));
            window.Close();
        });
    }
}
