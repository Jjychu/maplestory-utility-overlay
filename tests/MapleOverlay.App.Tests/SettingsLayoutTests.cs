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
using MapleOverlay.Core;
using MapleOverlay.Core.Alerts;
using MapleOverlay.Features.DamageGraph;
using MapleOverlay.Features.Fatal;
using MapleOverlay.Features.SkillNotifier;
using MapleOverlay.Features.Summons;
using MapleOverlay.TestSupport;

namespace MapleOverlay.App.Tests;

/// <summary>No settings page may be cut off at the settings window's minimum width.</summary>
public class SettingsLayoutTests
{
    /// <summary>The page area at the window's MinWidth of 720 (less borders, margins, sidebar and scroll bar), rounded down.</summary>
    private const double NarrowestPage = 450;

    [Fact]
    public void Home_page_fits_the_narrowest_window()
    {
        StaThread.Run(() => AssertFits(new HomeView(
            () => new HomeState(
                "Found, 1920×1080", false, "Missing: Buff Bar, Fatal icon", true,
                [new CalibrationItem("Buff Bar", false, false), new CalibrationItem("Buff Favorites", false, true)],
                "Default ratio, right aligned, 15 columns", true, true, "Paused: the game is not calibrated", "Ctrl + /", false),
            new HomeActions(() => { }, () => { }, () => { }, () => { }, () => { }))));
    }

    [Fact]
    public void Home_lists_what_is_on_names_what_is_not_set_up_and_opens_the_page_of_a_row()
    {
        StaThread.Run(() =>
        {
            var opened = new List<string>();
            var state = new HomeState("Found", false, "Ready", false, [], "15 columns", true, true, "On", "Ctrl + /", false)
            {
                Alerts =
                [
                    new AlertGroup("Skill Notifier",
                    [
                        new ActiveAlert("A skill with a rather long name that the player typed in", AlertKinds.Banner | AlertKinds.Sound | AlertKinds.Glow | AlertKinds.ScreenGlow, "boss fights, glow on skips"),
                        new ActiveAlert("Unset", AlertKinds.Sound, Ready: false),
                    ]),
                ],
            };
            var view = new HomeView(() => state, new HomeActions(() => { }, () => { }, () => { }, () => { }, () => { }) { OpenPage = opened.Add });
            AssertFits(view);

            var list = (StackPanel)view.Children[^1];
            var row = Assert.Single(list.Children.OfType<Border>());
            ((Button)row.Child).RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
            Assert.Equal(["Skill Notifier"], opened);
            Assert.Contains(list.Children.OfType<TextBlock>(), t => t.Text.Contains("Unset (Skill Notifier)"));
        });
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
                new QuickMenuSettingsView(new InMemorySettingsSection(QuickMenuSettings.SectionKey), new Win32Elevation()),
                new Troubleshooting(() => false, _ => { }, () => { }, () => { })));
        });
    }

    [Fact]
    public void Boss_fights_page_fits_the_narrowest_window()
    {
        StaThread.Run(() => AssertFits(new BossFightsPageView(
            new BossFightSettingsView(new InMemorySettingsSection(BossFightSettings.SectionKey)))));
    }

    [Fact]
    public void Damage_graph_page_fits_the_narrowest_window_and_shows_the_last_fight()
    {
        StaThread.Run(() =>
        {
            var store = new OneFight();
            var view = new DamageGraphSettingsView(new DamageGraphModule(store, () => throw new InvalidOperationException()));
            Assert.Equal("No fight saved yet.", view.LastFightText);
            AssertFits(view);

            store.Fight = new SavedFight
            {
                Kind = FightKind.Boss, StartedUtc = DateTimeOffset.UnixEpoch, Seconds = 3725,
                Damage = [new DamageReading(1, 2_205_460_638_112_000)], BossHp = [new HpReading(0, 100), new HpReading(3725, 0.1)],
            };
            view = new DamageGraphSettingsView(new DamageGraphModule(store, () => throw new InvalidOperationException()));
            Assert.Equal(store.Fight.Describe(), view.LastFightText);
            AssertFits(view);
        });
    }

    private sealed class OneFight : IFightStore
    {
        public SavedFight? Fight { get; set; }

        public string Folder => "";

        public void Save(SavedFight fight) => throw new NotSupportedException();

        public IReadOnlyList<string> List() => [];

        public SavedFight? Load(string name) => null;

        public SavedFight? LoadLast() => Fight;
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
            settings.Skills[0].BorderGlow = true;
            settings.Skills[0].BorderInBurst = true;
            settings.Skills[0].BorderInMiniBurst = true;
            var view = new SkillNotifierSettingsView(settings, _ => { }, alerts: new CardAlerts());
            view.Measure(new Size(NarrowestPage, double.PositiveInfinity));
            view.Arrange(new Rect(view.DesiredSize));
            view.UpdateLayout();
            foreach (var tab in new[] { "Alerts", "Glow", "Border" })
            {
                ((RadioButton)Find(view, tab + "Tab")).IsChecked = true;
                Assert.True(AssertFits(view) > 20);
            }
        });
    }

    [Fact]
    public void Burst_and_mini_burst_can_be_removed_like_a_skill_which_lets_go_of_their_slot()
    {
        StaThread.Run(() =>
        {
            var settings = new SkillNotifierSettings();
            var entry = settings.BurstReady;
            entry.Slot = new MapleOverlay.Core.QuickslotSlot(0, 5);
            entry.Enabled = true;
            var view = new SkillNotifierSettingsView(settings, _ => { }, alerts: new CardAlerts());
            view.Measure(new Size(NarrowestPage, double.PositiveInfinity));
            view.Arrange(new Rect(view.DesiredSize));
            view.Select(entry);
            view.UpdateLayout();

            var remove = (Button)Find(view, "RemoveButton");
            Assert.Equal(Visibility.Visible, remove.Visibility);
            remove.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));

            Assert.Null(entry.Slot);
            Assert.False(entry.Enabled);
            Assert.Contains(settings.ReadyChecks, c => c == entry); // still there, to pick again
        });
    }

    [Fact]
    public void Early_warning_rows_show_for_burst_and_mini_burst_only_and_fit()
    {
        StaThread.Run(() =>
        {
            var settings = new SkillNotifierSettings();
            settings.AddSkill("W");
            var view = new SkillNotifierSettingsView(settings, _ => { }, alerts: new CardAlerts());
            view.Measure(new Size(NarrowestPage, double.PositiveInfinity));
            view.Arrange(new Rect(view.DesiredSize));
            view.UpdateLayout();
            var rows = new[] { "CountdownRow", "SoundLeadRow", "GlowLeadRow" };
            var tabs = new[] { "Alerts", "Glow", "Border" };

            view.Select(settings.Skills[0]);
            view.UpdateLayout();
            Assert.All(rows, name => Assert.Equal(Visibility.Collapsed, Find(view, name).Visibility));

            foreach (var entry in settings.ReadyChecks)
            {
                view.Select(entry);
                view.Measure(new Size(NarrowestPage, double.PositiveInfinity));
                view.Arrange(new Rect(0, 0, NarrowestPage, view.DesiredSize.Height));
                view.UpdateLayout();
                // The glow tabs open on Ready, so their early-warning rows show once Early warning is picked.
                Assert.All(new[] { "CountdownRow", "SoundLeadRow", "TickRow" }, name => Assert.Equal(Visibility.Visible, Find(view, name).Visibility));
                Assert.Equal(Visibility.Collapsed, Find(view, "GlowLeadRow").Visibility);
                foreach (var tabs2 in new[] { "GlowSubTabs" })
                {
                    ((RadioButton)((Panel)Find(view, tabs2)).Children[0]).IsChecked = true;
                }
                view.UpdateLayout();
                Assert.All(rows, name => Assert.Equal(Visibility.Visible, Find(view, name).Visibility));
                foreach (var tab in tabs)
                {
                    ((RadioButton)Find(view, tab + "Tab")).IsChecked = true;
                    Assert.True(AssertFits(view) > 20);
                }
            }
        });
    }

    private static FrameworkElement Find(DependencyObject root, string name)
    {
        var pending = new Stack<DependencyObject>([root]);
        while (pending.Count > 0)
        {
            var next = pending.Pop();
            if (next is FrameworkElement element && element.Name == name)
            {
                return element;
            }
            for (var i = 0; i < VisualTreeHelper.GetChildrenCount(next); i++)
            {
                pending.Push(VisualTreeHelper.GetChild(next, i));
            }
        }
        throw new InvalidOperationException($"No element called {name}.");
    }

    [Fact]
    public void Summon_timers_page_fits_the_narrowest_window()
    {
        StaThread.Run(() =>
        {
            var settings = new SummonSettings();
            settings.AddClassSummon("A summon with a rather long name as typed");
            settings.Summons[0].Slot = new MapleOverlay.Core.QuickslotSlot(0, 3);
            settings.Summons[0].Glow = true;
            settings.Summons[0].PlaySound = true;
            settings.Summons[0].BorderGlow = true;
            var view = new SummonSettingsView(settings, _ => { }, alerts: new CardAlerts());
            foreach (var tab in new[] { "Alerts", "Glow", "Border" })
            {
                view.Measure(new Size(NarrowestPage, double.PositiveInfinity));
                view.Arrange(new Rect(view.DesiredSize));
                view.UpdateLayout();
                ((RadioButton)Find(view, tab + "Tab")).IsChecked = true;
                Assert.True(AssertFits(view) > 20);
            }
        });
    }

    [Fact]
    public void Summon_notifier_keeps_its_height_across_tabs_while_its_buttons_follow_the_open_one()
    {
        StaThread.Run(() =>
        {
            var settings = new SummonSettings();
            settings.Summons[0].Slot = new MapleOverlay.Core.QuickslotSlot(0, 3);
            settings.Summons[0].Glow = true;
            var view = new SummonSettingsView(settings, _ => { }, alerts: new CardAlerts());
            double Lay()
            {
                view.Measure(new Size(NarrowestPage, double.PositiveInfinity));
                view.Arrange(new Rect(view.DesiredSize));
                view.UpdateLayout();
                return view.DesiredSize.Height;
            }
            Lay();
            view.Dispatcher.Invoke(() => { }, System.Windows.Threading.DispatcherPriority.ContextIdle); // the height is taken once laid out
            var seen = new List<(double Page, double Buttons)>();
            foreach (var tab in new[] { "Alerts", "Glow", "Border" })
            {
                ((RadioButton)Find(view, tab + "Tab")).IsChecked = true;
                var page = Lay();
                seen.Add((page, ((Button)Find(view, "UndoSummonButton")).TranslatePoint(new Point(), view).Y));
            }
            Assert.Single(seen.Select(s => Math.Round(s.Page)).Distinct());
            Assert.True(seen.Select(s => Math.Round(s.Buttons)).Distinct().Count() > 1);
        });
    }

    [Fact]
    public void Summon_notifier_add_button_says_buffs_work_too()
    {
        StaThread.Run(() =>
        {
            var view = new SummonSettingsView(new SummonSettings(), _ => { }, alerts: new CardAlerts());
            view.Measure(new Size(NarrowestPage, double.PositiveInfinity));
            view.Arrange(new Rect(view.DesiredSize));
            view.UpdateLayout();
            Assert.Contains("any other buff", (string)((Button)Find(view, "AddButton")).ToolTip);
        });
    }

    private static bool NotCollapsed(DependencyObject element)
    {
        for (var e = element; e is not null; e = System.Windows.Media.VisualTreeHelper.GetParent(e))
        {
            if (e is UIElement { Visibility: Visibility.Collapsed })
            {
                return false;
            }
        }
        return true;
    }

    [Fact]
    public void Glow_choices_stay_on_one_line_at_the_smallest_window()
    {
        StaThread.Run(() =>
        {
            const double smallest = 620; // the page area at the window's MinWidth of 880
            var settings = new SummonSettings();
            settings.Summons[0].Slot = new MapleOverlay.Core.QuickslotSlot(0, 3);
            settings.Summons[0].Glow = true;
            var view = new SummonSettingsView(settings, _ => { }, alerts: new CardAlerts());
            view.Measure(new Size(smallest, double.PositiveInfinity));
            view.Arrange(new Rect(0, 0, smallest, view.DesiredSize.Height));
            view.UpdateLayout();
            ((RadioButton)Find(view, "GlowTab")).IsChecked = true;
            view.Measure(new Size(smallest, double.PositiveInfinity));
            view.Arrange(new Rect(0, 0, smallest, view.DesiredSize.Height));
            view.UpdateLayout();

            foreach (var pair in new[] { ("Each Warning", "Off CD") })
            {
                var first = Descendants(view).OfType<RadioButton>().Single(b => Equals(b.Content, pair.Item1) && NotCollapsed(b));
                var second = Descendants(view).OfType<RadioButton>().Single(b => Equals(b.Content, pair.Item2) && NotCollapsed(b));
                var (y1, y2) = (first.TranslatePoint(new Point(), view).Y, second.TranslatePoint(new Point(), view).Y);
                Assert.True(Math.Abs(y1 - y2) < 1, $"{pair.Item1} and {pair.Item2} are on different lines");
            }
        });
    }

    [Fact]
    public void Defaults_cards_keep_their_choices_on_one_line_at_the_smallest_window()
    {
        StaThread.Run(() =>
        {
            const double smallest = 620; // the page area at the window's MinWidth of 880
            var settings = new SkillNotifierSettings();
            settings.AddSkill("W");
            var view = new SkillNotifierSettingsView(settings, _ => { }, alerts: new CardAlerts());
            view.Measure(new Size(smallest, double.PositiveInfinity));
            view.Arrange(new Rect(0, 0, smallest, view.DesiredSize.Height));
            view.UpdateLayout();
            ((Button)view.FindName("DefaultsButton")).RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
            for (var i = 0; i < 2; i++)
            {
                Expand(view);
                view.Measure(new Size(smallest, double.PositiveInfinity));
                view.Arrange(new Rect(0, 0, smallest, view.DesiredSize.Height));
                view.UpdateLayout();
            }

            var every = Descendants(view).OfType<RadioButton>().Where(b => Equals(b.Content, "Every Time")).ToList();
            Assert.True(every.Count >= 1);
            foreach (var first in every)
            {
                var second = Descendants(view).OfType<RadioButton>()
                    .First(b => Equals(b.Content, "Skips Only") && ReferenceEquals(VisualTreeHelper.GetParent(VisualTreeHelper.GetParent(b)), VisualTreeHelper.GetParent(VisualTreeHelper.GetParent(first))));
                Assert.True(Math.Abs(first.TranslatePoint(new Point(), view).Y - second.TranslatePoint(new Point(), view).Y) < 1);
            }
        });
    }

    private static IEnumerable<DependencyObject> Descendants(DependencyObject root)
    {
        var pending = new Stack<DependencyObject>([root]);
        while (pending.Count > 0)
        {
            var next = pending.Pop();
            yield return next;
            for (var i = 0; i < VisualTreeHelper.GetChildrenCount(next); i++)
            {
                pending.Push(VisualTreeHelper.GetChild(next, i));
            }
        }
    }

    /// <summary>The fake alerts with the App's real sound and colour controls, so those are measured too.</summary>
    private sealed class CardAlerts : IAlertServices
    {
        private readonly FakeAlertServices _fake = new();

        public IBannerService Banner => _fake.Banner;

        public IFlashService Flash => _fake.Flash;

        public ISoundService Sound => _fake.Sound;

        public object? CreateSoundOptions(ISoundChoice choice, string name) => new SoundOptionsView(choice, Sound, name);

        public object? CreateColorOptions(IGlowColorChoice choice, IRecentColors recent, IReadOnlyList<string>? presets = null, IIconSource? icon = null) =>
            new ColorOptionsView(choice, recent, presets, icon);
    }

    /// <summary>Lays the page out at the narrowest width and checks every control ends inside it. Returns how many were checked.</summary>
    private static int AssertFits(FrameworkElement page)
    {
        page.Measure(new Size(NarrowestPage, double.PositiveInfinity));
        page.Arrange(new Rect(0, 0, NarrowestPage, page.DesiredSize.Height));
        page.UpdateLayout();
        Expand(page);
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
            if (next is TextBoxBase or ComboBox or Border { ClipToBounds: true }) // a clipped preview draws past its box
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

    // Closed cards build nothing, so open them all to check what's inside.
    private static void Expand(DependencyObject root)
    {
        if (root is Expander expander)
        {
            expander.IsExpanded = true;
            expander.UpdateLayout();
        }
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
        {
            Expand(VisualTreeHelper.GetChild(root, i));
        }
    }

    private static string Describe(FrameworkElement element) => element switch
    {
        TextBlock text => $"Text '{text.Text}'",
        ContentControl { Content: string content } => $"{element.GetType().Name} '{content}'",
        _ => element.GetType().Name,
    };
}
