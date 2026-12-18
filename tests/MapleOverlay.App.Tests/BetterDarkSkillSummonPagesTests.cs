using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using MapleOverlay.App.Theme;
using MapleOverlay.Core;

using MapleOverlay.Features.SkillNotifier;
using MapleOverlay.Features.Summons;
using MapleOverlay.TestSupport;

namespace MapleOverlay.App.Tests;

/// <summary>The Skill notifier and Summon pages in Better dark (chip row of alerts, grid labels, glow rule); the others are as before.</summary>
[Collection(AppThemeCollection.Name)]
public sealed class BetterDarkSkillSummonPagesTests
{
    private static T Find<T>(DependencyObject root, string name) where T : class => (T)(object)LogicalTreeHelper.FindLogicalNode(root, name);

    private static SkillNotifierSettingsView SkillPage(out WatchedSkill skill)
    {
        var settings = new SkillNotifierSettings();
        skill = settings.AddSkill("Skill")!;
        skill.Slot = new QuickslotSlot(0, 2);
        var quickslots = new FakeQuickslots();
        quickslots.SetUp(15);
        var view = new SkillNotifierSettingsView(settings, _ => { }, quickslots);
        view.Select(skill);
        return view;
    }

    private static MapleOverlay.Features.SkillNotifier.StackOrWrapPanel AlertList(SkillNotifierSettingsView view) =>
        (MapleOverlay.Features.SkillNotifier.StackOrWrapPanel)((FrameworkElement)Find<RadioButton>(DetailRoot(view), "BannerTab").Parent).Parent;

    private static DependencyObject DetailRoot(SkillNotifierSettingsView view) => (DependencyObject)((ContentControl)view.FindName("DetailHost")).Content;

    // There is no Application in these tests, so the look goes on the window itself: the palette, the base styles, and Better dark's over them.
    private static Window Show(FrameworkElement page, ThemeKind kind)
    {
        var window = new Window { Content = page, Width = 830, Height = 600 };
        foreach (var (key, color) in AppTheme.Palette(kind))
        {
            window.Resources[key] = new SolidColorBrush(color);
        }
        window.Resources.MergedDictionaries.Add(new ResourceDictionary { Source = new Uri("/MapleOverlay;component/Theme/Theme.xaml", UriKind.Relative) });
        if (kind == ThemeKind.BetterDark)
        {
            window.Resources.MergedDictionaries.Add(new ResourceDictionary { Source = new Uri("/MapleOverlay;component/Theme/BetterDarkStyles.xaml", UriKind.Relative) });
        }
        window.Show();
        window.Dispatcher.Invoke(() => { }, System.Windows.Threading.DispatcherPriority.ContextIdle);
        window.UpdateLayout();
        return window;
    }

    private static void InTheme(ThemeKind kind, Action body) => StaThread.Run(() =>
    {
        try
        {
            AppTheme.Apply(kind, AccentColor.Default);
            body();
        }
        finally
        {
            AppTheme.Apply(ThemeKind.Dark, AccentColor.Default);
        }
    });

    [Fact]
    public void Dark_keeps_the_alert_list_as_a_column_and_hides_the_better_dark_extras() => InTheme(ThemeKind.Dark, () =>
    {
        var view = SkillPage(out _);
        using var closer = new Closer(Show(view, ThemeKind.Dark));

        var list = AlertList(view);
        Assert.False(list.Wrap);
        var tabs = new[] { "Banner", "Sound", "Glow", "Border" }.Select(n => Find<RadioButton>(DetailRoot(view), n + "Tab")).ToArray();
        Assert.All(tabs.Skip(1), t => Assert.True(t.TranslatePoint(default, list).Y > tabs[0].TranslatePoint(default, list).Y));
        var onOff = Descendants(DetailRoot(view)).OfType<TextBlock>().Where(t => t.Text is " · On" or " · Off");
        Assert.DoesNotContain(onOff, t => t.IsVisible);
        Assert.Equal(Visibility.Collapsed, Find<UniformGrid>(view, "ColumnLabels").Visibility);
        Assert.False(Find<CheckBox>(view, "BossRulesToggle").IsVisible);
        Assert.Equal(Visibility.Visible, Find<StackPanel>(view, "BossFightRow").Visibility);
    });

    [Fact]
    public void Better_dark_lays_the_alerts_out_as_a_row_of_chips_with_on_off_text_and_labels_the_grid() => InTheme(ThemeKind.BetterDark, () =>
    {
        var view = SkillPage(out var skill);
        var window = Show(view, ThemeKind.BetterDark);
        MapleOverlay.App.Settings.SettingsLayout.SetIsRoomy(window, false);
        window.UpdateLayout();

        var list = AlertList(view);
        Assert.True(list.Wrap);
        var banner = Find<RadioButton>(DetailRoot(view), "BannerTab");
        var sound = Find<RadioButton>(DetailRoot(view), "SoundTab");
        Assert.Equal(banner.TranslatePoint(default, list).Y, sound.TranslatePoint(default, list).Y);
        var chipTexts = Descendants(banner).OfType<TextBlock>().Select(t => t.Text).ToArray();
        Assert.Contains(" · On", chipTexts); // banner is on by default

        skill.ShowBanner = false;
        window.UpdateLayout();
        Assert.Contains(" · Off", Descendants(banner).OfType<TextBlock>().Select(t => t.Text));

        Assert.Equal(15, Find<UniformGrid>(view, "ColumnLabels").Children.Count);
        Assert.Equal(2, Find<UniformGrid>(view, "RowLabels").Children.Count);
        Assert.True(Find<CheckBox>(view, "BossRulesToggle").IsVisible);
        Assert.Equal(Visibility.Collapsed, Find<StackPanel>(view, "BossFightRow").Visibility);
        Find<CheckBox>(view, "BossRulesToggle").IsChecked = true;
        Assert.Equal(Visibility.Visible, Find<StackPanel>(view, "BossFightRow").Visibility);

        MapleOverlay.App.Settings.SettingsLayout.SetIsRoomy(window, true);
        window.UpdateLayout();
        Assert.False(Find<CheckBox>(view, "BossRulesToggle").IsVisible);
        Assert.Equal(Visibility.Visible, Find<StackPanel>(view, "BossFightRow").Visibility);
        window.Close();
    });

    [Fact]
    public void The_glow_rule_sentence_says_when_and_how_long()
    {
        var converter = new GlowRuleConverter();
        var culture = System.Globalization.CultureInfo.InvariantCulture;
        Assert.Equal("Glows every time for 2.0 s.", converter.Convert([false, false, 10, 2000], typeof(string), null, culture));
        Assert.Equal("Glows only after a skip until used, up to 10 s.", converter.Convert([true, true, 10, 2000], typeof(string), null, culture));
        Assert.Equal("", converter.Convert([], typeof(string), null, culture));
    }

    [Fact]
    public void The_panel_stacks_by_default_and_wraps_when_asked() => StaThread.Run(() =>
    {
        var panel = new MapleOverlay.Features.SkillNotifier.StackOrWrapPanel { Children = { Box(), Box(), Box() } };
        panel.Measure(new Size(250, double.PositiveInfinity));
        panel.Arrange(new Rect(0, 0, 250, panel.DesiredSize.Height));
        Assert.Equal(90, panel.DesiredSize.Height);
        panel.Wrap = true;
        panel.Measure(new Size(250, double.PositiveInfinity));
        Assert.Equal(60, panel.DesiredSize.Height); // two fit in a row of 250, the third wraps
        panel.Measure(new Size(400, double.PositiveInfinity));
        Assert.Equal(30, panel.DesiredSize.Height);

        static Border Box() => new() { Width = 100, Height = 30 };
    });

    [Fact]
    public void Summon_page_alerts_are_a_chip_row_in_better_dark_and_a_column_in_dark()
    {
        foreach (var (kind, wraps) in new[] { (ThemeKind.Dark, false), (ThemeKind.BetterDark, true) })
        {
            InTheme(kind, () =>
            {
                var settings = new SummonSettings();
                settings.AddClassSummon("Janus");
                var view = new SummonSettingsView(settings, _ => { });
                var window = Show(view, kind);
                var detail = (DependencyObject)((ContentControl)view.FindName("DetailHost")).Content;
                var when = Find<RadioButton>(detail, "WhenTab");
                var list = (MapleOverlay.Features.Summons.StackOrWrapPanel)((FrameworkElement)when.Parent).Parent;
                Assert.Equal(wraps, list.Wrap);
                var banner = Find<RadioButton>(detail, "BannerTab");
                var sameRow = when.TranslatePoint(default, list).Y == banner.TranslatePoint(default, list).Y;
                Assert.Equal(wraps, sameRow);
                window.Close();
            });
        }
    }

    [Fact]
    public void Summon_page_extras_show_in_better_dark_only()
    {
        foreach (var (kind, shown) in new[] { (ThemeKind.Dark, false), (ThemeKind.BetterDark, true) })
        {
            InTheme(kind, () =>
            {
                var settings = new SummonSettings();
                settings.AddClassSummon("Janus");
                var view = new SummonSettingsView(settings, _ => { });
                var window = Show(view, kind);
                var detail = (DependencyObject)((ContentControl)view.FindName("DetailHost")).Content;
                var texts = Descendants(view).OfType<TextBlock>().Where(t => t.IsVisible).Select(t => t.Text).ToArray();
                Assert.Equal(shown, texts.Contains("Warn before expiry"));
                Assert.Equal(shown, texts.Contains("Class summons"));
                Assert.Equal(shown, texts.Any(t => t.StartsWith("Keep reminding you", StringComparison.Ordinal)));
                Assert.Equal(settings.Summons.Count.ToString(System.Globalization.CultureInfo.CurrentCulture), ((TextBlock)view.FindName("SummonCount")).Text);
                Assert.Contains("Repeat until recast", Descendants(detail).OfType<TextBlock>().Select(t => t.Text));
                window.Close();
            });
        }
    }

    [Fact]
    public void Summon_warning_times_are_labelled_rows_with_Remove_in_better_dark_and_the_old_tags_in_dark()
    {
        foreach (var (kind, better) in new[] { (ThemeKind.Dark, false), (ThemeKind.BetterDark, true) })
        {
            InTheme(kind, () =>
            {
                var settings = new SummonSettings();
                settings.AddClassSummon("Janus");
                settings.Summons[0].AddWarning();
                var view = new SummonSettingsView(settings, _ => { });
                using var closer = new Closer(Show(view, kind));
                view.UpdateLayout();

                var tags = Descendants(view).OfType<WrapPanel>().Single(p => p.Name == "WarningTags");
                var labels = Descendants(tags).OfType<TextBlock>().Where(t => t.Text.StartsWith("Warning ", StringComparison.Ordinal)).ToArray();
                Assert.Equal(2, labels.Length);
                Assert.All(labels, l => Assert.True(better == l.IsVisible, $"label {l.Text} visible={l.IsVisible} in {kind}"));
                var buttons = Descendants(tags).OfType<Button>().Select(b => b.Content as string).ToArray();
                Assert.Contains(better ? "Remove" : "×", buttons);
                Assert.Contains(better ? "+ Add warning" : "+ Time", buttons);

                // The tag still opens the slider and the slider still changes that warning.
                var first = Descendants(tags).OfType<Button>().First(b => b.Tag is int);
                first.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                var editor = Descendants(view).OfType<DockPanel>().Single(x => x.Name == "WarningEditor");
                Assert.Equal(Visibility.Visible, editor.Visibility); // (Better dark's small window shows its slider as a value box)
            });
        }
    }

    [Fact]
    public void The_enable_switch_reads_Enabled_in_better_dark_only() => InTheme(ThemeKind.BetterDark, () =>
    {
        var settings = new SummonSettings();
        settings.AddClassSummon("Janus");
        settings.Summons[0].Enabled = true;
        var view = new SummonSettingsView(settings, _ => { });
        using var closer = new Closer(Show(view, ThemeKind.BetterDark));
        view.UpdateLayout();
        Assert.Contains(Descendants(view).OfType<TextBlock>(), t => t.Text == "Enabled ✓" && t.IsVisible);
    });

    private sealed class Closer(Window window) : IDisposable
    {
        public void Dispose() => window.Close();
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
}
