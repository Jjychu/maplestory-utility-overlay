using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using MapleOverlay.App.Alerts;
using MapleOverlay.Core;
using MapleOverlay.Core.Alerts;
using MapleOverlay.Features.Common;
using MapleOverlay.Features.Summons;
using MapleOverlay.TestSupport;
using static MapleOverlay.App.Tests.SkillSelectionTests;
using Path = System.IO.Path;

namespace MapleOverlay.App.Tests;

/// <summary>Several summons picked on the Summon Notifier page and changed together, with the App's real controls.</summary>
public class SummonSelectionTests
{
    private sealed record Setup(Window Window, SummonSettingsView View, SummonSettings Settings, SkillSelectionTests.Actions Actions)
    {
        public required RealAlerts Alerts { get; init; }

        public Summon Janus => Settings.Find(SummonSettings.JanusId)!;

        public Summon Shower => Settings.Find(SummonSettings.ErdaShowerId)!;

        public Summon Ring => Settings.Find(SummonSettings.RestraintRingId)!;

        /// <summary>The ones the player added.</summary>
        public IReadOnlyList<Summon> Added => [.. Settings.Summons.Where(s => s.IsClassSummon)];

        public DependencyObject Detail => (DependencyObject)((ContentControl)View.FindName("DetailHost")).Content;

        public AlertTimeline Timeline => All<AlertTimeline>(Detail).Single();

        public void Open(string tab)
        {
            Named<RadioButton>(Detail, tab + "Tab").IsChecked = true;
            Rest();
        }

        public NumberBox Box(string label) => All<NumberBox>(Detail).First(b => b.Label == label && b.IsVisible);

        public void Pick(params Summon[] summons)
        {
            View.Select(summons[0]);
            View.StartSelecting();
            foreach (var summon in summons.Skip(1))
            {
                View.Pick(summon);
            }
            Rest();
        }

        public string[] Now() => [.. Settings.Summons.Select(s => JsonSerializer.Serialize(s))];
    }

    private static void OnPage(int added, Action<Setup> test) => StaThread.Run(() =>
    {
        var settings = new SummonSettings();
        settings.Replace([]);
        for (var i = 0; i < added; i++)
        {
            settings.AddClassSummon($"Pet {(char)('A' + i)}")!.Slot = new QuickslotSlot(0, i);
        }
        var actions = new SkillSelectionTests.Actions();
        var alerts = new RealAlerts();
        var view = new SummonSettingsView(settings, _ => { }, alerts: alerts, actions: actions);
        var host = new Grid { Children = { view } };
        host.Resources.MergedDictionaries.Add(new ResourceDictionary { Source = new Uri("/MapleOverlay;component/Theme/Theme.xaml", UriKind.Relative) });
        host.SetResourceReference(Panel.BackgroundProperty, "Theme.Bg");
        host.SetResourceReference(TextElement.ForegroundProperty, "Theme.Text");
        var window = new Window
        {
            Content = host, Width = 800, Height = 560, Left = -20000, Top = -20000, ShowInTaskbar = false, ShowActivated = false,
            WindowStyle = WindowStyle.None,
        };
        window.Show();
        try
        {
            Rest();
            test(new Setup(window, view, settings, actions) { Alerts = alerts });
        }
        finally
        {
            window.Close();
        }
    });

    [Fact]
    public void Several_summons_can_test_their_screen_effect_and_cancel_saves_once() => OnPage(3, page =>
    {
        var shared = (FakeAlertServices)page.Alerts.Flash;
        page.Added[1].BorderGlow = true;
        page.Pick([.. page.Added]);
        var test = Named<Button>(page.Detail, "TestButton");
        foreach (var (tab, shown) in new[] { ("Alerts", false), ("Glow", false), ("Border", true) })
        {
            page.Open(tab);
            Assert.Equal(shown, test.IsVisible);
        }
        Click(test);
        Assert.Single(shared.Borders);

        foreach (var summon in page.Added)
        {
            (summon.BorderGlow, summon.GlowColor) = (true, "#123456");
        }
        var saves = 0;
        page.Settings.PropertyChanged += (_, _) => saves++;
        page.View.CancelSelecting();
        Assert.Equal(1, saves);
    });

    private static Visibility Shown(Setup page, string name) => Named<FrameworkElement>(page.View, name).Visibility;

    [Fact]
    public void Selecting_swaps_the_buttons_counts_and_opens_one_editor_for_all() => OnPage(2, page =>
    {
        Assert.Equal((Visibility.Visible, Visibility.Collapsed), (Shown(page, "SelectButton"), Shown(page, "SelectDoneButton")));
        Click(Named<Button>(page.View, "SelectButton"));
        Assert.Equal((Visibility.Collapsed, Visibility.Collapsed, Visibility.Collapsed, Visibility.Visible, Visibility.Visible, Visibility.Visible),
            (Shown(page, "SelectButton"), Shown(page, "AddButton"), Shown(page, "CalibrateButton"), Shown(page, "SelectAllButton"), Shown(page, "SelectCancelButton"), Shown(page, "SelectDoneButton")));
        Assert.Equal("1 selected", Named<TextBlock>(page.View, "SelectedCount").Text);

        var icons = Named<WrapPanel>(page.View, "SummonList").Children.OfType<Button>().ToList();
        Click(icons[4]);
        Rest();
        Assert.Equal([page.Janus, page.Added[1]], page.View.Edited);
        Assert.Equal([2, 1, 1, 1, 2], icons.Select(i => (int)i.BorderThickness.Left));
        Assert.Equal("2 Summons Selected", Named<TextBlock>(page.Detail, "NameText").Text);
        foreach (var gone in new[] { "SummonIcon", "RenameButton", "SlotRow", "CalibrateSummonButton", "GlowPreview" })
        {
            Assert.Null(LogicalTreeHelper.FindLogicalNode(page.Detail, gone));
        }

        Click(Named<Button>(page.View, "SelectAllButton"));
        Rest();
        Assert.Equal("5 Summons Selected", Named<TextBlock>(page.Detail, "NameText").Text);
        foreach (var summon in page.Settings.Summons)
        {
            page.View.Pick(summon); // lets go of each
        }
        Assert.Equal("Click the summons to change together.", ((TextBlock)page.Detail).Text);
        page.Shower.GlowSeconds = 9; // the page is told of changes also while nothing is picked
        page.View.Pick(page.Shower);
        Click(Named<Button>(page.View, "SelectDoneButton"));
        Assert.Equal((Visibility.Visible, page.Shower), (Shown(page, "SelectButton"), ((FrameworkElement)page.Detail).DataContext));
    });

    [Fact]
    public void Looking_through_mixed_settings_changes_nothing() => OnPage(2, page =>
    {
        var (a, b) = (page.Added[0], page.Added[1]);
        (a.GlowStyle, a.GlowColor, a.GlowSeconds, a.GlowIntensity, a.GlowWhenReady, a.Enabled) = (GlowStyle.Orbit, "#33B5FF", 2.5, 0.3, true, false);
        (b.BorderGlow, b.BorderPattern, b.BorderMotion, b.BorderColor, b.BorderSides) = (true, ScreenGlowPattern.Rain, ScreenGlowMotion.Pulse, "#FF3B3B", 3);
        (b.SoundPath, b.SoundVolume, b.RepeatUntilRecast, b.RepeatSeconds, b.CountdownSeconds, b.TickSound, b.OnlyInBossFights) = (@"C:\none\a.wav", 0.2, true, 7, 4, true, true);
        (page.Janus.ShowBanner, page.Janus.PlaySound, page.Janus.EndsWithIcon, page.Janus.WarnSeconds) = (false, false, true, 12);
        var before = page.Now();

        page.View.PickAll();
        foreach (var tab in new[] { "Alerts", "Glow", "Border", "Alerts" })
        {
            page.Open(tab);
            Rest(350); // longer than the boxes wait before they write
        }
        page.View.FinishSelecting();
        Rest(350);

        Assert.Equal(before, page.Now());
    });

    [Fact]
    public void Mixed_settings_say_so_and_a_change_writes_only_that_one_to_all() => OnPage(2, page =>
    {
        var (a, b) = (page.Added[0], page.Added[1]);
        (a.GlowSeconds, b.GlowSeconds, b.GlowWhenReady, a.Glow, b.Glow, b.EndsWithIcon) = (3, 8, true, true, false, true);
        page.Pick(a, b);
        var ends = All<OnOffBox>(page.Detail).Single(x => System.Windows.Automation.AutomationProperties.GetName(x) == "Ends When the Icon Goes");
        Assert.Null(ends.IsChecked);
        Press(ends);
        Assert.Equal((true, true), (a.EndsWithIcon, b.EndsWithIcon));

        page.Open("Glow");
        var glow = Named<CheckBox>(page.Detail, "GlowSwitch");
        Assert.Null(glow.IsChecked);
        Assert.Equal("Mixed", All<NumberBox>(page.Detail).Single(x => x.Label == "Max Duration" && x.IsVisible).Text); // one of the two rows
        var before = page.Now();
        page.Box("Strength").Type("25");
        Rest(350);
        Assert.Equal((0.25, 0.25, 3.0, 8.0, false, true), (a.GlowIntensity, b.GlowIntensity, a.GlowSeconds, b.GlowSeconds, a.GlowWhenReady, b.GlowWhenReady));
        var when = All<RadioButton>(page.Detail).Where(r => r.Content is "Each Warning" or "Off CD").ToList();
        Assert.All(when, r => Assert.NotEqual(true, r.IsChecked));
        Press(when[1]);
        Assert.Equal((true, true), (a.GlowWhenReady, b.GlowWhenReady));

        Click(Named<Button>(page.Detail, "UndoSummonButton"));
        Assert.Equal((true, 3.0, false, false), (b.GlowWhenReady, a.GlowSeconds, a.GlowWhenReady, a.EndsWithIcon)); // back to when the selection began
        Assert.NotEqual(before, page.Now());
        Assert.False(Named<Button>(page.Detail, "UndoSummonButton").IsEnabled);
    });

    [Fact]
    public void The_countdown_sound_is_changed_for_all() => OnPage(2, page =>
    {
        var (a, b) = (page.Added[0], page.Added[1]);
        (a.TickSound, b.TickSoundPath, b.TickSoundVolume, a.ShowBanner, b.ShowBanner) = (true, @"C:\none\t.wav", 0.2, false, false);
        page.Pick(a, b);
        var tick = All<SoundOptionsView>(page.Detail).Last();
        var box = All<OnOffBox>(tick).Single();
        Assert.Equal((null, "Mixed", true), (box.IsChecked, All<NumberBox>(tick).Single().Text, MixedValue.GetIsShown(All<ComboBox>(tick).Single())));
        Assert.True(All<ComboBox>(tick).Single().IsEnabled); // on for one of them
        Assert.True(Named<SettingRow>(page.Detail, "CountdownRow").IsEnabled);

        Press(box);
        All<NumberBox>(tick).Single().Type("40");
        Assert.Equal((true, true, 0.4, 0.4, @"C:\none\t.wav"), (a.TickSound, b.TickSound, a.TickSoundVolume, b.TickSoundVolume, b.TickSoundPath));
        Press(box);
        Assert.Equal((false, false), (a.TickSound, b.TickSound));
    });

    [Fact]
    public void The_same_alert_times_are_edited_for_all_on_one_timeline() => OnPage(1, page =>
    {
        // The same times, kept in another order.
        (page.Janus.WarnSeconds, page.Added[0].WarnSeconds) = (10, 5);
        page.Janus.AddWarning();
        page.Janus.ExtraWarnings[0].Seconds = 5;
        page.Added[0].AddWarning();
        page.Added[0].ExtraWarnings[0].Seconds = 10;
        page.Pick(page.Janus, page.Added[0]);
        Assert.Equal((true, false, Visibility.Collapsed), (page.Timeline.IsEnabled, page.Timeline.Differs, Named<Button>(page.Detail, "UseTimesButton").Visibility));

        page.Timeline.Add(20);
        Assert.All(page.View.Edited, s => Assert.Equal([20, 10, 5], s.WarnTimes));
        Assert.True(page.Timeline.Move(5, 3));
        Assert.All(page.View.Edited, s => Assert.Equal([20, 10, 3], s.WarnTimes));
        Click(All<Button>(page.Timeline.Find()).Single(x => Equals(x.Tag, "Banner10")));
        Click(All<Button>(page.Timeline.Find()).Single(x => Equals(x.Tag, "Sound3")));
        Assert.All(page.View.Edited, s => Assert.Equal((10, 3), (Assert.Single(s.BannerOff), Assert.Single(s.SoundOff))));
        page.Timeline.Remove(10);
        Assert.All(page.View.Edited, s => Assert.Equal([20, 3], s.WarnTimes));
        Assert.All(page.View.Edited, s => Assert.Empty(s.BannerOff));
        Assert.Equal([20, 3], page.Timeline.Times.OrderDescending());
    });

    [Fact]
    public void Alert_times_that_differ_are_greyed_out_until_the_first_ones_are_taken() => OnPage(1, page =>
    {
        (page.Janus.WarnSeconds, page.Ring.WarnSeconds, page.Added[0].WarnSeconds, page.Janus.BannerOff) = (12, 3, 12, [12]);
        page.Pick(page.Janus, page.Ring, page.Added[0]);
        var use = Named<Button>(page.Detail, "UseTimesButton");
        Assert.Equal((false, true, "Use Janus's Times"), (page.Timeline.IsEnabled, page.Timeline.Differs, (string)use.Content));
        Assert.Equal([12, 3], page.Timeline.Times.OrderDescending());
        Assert.Equal(2, All<Ellipse>(page.Timeline.Find()).Count()); // dashed, and no icons
        Assert.Empty(All<Button>(page.Timeline.Find()));

        Click(use);
        Assert.All(page.View.Edited, s => Assert.Equal((12, 12), (Assert.Single(s.WarnTimes), Assert.Single(s.BannerOff))));
        Assert.Equal((true, false, Visibility.Collapsed), (page.Timeline.IsEnabled, page.Timeline.Differs, Named<Button>(page.Detail, "UseTimesButton").Visibility));

        page.Ring.SoundOff = [12]; // the same time, but silent for one
        Assert.True(page.Timeline.Differs);
    });

    [Fact]
    public void Boss_fights_and_deleting_are_for_the_added_ones_only() => OnPage(2, page =>
    {
        var (a, b) = (page.Added[0], page.Added[1]);
        b.OnlyInBossFights = true;
        page.Pick(page.Janus, page.Shower);
        Assert.Equal((Visibility.Collapsed, Visibility.Collapsed), (Named<SettingRow>(page.Detail, "BossRow").Visibility, Named<Button>(page.Detail, "RemoveButton").Visibility));

        page.Pick(page.Janus, a);
        var boss = Named<SettingRow>(page.Detail, "BossRow");
        Assert.Equal((Visibility.Visible, "· 1 of 2", false, false), (boss.Visibility, boss.Note, boss.IsMixed, All<OnOffBox>(boss).Single().IsChecked));
        Press(All<OnOffBox>(boss).Single());
        Assert.Equal((true, false), (a.OnlyInBossFights, page.Janus.OnlyInBossFights));
        a.OnlyInBossFights = false;
        page.View.Pick(b);
        Assert.True(Named<SettingRow>(page.Detail, "BossRow").IsMixed);

        var remove = Named<Button>(page.Detail, "RemoveButton");
        Assert.Equal("Delete 2 of 3", remove.Content);
        Click(remove);
        Assert.Equal((5, "Delete these 2 summons and their settings: Pet A, Pet B? Built-in ones stay: Janus."), (page.Settings.Summons.Count, page.Actions.Asked));
        page.Actions.Answer = true;
        Click(remove);
        Assert.Equal((3, Visibility.Visible), (page.Settings.Summons.Count, Shown(page, "SelectButton")));
    });

    [Fact]
    public void Only_added_ones_read_delete_and_have_the_boss_row_without_a_count() => OnPage(2, page =>
    {
        page.Pick(page.Added[0], page.Added[1]);
        Assert.Equal(("Delete", ""), ((string)Named<Button>(page.Detail, "RemoveButton").Content, Named<SettingRow>(page.Detail, "BossRow").Note));
    });

    [Fact]
    public void A_glow_is_saved_without_a_slot_and_says_who_has_none() => OnPage(1, page =>
    {
        page.Pick(page.Added[0], page.Janus, page.Ring);
        page.Open("Glow");
        var (hint, options) = (Named<TextBlock>(page.Detail, "NoSlotHint"), Named<Grid>(page.Detail, "GlowOptions"));
        Assert.Equal(("2 of 3 have no slot picked, so they won't glow until they do.", true, true), (hint.Text, hint.IsVisible, options.IsVisible));
        page.Box("Strength").Type("20");
        Rest(350);
        Assert.Equal((0.2, 0.2), (page.Janus.GlowIntensity, page.Added[0].GlowIntensity));
        page.View.Pick(page.Ring);
        Assert.Equal("1 of 2 has no slot picked, so it won't glow until it does.", Named<TextBlock>(page.Detail, "NoSlotHint").Text);
        page.Pick(page.Janus, page.Ring);
        Assert.Equal(("No slot picked, so nothing glows.", Visibility.Collapsed), (Named<TextBlock>(page.Detail, "NoSlotHint").Text, Named<Grid>(page.Detail, "GlowOptions").Visibility));
    });

    [Fact]
    public void Matching_copies_the_settings_but_never_what_makes_a_summon_itself() => OnPage(2, page =>
    {
        var (a, b) = (page.Added[0], page.Added[1]);
        (b.Universal, b.Enabled, b.GlowColor, b.BorderGlow, b.BorderPattern, b.WarnSeconds, b.SoundVolume, b.OnlyInBossFights) =
            (true, false, "#33B5FF", true, ScreenGlowPattern.Rain, 12, 0.3, true);
        page.View.PickAll();

        page.View.Match(b, MatchPart.Glow);
        Assert.Equal(("#33B5FF", false, true), (a.GlowColor, a.BorderGlow, a.Enabled));
        page.View.Match(b, MatchPart.Alerts);
        Assert.Equal((12, 0.3, true, false), (a.WarnSeconds, a.SoundVolume, a.OnlyInBossFights, a.BorderGlow));
        Assert.Equal((12, false), (page.Janus.WarnSeconds, page.Janus.OnlyInBossFights));
        page.View.Match(b, MatchPart.ScreenEffect);
        Assert.Equal((true, ScreenGlowPattern.Rain, true), (a.BorderGlow, a.BorderPattern, a.Enabled));
        page.View.Match(b, MatchPart.Everything);
        Assert.All(page.Settings.Summons, s => Assert.False(s.Enabled));
        Assert.Equal(("Pet A", false, 0, null), (a.Name, a.Universal, a.Slot!.Value.Column, page.Janus.Slot));
    });

    [Fact]
    public void Cancel_discards_every_change_since_the_selection_began_also_a_slider_still_moving() => OnPage(2, page =>
    {
        var (a, b) = (page.Added[0], page.Added[1]);
        page.View.Select(b);
        b.GlowColor = "#FF3B3B"; // before the selection: stays
        b.AddWarning();
        var before = page.Now();
        foreach (var tab in new[] { "Glow", "Border" })
        {
            foreach (var summon in page.Settings.Summons)
            {
                summon.BorderGlow = true;
            }
            before = page.Now();
            page.View.PickAll();
            page.Open(tab);
            page.View.Match(b, MatchPart.Everything);
            page.View.Pick(a); // changed, then let go of
            Rest();
            page.Box("Strength").Value = page.Box("Strength").Minimum; // not written yet
            Click(Named<Button>(page.View, "SelectCancelButton"));
            Rest(400);

            Assert.Equal(before, page.Now());
            Assert.Same(b, page.View.Selected);
        }
        page.View.PickAll();
        page.View.Match(b, MatchPart.Glow);
        page.View.FinishSelecting();
        Assert.All(page.Settings.Summons, s => Assert.Equal("#FF3B3B", s.GlowColor));
    });

    [Fact]
    public void Another_preset_or_undoing_all_ends_the_selection() => OnPage(2, page =>
    {
        page.View.PickAll();
        page.Settings.AddPreset();
        Rest();
        Assert.All(page.View.Edited, s => Assert.Contains(s, page.Settings.Summons));
        Assert.Equal(Visibility.Visible, Shown(page, "SelectButton"));

        page.View.PickAll();
        page.View.Match(page.Settings.Summons[0], MatchPart.Everything);
        page.View.UndoChanges();
        Rest();
        Assert.Equal((1, Visibility.Visible), (page.View.Edited.Count, Shown(page, "SelectButton")));
        Assert.Same(page.View.Selected, ((FrameworkElement)page.Detail).DataContext);
    });

    [Fact]
    public void Esc_ends_the_selection() => OnPage(1, page =>
    {
        page.View.PickAll();
        var on = Named<Button>(page.View, "SelectDoneButton");
        on.RaiseEvent(new KeyEventArgs(Keyboard.PrimaryDevice, PresentationSource.FromVisual(on)!, 0, Key.Escape) { RoutedEvent = Keyboard.PreviewKeyDownEvent });
        Assert.Single(page.View.Edited);
        Assert.Equal(Visibility.Visible, Shown(page, "SelectButton"));
    });

    private static List<Button> Menu(Setup page, Summon summon)
    {
        var icon = Named<WrapPanel>(page.View, "SummonList").Children.OfType<Button>().Single(x => x.Tag == summon);
        icon.RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice, 0, MouseButton.Right) { RoutedEvent = UIElement.MouseRightButtonUpEvent });
        return [.. All<Popup>(page.View).Where(p => p.IsOpen).SelectMany(p => All<Button>(p.Child))];
    }

    [Fact]
    public void A_right_click_matches_the_others_and_offers_nothing_without_a_selection() => OnPage(1, page =>
    {
        page.Ring.GlowColor = "#33B5FF";
        var rows = Menu(page, page.Ring);
        Assert.Equal("Match This (Select Other Summons First)", rows[0].Content);
        Assert.All(rows, row => Assert.False(row.IsEnabled));

        page.View.PickAll();
        Click(Menu(page, page.Ring).Single(row => Equals(row.Content, "Match Glow Only")));
        Assert.All(page.Settings.Summons, s => Assert.Equal("#33B5FF", s.GlowColor));
    });

    /// <summary>Opt-in (MAPLEOVERLAY_RENDER_DIR): the page with three summons selected, each tab, and the most icons there can be.</summary>
    [Fact]
    public void Pictures()
    {
        if (Environment.GetEnvironmentVariable("MAPLEOVERLAY_RENDER_DIR") is not { Length: > 0 } folder)
        {
            return;
        }
        void Save(Setup page, string name, FrameworkElement? what = null)
        {
            Rest(60);
            what ??= (FrameworkElement)page.Window.Content;
            var picture = new RenderTargetBitmap((int)(what.ActualWidth * 2), (int)(what.ActualHeight * 2), 192, 192, PixelFormats.Pbgra32);
            picture.Render(what);
            Directory.CreateDirectory(folder);
            using var file = File.Create(Path.Combine(folder, name));
            new PngBitmapEncoder { Frames = { BitmapFrame.Create(picture) } }.Save(file);
        }
        OnPage(2, page =>
        {
            var a = page.Added[0];
            (page.Janus.WarnSeconds, a.WarnSeconds, a.GlowSeconds, a.GlowStyle, page.Ring.BorderGlow, a.OnlyInBossFights) = (5, 12, 9, GlowStyle.Orbit, true, true);
            (page.Ring.PlaySound, page.Ring.CountdownSeconds) = (false, 3);
            Save(page, "summon-0-before.png");
            page.Pick(page.Janus, page.Ring, a);
            Save(page, "summon-1-alerts.png");
            Click(Named<Button>(page.Detail, "UseTimesButton"));
            Save(page, "summon-2-times.png");
            page.Open("Glow");
            Save(page, "summon-3-glow.png");
            page.Open("Border");
            Save(page, "summon-4-screen.png");
            Menu(page, a);
            Save(page, "summon-5-menu.png", (FrameworkElement)All<Popup>(page.View).Single(p => p.IsOpen).Child);
        });
        OnPage(10, page =>
        {
            page.View.PickAll();
            Save(page, "summon-6-many.png");
        });
    }
}

internal static class TimelineParts
{
    /// <summary>What the timeline draws on, which isn't in its logical tree.</summary>
    public static DependencyObject Find(this AlertTimeline timeline) => VisualTreeHelper.GetChild(timeline, 0);
}
