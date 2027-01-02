using System.ComponentModel;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using MapleOverlay.App.Alerts;
using MapleOverlay.Core;
using MapleOverlay.Core.Alerts;
using MapleOverlay.Features.Common;
using MapleOverlay.Features.SkillNotifier;
using MapleOverlay.TestSupport;
using Part = MapleOverlay.Features.Common.MatchPart;

namespace MapleOverlay.App.Tests;

/// <summary>Several skills picked on the Skill Notifier page and changed together, with the App's real controls.</summary>
public class SkillSelectionTests
{
    internal static T Named<T>(DependencyObject view, string name)
        where T : class => (LogicalTreeHelper.FindLogicalNode(view, name) as T)!;

    internal static void Click(ButtonBase button) => button.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));

    /// <summary>A click with what it does to the button first, as the mouse does it.</summary>
    internal static void Press(ButtonBase button) =>
        typeof(ButtonBase).GetMethod("OnClick", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!.Invoke(button, null);

    internal static IEnumerable<T> All<T>(DependencyObject from) =>
        LogicalTreeHelper.GetChildren(from).OfType<DependencyObject>()
            .SelectMany(child => (child is T match ? new[] { match } : []).Concat(All<T>(child)));

    internal static void Rest(int milliseconds = 20)
    {
        var frame = new DispatcherFrame();
        var timer = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromMilliseconds(milliseconds) };
        timer.Tick += (_, _) => frame.Continue = false;
        timer.Start();
        Dispatcher.PushFrame(frame);
        timer.Stop();
    }

    private sealed record Setup(Window Window, SkillNotifierSettingsView View, SkillNotifierSettings Settings, Actions Actions)
    {
        public List<(WatchedSkill Skill, string Tab)> Tested { get; init; } = [];

        public IReadOnlyList<WatchedSkill> Skills => Settings.Skills;

        public DependencyObject Detail => (DependencyObject)((ContentControl)View.FindName("DetailHost")).Content;

        public void Open(string tab)
        {
            Named<RadioButton>(Detail, tab + "Tab").IsChecked = true;
            Rest();
        }

        public NumberBox Box(string label) => All<NumberBox>(Detail).First(b => b.Label == label && b.IsVisible);
    }

    /// <summary>Shows the page in a window off screen that never takes the focus, so that everything in it loads.</summary>
    private static void OnPage(int skills, Action<Setup> test) => StaThread.Run(() =>
    {
        var settings = new SkillNotifierSettings();
        for (var i = 0; i < skills; i++)
        {
            var skill = settings.AddSkill($"Skill {(char)('A' + i)}", startOff: true)!;
            skill.Slot = new QuickslotSlot(0, i);
        }
        var bar = new FakeQuickslots();
        bar.SetUp(12);
        var actions = new Actions();
        var tested = new List<(WatchedSkill, string)>();
        var view = new SkillNotifierSettingsView(settings, _ => { }, bar, alerts: new RealAlerts(), actions: actions, testPart: (skill, tab, _) => tested.Add((skill, tab)));
        var host = new Grid { Children = { view } };
        host.Resources.MergedDictionaries.Add(new ResourceDictionary { Source = new Uri("/MapleOverlay;component/Theme/Theme.xaml", UriKind.Relative) });
        host.SetResourceReference(Panel.BackgroundProperty, "Theme.Bg");
        host.SetResourceReference(TextElement.ForegroundProperty, "Theme.Text");
        var window = new Window
        {
            Content = host, Width = 900, Height = 640, Left = -20000, Top = -20000, ShowInTaskbar = false, ShowActivated = false,
            WindowStyle = WindowStyle.None,
        };
        window.Show();
        try
        {
            Rest();
            test(new Setup(window, view, settings, actions) { Tested = tested });
        }
        finally
        {
            window.Close();
        }
    });

    [Fact]
    public void Selecting_swaps_the_buttons_counts_and_opens_one_editor_for_all() => OnPage(3, page =>
    {
        var (select, all, done) = (Named<Button>(page.View, "SelectButton"), Named<Button>(page.View, "SelectAllButton"), Named<Button>(page.View, "SelectDoneButton"));
        Assert.Equal((Visibility.Visible, Visibility.Collapsed, Visibility.Collapsed), (select.Visibility, all.Visibility, done.Visibility));

        Click(select);
        Assert.Equal((Visibility.Collapsed, Visibility.Visible, Visibility.Visible), (select.Visibility, all.Visibility, done.Visibility));
        Assert.Equal(Visibility.Collapsed, Named<Button>(page.View, "AddButton").Visibility);
        Assert.Equal(("1 selected", "Skill A"), (Named<TextBlock>(page.View, "BarSummary").Text, Named<TextBlock>(page.Detail, "NameText").Text));

        page.View.Pick(page.Skills[2]);
        Rest();
        Assert.Equal(("2 selected", "2 Skills Selected"), (Named<TextBlock>(page.View, "BarSummary").Text, Named<TextBlock>(page.Detail, "NameText").Text));
        foreach (var gone in new[] { "RenameButton", "StatusRow", "SkillIconButton" })
        {
            Assert.Null(LogicalTreeHelper.FindLogicalNode(page.Detail, gone));
        }

        Click(all);
        Rest();
        Assert.Equal("3 Skills Selected", Named<TextBlock>(page.Detail, "NameText").Text);
        Assert.False(all.IsEnabled);

        foreach (var skill in page.Skills)
        {
            page.View.Pick(skill); // lets go of each
        }
        Assert.Equal("Click the skills to change together.", ((TextBlock)page.Detail).Text);

        page.View.Pick(page.Skills[1]);
        Click(done);
        Assert.Equal(Visibility.Visible, select.Visibility);
        Assert.Same(page.Skills[1], page.View.Selected);
        Assert.Same(page.Skills[1], ((FrameworkElement)page.Detail).DataContext);
    });

    [Fact]
    public void Looking_through_mixed_settings_changes_nothing() => OnPage(3, page =>
    {
        var (a, b, c) = (page.Skills[0], page.Skills[1], page.Skills[2]);
        (a.Glow, a.BorderGlow, a.PlaySound, a.Enabled) = (true, true, true, false);
        (a.GlowStyle, a.GlowColor, a.GlowMilliseconds, a.GlowIntensity, a.GlowOnSkipOnly) = (GlowStyle.Orbit, "#33B5FF", 2500, 0.3, true);
        (b.BorderGlow, b.BorderPattern, b.BorderMotion, b.BorderColor, b.BorderSides) = (true, ScreenGlowPattern.Rain, ScreenGlowMotion.Pulse, "#FF3B3B", 3);
        b.BorderSecond.Enabled = true;
        (c.SoundPath, c.SoundVolume, c.BorderInBurst) = (@"C:\none\a.wav", 0.2, true);
        var before = page.Skills.Select(s => System.Text.Json.JsonSerializer.Serialize(s)).ToList();

        page.View.PickAll();
        foreach (var tab in new[] { "Alerts", "Glow", "Border", "Alerts" })
        {
            page.Open(tab);
            Rest(350); // longer than the boxes wait before they write
        }
        page.View.FinishSelecting();
        Rest(350);

        Assert.Equal(before, page.Skills.Select(s => System.Text.Json.JsonSerializer.Serialize(s)));
    });

    [Fact]
    public void A_mixed_box_shows_neither_and_a_click_turns_it_on_for_all_then_off() => OnPage(3, page =>
    {
        page.Skills[1].Glow = true;
        page.View.PickAll();
        Rest();
        var box = Named<CheckBox>(page.Detail, "GlowSwitch");
        Assert.Null(box.IsChecked);

        Press(box);
        Assert.Equal((true, true), (page.Skills.All(s => s.Glow), box.IsChecked));
        Press(box);
        Assert.Equal((true, false), (page.Skills.All(s => !s.Glow), box.IsChecked));

        // The Alerts tab's box stands for two settings.
        page.Skills[2].PlaySound = true;
        Rest();
        var alerts = Named<CheckBox>(page.Detail, "AlertsSwitch");
        Assert.Null(alerts.IsChecked);
        Press(alerts);
        Assert.True(page.Skills.All(s => s is { ShowBanner: true, PlaySound: true }));
    });

    [Fact]
    public void A_change_writes_only_that_setting_and_one_undo_brings_all_back() => OnPage(5, page =>
    {
        for (var i = 0; i < 5; i++)
        {
            var skill = page.Skills[i];
            (skill.Glow, skill.GlowMilliseconds, skill.GlowIntensity) = (true, 1000 + (i * 500), 0.5);
        }
        page.Skills[3].GlowStyle = GlowStyle.Orbit;
        page.Skills[0].GlowIntensity = 0.5; // changed alone before the selection, so an undo leaves it
        page.View.PickAll();
        page.Open("Glow");
        var before = page.Skills.Select(s => (s.GlowStyle, s.GlowMilliseconds, s.GlowIntensity, s.GlowColor)).ToList();

        Assert.Equal(("Mixed", "50%"), (page.Box("Max Duration").Text, page.Box("Strength").Text));
        var blue = All<Button>(page.Detail).First(b => b.Tag as string == "#33B5FF" && b.IsVisible);
        Click(blue);

        Assert.Equal(before.Select(s => s with { GlowColor = "#33B5FF" }), page.Skills.Select(s => (s.GlowStyle, s.GlowMilliseconds, s.GlowIntensity, s.GlowColor)));
        Assert.Equal("Mixed", page.Box("Max Duration").Text);

        Click(Named<Button>(page.Detail, "UndoTabButton"));
        Assert.Equal(before, page.Skills.Select(s => (s.GlowStyle, s.GlowMilliseconds, s.GlowIntensity, s.GlowColor)));
        Click(blue);
        Click(Named<Button>(page.Detail, "UndoSkillButton"));
        Assert.Equal(before, page.Skills.Select(s => (s.GlowStyle, s.GlowMilliseconds, s.GlowIntensity, s.GlowColor)));
    });

    [Fact]
    public void A_mixed_number_takes_any_value_also_the_first_skills_own_and_a_mixed_style_any_style() => OnPage(2, page =>
    {
        var (a, b) = (page.Skills[0], page.Skills[1]);
        (a.Glow, b.Glow, a.GlowMilliseconds, b.GlowMilliseconds, b.GlowStyle, b.GlowOnSkipOnly) = (true, true, 2000, 5000, GlowStyle.Orbit, true);
        page.View.PickAll();
        page.Open("Glow");
        var length = page.Box("Max Duration");

        length.Type("Mixed"); // opened and left as it was
        Rest(350);
        Assert.Equal((2000, 5000, true), (a.GlowMilliseconds, b.GlowMilliseconds, length.IsMixed));
        length.Type("2"); // what the first one has
        Rest(350);
        Assert.Equal((2000, 2000, "2.0 s"), (a.GlowMilliseconds, b.GlowMilliseconds, length.Text));

        var style = All<ComboBox>(page.Detail).First(c => c.IsVisible && c.SelectedValuePath == "Value");
        Assert.Equal((null, true), (style.SelectedItem, MixedValue.GetIsShown(style)));
        style.SelectedValue = nameof(GlowStyle.SoftGlow);
        Assert.Equal((GlowStyle.SoftGlow, GlowStyle.SoftGlow, false), (a.GlowStyle, b.GlowStyle, MixedValue.GetIsShown(style)));

        var when = Named<SettingRow>(page.Detail, "GlowWhenRow");
        var choices = All<RadioButton>(when).ToList();
        Assert.True(when.IsMixed && choices.TrueForAll(r => r.IsChecked == false || r.IsChecked is null));
        Press(choices[0]); // "Every Time"
        Assert.Equal((false, false, false), (a.GlowOnSkipOnly, b.GlowOnSkipOnly, when.IsMixed));
    });

    [Fact]
    public void Sounds_read_mixed_and_are_given_to_all() => OnPage(2, page =>
    {
        var (a, b) = (page.Skills[0], page.Skills[1]);
        (a.PlaySound, b.PlaySound, b.SoundPath, b.SoundVolume) = (true, true, @"C:\none\a.wav", 0.2);
        page.View.PickAll();
        Rest();
        var sound = All<SoundOptionsView>(page.Detail).First(s => s.IsVisible);
        var file = All<ComboBox>(sound).Single();
        var volume = All<NumberBox>(sound).Single();
        Assert.Equal((null, true, "Mixed"), (file.SelectedItem, MixedValue.GetIsShown(file), volume.Text));

        file.SelectedIndex = 0; // built-in
        volume.Type("40");

        Assert.Equal((null, null, 0.4, 0.4), (a.SoundPath, b.SoundPath, a.SoundVolume, b.SoundVolume));
        Assert.Equal((false, "40%"), (MixedValue.GetIsShown(file), volume.Text));
    });

    [Fact]
    public void Screen_effects_are_changed_layer_by_layer_wherever_a_skill_keeps_the_layer() => OnPage(3, page =>
    {
        var (a, b, c) = (page.Skills[0], page.Skills[1], page.Skills[2]);
        foreach (var skill in page.Skills)
        {
            skill.BorderGlow = true;
        }
        // A: a plain glow. B: rain, with a plain glow kept second. C: rain alone.
        (a.BorderPattern, a.BorderIntensity) = (ScreenGlowPattern.Edges, 0.5);
        (b.BorderPattern, b.BorderIntensity, b.BorderSecond.Pattern, b.BorderSecond.Intensity, b.BorderSecond.Enabled) = (ScreenGlowPattern.Rain, 0.6, ScreenGlowPattern.Vignette, 0.7, true);
        (c.BorderPattern, c.BorderIntensity) = (ScreenGlowPattern.Rain, 0.8);
        page.View.PickAll();
        page.Open("Border");
        var panel = All<ScreenGlowOptionsView>(page.Detail).Single();

        panel.Pick(ScreenGlowOptionsView.GlowTab);
        Assert.Equal("Mixed", page.Box("Strength").Text);
        page.Box("Strength").Type("30");
        Rest(350);
        Assert.Equal((0.3, 0.6, 0.3, 0.8), (a.BorderIntensity, b.BorderIntensity, b.BorderSecond.Intensity, c.BorderIntensity));

        // Only some have a plain glow: its box is mixed, and turning it on gives C one.
        var uses = All<CheckBox>(panel).Where(x => System.Windows.Automation.AutomationProperties.GetName(x).StartsWith("Use ", StringComparison.Ordinal)).ToList();
        Assert.Equal([null, false, null], uses.Select(u => u.IsChecked));
        Press(uses[2]);
        Assert.All(page.Skills, s => Assert.NotNull(ScreenGlowLayers.At(s.BorderGlowOptions, ScreenGlowLayers.Glow)));
        Assert.Equal((ScreenGlowPattern.Edges, ScreenGlowPattern.Rain, ScreenGlowPattern.Rain), (a.BorderPattern, b.BorderPattern, c.BorderPattern));
        Assert.True(uses[2].IsChecked);
    });

    private static List<CheckBox> UseBoxes(DependencyObject detail) =>
        [.. All<CheckBox>(All<ScreenGlowOptionsView>(detail).Single()).Where(x => System.Windows.Automation.AutomationProperties.GetName(x).StartsWith("Use ", StringComparison.Ordinal))];

    [Fact]
    public void A_layers_box_switches_that_layer_whichever_is_open_and_each_switch_or_cancel_saves_once() => OnPage(4, page =>
    {
        foreach (var skill in page.Skills)
        {
            (skill.BorderGlow, skill.BorderPattern, skill.BorderColor) = (true, ScreenGlowPattern.Vignette, "#FF0000");
        }
        var before = page.Skills.Select(s => System.Text.Json.JsonSerializer.Serialize(s)).ToList();
        page.View.PickAll();
        page.Open("Border");
        var saves = 0;
        page.Settings.PropertyChanged += (_, _) => saves++;
        var uses = UseBoxes(page.Detail);

        void Switch(int row, params bool?[] shown)
        {
            saves = 0;
            Press(uses[row]);
            Assert.Equal(shown, uses.Select(u => u.IsChecked));
            Assert.Equal(1, saves);
            Rest();
        }

        Switch(0, true, false, true);
        Switch(1, true, true, true);
        page.Skills.ToList().ForEach(s => ScreenGlowLayers.At(s.BorderGlowOptions, 1)!.GlowColor = "#0000FF");
        All<ScreenGlowOptionsView>(page.Detail).Single().Pick(ScreenGlowOptionsView.GlowTab);
        Switch(0, false, true, true); // not layer 2 in its place
        Switch(2, false, true, false);
        Assert.All(page.Skills, s => Assert.Equal("#0000FF", s.BorderColor));
        Switch(0, true, true, false);
        Switch(1, true, false, false);
        Switch(1, true, true, false);
        Switch(2, true, true, true);
        Assert.All(page.Skills, s => Assert.Equal("#FF0000", ScreenGlowLayers.At(s.BorderGlowOptions, ScreenGlowLayers.Glow)!.GlowColor));

        saves = 0;
        page.View.CancelSelecting();
        Assert.Equal(1, saves);
        Assert.All(page.Skills, s => Assert.Equal((ScreenGlowPattern.Vignette, 1), (s.BorderPattern, ScreenGlowLayers.Active(s.BorderGlowOptions).Count)));
        Assert.Equal(before.Count, page.Skills.Count);
    });

    [Fact]
    public void A_layer_switched_off_everywhere_while_its_page_is_loading_does_no_harm() => OnPage(3, page =>
    {
        page.Skills.ToList().ForEach(s => (s.BorderGlow, s.BorderPattern) = (true, ScreenGlowPattern.Edges));
        page.View.PickAll();
        page.Open("Border");
        var uses = UseBoxes(page.Detail);
        Press(uses[0]);
        Press(uses[2]);
        Press(uses[2]);
        Press(uses[2]);
        Rest();
        Assert.Equal([true, false, false], uses.Select(u => u.IsChecked));
    });

    [Fact]
    public void Several_skills_can_test_their_screen_effect_but_nothing_else() => OnPage(3, page =>
    {
        page.Skills[1].BorderGlow = true;
        page.View.PickAll();
        var test = Named<Button>(page.Detail, "TestButton");
        foreach (var (tab, shown) in new[] { ("Alerts", false), ("Glow", false), ("Border", true) })
        {
            page.Open(tab);
            Assert.Equal(shown, test.IsVisible);
        }
        Click(test);
        Assert.Equal([(page.Skills[1], "Border")], page.Tested);
    });

    [Fact]
    public void Repeats_that_differ_read_mixed_and_are_given_to_all() => OnPage(2, page =>
    {
        var (a, b) = (page.Skills[0], page.Skills[1]);
        (a.BorderGlow, b.BorderGlow, a.BorderMotion, b.BorderMotion) = (true, true, ScreenGlowMotion.Pulse, ScreenGlowMotion.Heartbeat);
        (b.BorderCycles, b.BorderAfter) = (3, ScreenGlowAfter.RampDown);
        page.View.PickAll();
        page.Open("Border");
        var panel = All<ScreenGlowOptionsView>(page.Detail).Single();
        Assert.Equal(("Mixed", true, true), (page.Box("Repeat").Text, panel.OffersAfter, panel.OffersRampTime));
        Assert.Equal((0, 3, ScreenGlowAfter.Steady, ScreenGlowAfter.RampDown), (a.BorderCycles, b.BorderCycles, a.BorderAfter, b.BorderAfter));

        panel.PickCycles(5);
        panel.PickAfter(ScreenGlowAfter.Steady);

        Assert.Equal((5, 5, ScreenGlowAfter.Steady, ScreenGlowAfter.Steady), (a.BorderCycles, b.BorderCycles, a.BorderAfter, b.BorderAfter));
        Assert.Equal((ScreenGlowMotion.Pulse, ScreenGlowMotion.Heartbeat, "5"), (a.BorderMotion, b.BorderMotion, page.Box("Repeat").Text));
    });

    [Fact]
    public void Sides_that_differ_are_turned_on_for_all_one_at_a_time() => OnPage(2, page =>
    {
        var (a, b) = (page.Skills[0], page.Skills[1]);
        (a.BorderGlow, b.BorderGlow, a.BorderPattern, b.BorderPattern) = (true, true, ScreenGlowPattern.Edges, ScreenGlowPattern.Edges);
        (a.BorderSides, b.BorderSides) = (0b0001, 0b0110);
        page.View.PickAll();
        page.Open("Border");
        var sides = new[] { "Top", "Right", "Bottom", "Left" }.Select(side => All<CheckBox>(page.Detail).Single(x => Equals(x.ToolTip, side + " side"))).ToList();
        Assert.Equal([null, null, null, false], sides.Select(x => x.IsChecked));

        Press(sides[1]);

        Assert.Equal((0b0011, 0b0110), (a.BorderSides, b.BorderSides));
        Assert.Equal([null, true, null, false], sides.Select(x => x.IsChecked));
    });

    [Fact]
    public void Matching_copies_the_settings_but_never_what_makes_a_skill_itself() => OnPage(3, page =>
    {
        var (a, b, c) = (page.Skills[0], page.Skills[1], page.Skills[2]);
        (b.Glow, b.GlowColor, b.ShowBanner, b.PlaySound, b.SoundVolume, b.BorderGlow, b.BorderPattern, b.Enabled) =
            (true, "#33B5FF", true, true, 0.3, true, ScreenGlowPattern.Rain, false);
        page.View.PickAll();

        page.View.Match(b, Part.Glow);
        Assert.All(new[] { a, c }, s => Assert.Equal((true, "#33B5FF", false, false, true), (s.Glow, s.GlowColor, s.PlaySound, s.BorderGlow, s.Enabled)));
        page.View.Match(b, Part.Alerts);
        Assert.All(new[] { a, c }, s => Assert.Equal((true, true, 0.3, false), (s.ShowBanner, s.PlaySound, s.SoundVolume, s.BorderGlow)));
        page.View.Match(b, Part.ScreenEffect);
        Assert.All(new[] { a, c }, s => Assert.Equal((true, ScreenGlowPattern.Rain, true), (s.BorderGlow, s.BorderPattern, s.Enabled)));
        page.View.Match(b, Part.Everything);
        Assert.All(new[] { a, c }, s => Assert.False(s.Enabled));
        Assert.Equal(["Skill A", "Skill B", "Skill C"], page.Skills.Select(s => s.Name));
        Assert.Equal([0, 1, 2], page.Skills.Select(s => s.Slot!.Value.Column));

        Click(Named<Button>(page.Detail, "UndoSkillButton"));
        Assert.Equal([(false, true), (true, false), (false, true)], page.Skills.Select(s => (s.Glow, s.Enabled)));
    });

    [Fact]
    public void Cancel_discards_every_change_since_the_selection_began_also_a_slider_still_moving() => OnPage(3, page =>
    {
        foreach (var skill in page.Skills)
        {
            (skill.Glow, skill.BorderGlow) = (true, true);
        }
        page.View.Select(page.Skills[1]);
        page.Skills[1].GlowColor = "#FF3B3B"; // before the selection: stays
        var before = page.Skills.Select(s => System.Text.Json.JsonSerializer.Serialize(s)).ToList();
        string[] Now() => [.. page.Skills.Select(s => System.Text.Json.JsonSerializer.Serialize(s))];

        foreach (var tab in new[] { "Glow", "Border" })
        {
            page.View.PickAll();
            page.Open(tab);
            page.View.Match(page.Skills[1], Part.Everything);
            page.View.Pick(page.Skills[0]); // changed, then let go of
            Rest();
            page.Box("Strength").Value = page.Box("Strength").Minimum; // not written yet
            Click(Named<Button>(page.View, "SelectCancelButton"));
            Rest(400);

            Assert.Equal(before, Now());
            Assert.Same(page.Skills[1], page.View.Selected);
            Assert.Equal((Visibility.Visible, Visibility.Collapsed),
                (Named<Button>(page.View, "SelectButton").Visibility, Named<Button>(page.View, "SelectCancelButton").Visibility));
        }

        // Done keeps the same change, and one skill alone in a selection is taken back too.
        page.View.StartSelecting();
        page.Skills[1].PlaySound = !page.Skills[1].PlaySound;
        page.View.CancelSelecting();
        Assert.Equal(before, Now());
        page.View.PickAll();
        page.View.Match(page.Skills[1], Part.Glow);
        page.View.FinishSelecting();
        Assert.All(page.Skills, s => Assert.Equal("#FF3B3B", s.GlowColor));
    });

    [Fact]
    public void Deleting_asks_first_and_takes_all_that_are_selected() => OnPage(3, page =>
    {
        page.View.Pick(page.Skills[1]); // with the open one: A and B
        page.Actions.Answer = false;
        Click(Named<Button>(page.Detail, "RemoveButton"));
        Assert.Equal(3, page.Skills.Count);

        page.Actions.Answer = true;
        Click(Named<Button>(page.Detail, "RemoveButton"));
        Assert.Equal("Skill C", Assert.Single(page.Skills).Name);
        Assert.Equal(Visibility.Visible, Named<Button>(page.View, "SelectButton").Visibility);
    });

    [Fact]
    public void Burst_stays_out_and_another_preset_ends_it() => OnPage(3, page =>
    {
        page.Settings.BurstReady.Slot = new QuickslotSlot(1, 0);
        page.View.PickAll();
        var burst = All<Button>(Named<UniformGrid>(page.View, "SlotGrid")).Single(b => b.Tag == page.Settings.BurstReady);
        Click(burst);
        Assert.Equal(3, page.View.Edited.Count);

        page.Settings.AddPreset();
        page.Settings.SelectPreset(0);
        Rest();
        Assert.True(page.View.Edited.All(page.Skills.Contains));
        Assert.NotEqual("3 Skills Selected", Named<TextBlock>(page.Detail, "NameText").Text);
    });

    [Fact]
    public void Esc_ends_the_selection_but_first_closes_an_open_dropdown() => OnPage(2, page =>
    {
        void Esc(UIElement on) => on.RaiseEvent(new KeyEventArgs(Keyboard.PrimaryDevice, PresentationSource.FromVisual(on)!, 0, Key.Escape) { RoutedEvent = Keyboard.PreviewKeyDownEvent });
        page.Skills[0].Glow = page.Skills[1].Glow = true;
        page.View.PickAll();
        page.Open("Glow");
        var style = All<ComboBox>(page.Detail).First(c => c.IsVisible && c.SelectedValuePath == "Value");

        style.IsDropDownOpen = true;
        Esc(style);
        Assert.Equal(2, page.View.Edited.Count);

        style.IsDropDownOpen = false;
        Esc(style);
        Assert.Single(page.View.Edited);
        Assert.Equal(Visibility.Visible, Named<Button>(page.View, "SelectButton").Visibility);
    });

    [Fact]
    public void A_right_click_matches_the_others_to_that_skill_and_offers_nothing_without_a_selection() => OnPage(2, page =>
    {
        List<Button> Menu()
        {
            var cell = All<Button>(Named<UniformGrid>(page.View, "SlotGrid")).Single(x => x.Tag == page.Skills[1]);
            cell.RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice, 0, MouseButton.Right) { RoutedEvent = UIElement.MouseRightButtonUpEvent });
            return [.. All<Popup>(Named<StackPanel>(page.View, "BarStack")).Where(p => p.IsOpen).SelectMany(p => All<Button>(p.Child))];
        }
        page.Skills[1].GlowColor = "#33B5FF";
        Assert.All(Menu(), row => Assert.False(row.IsEnabled));

        page.View.PickAll();
        Click(Menu().Single(row => Equals(row.Content, "Match Glow Only")));

        Assert.Equal("#33B5FF", page.Skills[0].GlowColor);
    });

    [Fact]
    public void The_animation_row_is_there_only_for_a_style_that_can_play_once() => OnPage(2, page =>
    {
        page.Skills[0].Glow = true;
        page.Open("Glow");
        RadioButton Choice(string name) => All<RadioButton>(Named<StackPanel>(page.Detail, "GlowPanel")).Last(b => Equals(b.Content, name));
        Assert.False(Choice("Play Once").IsVisible);

        page.Skills[0].GlowStyle = GlowStyle.SpellCircle;
        Rest();
        Assert.True(Choice("Play Once").IsVisible);
        Assert.True(Choice("Loop").IsChecked);

        Choice("Play Once").IsChecked = true;
        Assert.True(page.Skills[0].GlowPlayOnce);
        if (Environment.GetEnvironmentVariable("MAPLEOVERLAY_RENDER_DIR") is { Length: > 0 } folder)
        {
            Rest(3500); // the preview has come to rest
            var what = (FrameworkElement)page.Window.Content;
            var picture = new RenderTargetBitmap((int)(what.ActualWidth * 2), (int)(what.ActualHeight * 2), 192, 192, PixelFormats.Pbgra32);
            picture.Render(what);
            using var file = File.Create(Path.Combine(folder, "play-once-page.png"));
            new PngBitmapEncoder { Frames = { BitmapFrame.Create(picture) } }.Save(file);
        }

        page.Skills[0].GlowStyle = GlowStyle.Orbit;
        Rest();
        Assert.False(Choice("Play Once").IsVisible);
    });

    /// <summary>Opt-in (MAPLEOVERLAY_RENDER_DIR): the page with four skills selected, each tab, and the menu.</summary>
    [Fact]
    public void Pictures()
    {
        if (Environment.GetEnvironmentVariable("MAPLEOVERLAY_RENDER_DIR") is not { Length: > 0 } folder)
        {
            return;
        }
        OnPage(6, page =>
        {
            void Save(string name, FrameworkElement? what = null)
            {
                Rest(60);
                what ??= (FrameworkElement)page.Window.Content;
                var picture = new RenderTargetBitmap((int)(what.ActualWidth * 2), (int)(what.ActualHeight * 2), 192, 192, PixelFormats.Pbgra32);
                picture.Render(what);
                Directory.CreateDirectory(folder);
                using var file = File.Create(Path.Combine(folder, name));
                new PngBitmapEncoder { Frames = { BitmapFrame.Create(picture) } }.Save(file);
            }
            foreach (var skill in page.Skills)
            {
                (skill.Glow, skill.BorderGlow, skill.PlaySound, skill.GlowMilliseconds) = (true, true, true, 5000);
            }
            var (a, b, c) = (page.Skills[0], page.Skills[1], page.Skills[2]);
            (b.GlowStyle, b.GlowIntensity, b.GlowOnSkipOnly, c.GlowColor, c.PlaySound, b.BorderGlow) = (GlowStyle.Orbit, 0.4, true, "#33B5FF", false, false);
            (a.BorderPattern, a.BorderMotion, c.BorderMilliseconds, c.BorderInBurst) = (ScreenGlowPattern.Rain, ScreenGlowMotion.Pulse, 4000, true);
            Save("select-0-before.png");
            page.View.StartSelecting();
            foreach (var skill in page.Skills.Skip(1).Take(3))
            {
                page.View.Pick(skill);
            }
            Save("select-1-alerts.png");
            page.Open("Glow");
            Save("select-2-glow.png");
            page.Open("Border");
            Save("select-3-screen.png");
            page.View.OpenMatchMenu(b);
            Save("select-4-menu.png", (FrameworkElement)All<Popup>(Named<StackPanel>(page.View, "BarStack")).Last().Child);
        });
    }

    internal sealed class Actions : IAppActions
    {
        public bool Answer { get; set; }

        public void EditLayout()
        {
        }

        public void Calibrate()
        {
        }

        public string Asked { get; private set; } = "";

        public bool Confirm(string title, string question, string action)
        {
            Asked = question;
            return Answer;
        }
    }

    /// <summary>The fake alerts with the App's real controls.</summary>
    internal sealed class RealAlerts : IAlertServices
    {
        private readonly FakeAlertServices _fake = new();

        public IBannerService Banner => _fake.Banner;

        public IFlashService Flash => _fake.Flash;

        public ISoundService Sound => _fake.Sound;

        public object? CreateSoundOptions(ISoundChoice choice, string name) => new SoundOptionsView(choice, _fake, name);

        public object? CreateColorOptions(IGlowColorChoice choice, IRecentColors recent, IReadOnlyList<string>? presets = null, IIconSource? icon = null) =>
            new ColorOptionsView(choice, recent, presets, icon);

        public object? CreateScreenGlowOptions(IScreenGlowChoice choice, IRecentColors recent, IIconSource? icon = null) =>
            new ScreenGlowOptionsView(choice, recent, new ScreenEffectPresets(new InMemorySettingsSection(ScreenEffectPresets.SectionKey)), icon);

        public object? CreateGlowPreview(IGlowPreviewChoice choice) => new GlowPreview(choice);
    }
}
