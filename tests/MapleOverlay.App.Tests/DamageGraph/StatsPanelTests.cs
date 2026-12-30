using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using MapleOverlay.Features.Common;
using MapleOverlay.Features.DamageGraph.Graph;
using MapleOverlay.Features.DamageGraph.Stats;
using MapleOverlay.TestSupport;

namespace MapleOverlay.App.Tests.DamageGraph;

/// <summary>
/// The stats panel with made-up numbers and the app's theme. With MAPLEOVERLAY_RENDER_DIR set, its pictures are also
/// saved there.
/// </summary>
public class StatsPanelTests
{
    private static readonly Span Burst2 = new(126, 156);

    [Theory]
    [InlineData("70-stats", StatsPanel.Widest)]
    [InlineData("71-stats-little", StatsPanel.Widest)]
    [InlineData("72-stats-narrowest", StatsPanel.Narrowest)]
    [InlineData("73-stats-wide-window", 900)]
    [InlineData("76-stats-side-by-side", 1040)]
    [InlineData("77-stats-very-wide", 1500)]
    [InlineData("74-stats-run", StatsPanel.Widest)]
    [InlineData("75-stats-of-one-burst", StatsPanel.Widest)]
    [InlineData("79-stats-window-some-kinds", 960)]
    [InlineData("80-stats-window-narrow", 500)]
    [InlineData("84-stats-window-section", 960)]
    [InlineData("85-stats-window-nothing", 960)]
    [InlineData("81-stats-first-seconds", StatsPanel.Widest)]
    [InlineData("82-stats-window-first-seconds", 1040)]
    public void The_panel_is_drawn(string name, double width) => StaThread.Run(() =>
    {
        var full = InventedStats.Full();
        var panel = Open(name switch
        {
            "71-stats-little" => InventedStats.Little(),
            "74-stats-run" => InventedStats.Run(),
            "79-stats-window-some-kinds" => Only(full, PartKinds.Origin | PartKinds.Burst),
            "84-stats-window-section" => full with { Stats = full.Stats with { Sections = [new Span(60, 180)] } },
            "85-stats-window-nothing" => Only(full, PartKinds.None),
            "81-stats-first-seconds" or "82-stats-window-first-seconds" => full with { First = true },
            "72-stats-narrowest" => full with { Stats = full.Stats with { Sections = [new Span(60, 180)] } },
            "75-stats-of-one-burst" => full with { Stats = full.Stats with { Sections = [Burst2] } },
            _ => full,
        });
        panel.Alone = width > StatsPanel.Widest;
        if (name.StartsWith("76", StringComparison.Ordinal))
        {
            Click(Button(panel, "Skills used: 0:08"));
        }
        if (name.StartsWith("75", StringComparison.Ordinal))
        {
            Click(Button(panel, "Stats settings"));
        }

        var pixels = Render(panel, name, width);

        Assert.True(pixels.Distinct().Count() > 50); // text and pictures, not an empty box
    });

    [Fact]
    public void The_numbers_are_there_in_plain_words() => StaThread.Run(() =>
    {
        var panel = Open(InventedStats.Full());
        panel.Alone = true;

        Assert.Superset(new HashSet<string>
        {
            "DPS", "4.5T/s", "Damage", "1,286.4T", "Time", "4:46", "Share of the fight", "100%",
            "Origin bursts", "31%", "Normal bursts", "21%", "Minis", "8%", "Burst or mini", "≥ 6%", "Normal", "27%",
            "Burst 1 (Origin)", "231.8T", "Mini 1", "Burst or mini 1", "≥ 78.2T", "30 s", "7.7T/s", "All bursts, whole", "First 24 s + 14 s",
            "Off cooldown", "From skips", "Not seen directly", "17 / 7 / 0", "Duration", "Damage during it", "DPS during it", "9.9T/s", "0:30",
        }, Texts(panel).ToHashSet());
        Assert.DoesNotContain(Texts(panel), t => t.StartsWith("Damage read for", StringComparison.Ordinal)); // nearly all of it was
        Assert.Equal("0:05 to 0:35, 15% below best. Click to highlight it on the graph and see it alone.", Button(panel, "Burst 1 (Origin), 0:05 to 0:35").ToolTip);

        panel.Alone = false; // the same beside the graph, with shorter heads
        Assert.Superset(new HashSet<string> { "Origin bursts", "31%", "Burst 1 (Origin)", "30 s, 7.7T/s", "17 / 7 / 0", "Duration", "0:30" }, Texts(panel).ToHashSet());
    });

    [Fact]
    public void The_box_picks_the_buff_whose_times_are_told() => StaThread.Run(() =>
    {
        var full = InventedStats.Full();
        var panel = Open(full);
        var picked = new List<string>();
        panel.BuffPicked += picked.Add;
        var box = Choice(panel, "Buff to show");
        Assert.Equal(full.Whole.Buffs.Select(b => b.Id), box.Items.Cast<StatsPick>().Select(p => p.Id));
        Assert.Equal("charge-3", ((StatsPick)box.SelectedItem).Id); // Ring of Restraint until something is picked
        Assert.Superset(new HashSet<string> { "Buff", "296.4T", "143.2T" }, Texts(panel).ToHashSet());

        box.SelectedIndex = 0; // the bind
        Assert.Equal([""], picked);
        Assert.Contains("104.2T", Texts(panel));
        Assert.DoesNotContain("143.2T", Texts(panel));

        panel.Show(full with { Buff = "fatal" }); // as remembered
        Assert.Equal("fatal", ((StatsPick)box.SelectedItem).Id);
        Assert.Contains("610.2T", Texts(panel));
        panel.Show(full with { Buff = "fatal", Stats = full.Stats with { Sections = [Burst2], Details = [] } });
        Assert.Contains("It wasn't up in this section.", Texts(panel));
        panel.Show(full with { Buff = "not-in-this-fight" });
        Assert.Equal("charge-3", ((StatsPick)box.SelectedItem).Id);
        panel.Show(InventedStats.Run());
        Assert.False(IsThere(box));
        Assert.Equal([""], picked); // only what the player did
    });

    [Fact]
    public void Nothing_is_wider_than_the_narrowest_panel() => StaThread.Run(() =>
    {
        var panel = Open(InventedStats.Full() with { Stats = InventedStats.Full().Stats with { Sections = [new Span(60, 180)] } });
        Click(Button(panel, "Skills used: 0:08"));
        Arrange(panel, new Size(StatsPanel.Narrowest, 9000));

        Assert.All(All<StatsTable>(panel).Where(IsThere), t => Assert.True(t.DesiredSize.Width <= StatsPanel.Narrowest - 24, $"{t.DesiredSize.Width}"));
        Arrange(panel, new Size(StatsPanel.Narrowest, 500)); // with a scroll bar
        Assert.Equal([], All<TextBlock>(panel).Where(t => IsThere(t) && Theme.TrimmedText.IsCut(t)).Select(t => $"{t.Text} in {t.ActualWidth:0}, wants {Wants(t):0}"));
    });

    [Fact]
    public void What_is_not_known_or_not_chosen_shows_no_zeros() => StaThread.Run(() =>
    {
        var panel = Open(InventedStats.Little());
        var texts = Texts(panel);

        Assert.Contains("Damage read for 41% of the fight. The numbers are of the part that was read.", texts);
        Assert.Contains("≥ 190.2T", texts);
        Assert.DoesNotContain("Origin", texts);
        Assert.DoesNotContain("Boss HP lost", texts);
        Assert.DoesNotContain("From skips", texts);
        Assert.DoesNotContain("0T", texts);
        Assert.DoesNotContain("0 / 0 / 9", texts);
        Assert.Contains(texts, t => t.StartsWith("Which uses came from skips isn't known", StringComparison.Ordinal));

        panel.Show(InventedStats.Run());
        Assert.Contains("No skill was recorded in this fight.", Texts(panel));
    });

    [Fact]
    public void A_section_can_be_watched_once_a_recording_is_linked() => StaThread.Run(() =>
    {
        var full = InventedStats.Full();
        full = full with { Stats = full.Stats with { Sections = [Burst2], ReadShare = 0.5 } };
        var panel = Open(full);
        var watched = new List<double>();
        panel.WatchWanted += watched.Add;
        var watch = All<Button>(panel).Single(b => Equals(b.Content, "Watch in recording"));
        Assert.False(IsThere(watch));
        Assert.Contains(Texts(panel), t => t.StartsWith("Damage read for 50% of the section.", StringComparison.Ordinal));

        panel.Show(full with { Fight = full.Fight with { Recording = @"C:\nowhere\fight.mp4" } });
        Assert.True(IsThere(watch));
        Click(watch);

        Assert.Equal([126d], watched);
    });

    [Fact]
    public void Choices_are_told_and_showing_a_fight_tells_none() => StaThread.Run(() =>
    {
        var told = new List<StatChoices>();
        var page = InventedStats.Little();
        var panel = Open(page);
        panel.ChoicesChanged += told.Add;
        Assert.DoesNotContain(All<ComboBox>(panel), b => Name(b) == "Origin skill");
        Click(Button(panel, "Stats settings"));
        var (origin, ror) = (Choice(panel, "Origin skill"), Choice(panel, "Ring of Restraint"));
        var (before, lasts) = (Number(panel, "Seconds before the burst"), Number(panel, "Seconds Ring of Restraint lasts"));
        Assert.True(IsThere(origin));
        Assert.Equal((false, false), (IsThere(before), IsThere(lasts)));
        Assert.Equal("Not chosen", origin.SelectedItem.ToString());

        origin.SelectedIndex = 1;
        before.Value = 5;
        ror.SelectedItem = ror.Items.Cast<StatsPick>().Single(p => p.Id == "skill-notifier-2");
        Assert.True(IsThere(lasts));
        ror.SelectedItem = ror.Items.Cast<StatsPick>().Single(p => p.Id == "fatal");
        Assert.False(IsThere(lasts)); // a buff's time is read
        origin.SelectedIndex = 0;

        Assert.Equal(5, told.Distinct().Count());
        Assert.Equal((5, "skill-notifier-2"), (told[2].OriginBefore, told[2].Ror));
        Assert.Equal((null, "fatal", 15), (told[4].Origin, told[4].Ror, told[4].RorSeconds));
        Assert.Null(page.Choices.Ror);

        panel.Show(InventedStats.Full());
        panel.Show(InventedStats.Run() with { SkillIds = [] });

        Assert.Equal(5, told.Count);
        Assert.Equal("charge-3", ((StatsPick)ror.SelectedItem).Id); // chosen, though this fight doesn't have it
        Assert.True(IsThere(origin)); // the settings stay open
        panel.Alone = true; // to another window
        Assert.Null(panel.Card.About);
        Click(Button(panel, "Stats settings"));
        Assert.True(IsThere(origin));
        Click(Button(panel, "Close"));
        Assert.Null(panel.Card.About);
    });

    [Fact]
    public void The_first_seconds_are_set_and_shown_instead_of_whole_bursts() => StaThread.Run(() =>
    {
        var full = InventedStats.Full();
        var panel = Open(full);
        var wanted = new List<(bool, double, double)>();
        panel.FirstWanted += (on, origin, first) => wanted.Add((on, origin, first));
        var box = All<CheckBox>(panel).Single(b => Name(b) == "Only the first seconds of each burst");
        var (origin, first) = (Number(panel, "First seconds of Origin bursts"), Number(panel, "First seconds of bursts"));
        string? Shown() => All<Border>(panel).Where(b => AutomationProperties.GetItemStatus(b) == "Shown in the list").Select(Name).SingleOrDefault();
        Assert.Equal((false, 24, 14, "All bursts, whole"), (box.IsChecked, origin.Value, first.Value, Shown()));
        // Both totals are always there.
        Assert.Superset(new HashSet<string> { "674.1T", "52%", "1:30, 7.5T/s", "First 24 s + 14 s", "481T", "37%", "1:02, 7.8T/s", "231.8T", "30 s, 7.7T/s" }, Texts(panel).ToHashSet());

        box.IsChecked = true;
        box.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
        origin.Value = 20;
        first.Value = 10;
        Assert.Equal([(true, 24, 14), (true, 20, 14), (true, 20, 10)], wanted);

        panel.Show(full with { First = true });
        Assert.Equal("First 24 s + 14 s", Shown());
        Assert.Superset(new HashSet<string> { "190T", "24 of 30 s, 7.9T/s", "78T", "14 of 20 s, 5.6T/s", "All Origin bursts", "333T", "48 s of 1:00, 6.9T/s" }, Texts(panel).ToHashSet());
        Assert.DoesNotContain("231.8T", Texts(panel));

        // Only mini bursts are counted: they are in no total. Then a fight without Origin has one number.
        panel.Show(full with { First = true, Stats = full.Stats with { Bursts = [full.Stats.Bursts[1]], AllBursts = null } });
        Assert.Null(Shown());
        Assert.DoesNotContain("All bursts, whole", Texts(panel));
        panel.Show(InventedStats.Little());
        Assert.Equal((false, true), (IsThere(origin), IsThere(first)));
        Assert.Equal(3, wanted.Count); // only what the player did
    });

    [Fact]
    public void A_section_after_a_bursts_first_seconds_has_none_of_them() => StaThread.Run(() =>
    {
        var full = InventedStats.Full();
        var cut = full.Stats.Bursts[2] with { Start = new BurstStart(0, new Amount(0, Certainty.Exact), null) };
        var panel = Open(full with { First = true, Stats = full.Stats with { Bursts = [cut], Sections = [new Span(145, 180)] } });

        Assert.Contains("after its first seconds", Texts(panel));
        Assert.DoesNotContain(Texts(panel), t => t.StartsWith("0 of", StringComparison.Ordinal));
    });

    [Fact]
    public void Lengths_of_first_seconds_say_what_they_are_of()
    {
        Assert.Equal(("14 of 33 s", "all 11 s", "38 s of 1:01", "1:10 of 2:45"),
            (StatsText.Lasted(14, 33.3), StatsText.Lasted(11.4, 11.4), StatsText.Lasted(38, 61.4), StatsText.Lasted(70, 165.1)));
        Assert.Equal("all 14 s", StatsText.Lasted(14, 14.3)); // not "14 of 14 s"
    }

    [Fact]
    public void An_end_that_was_not_seen_is_said_in_full_beside_the_name_or_under_it() => StaThread.Run(() =>
    {
        var full = InventedStats.Full();
        var stats = full.Stats with { Bursts = [full.Stats.Bursts[0] with { Unseen = "why" }, .. full.Stats.Bursts.Skip(1)] };
        var panel = Open(full with { Whole = stats, Stats = stats });
        TextBlock Of(string text) => All<TextBlock>(panel).First(t => t.Text == text);
        Point At(string text) => Of(text).TranslatePoint(default, panel);
        Arrange(panel, new Size(StatsPanel.Narrowest, 3000));
        Assert.True(At("(end not seen)").Y > At("Burst 1 (Origin)").Y + 8);
        Assert.Equal("why", Of("(end not seen)").ToolTip);
        Assert.False(Theme.TrimmedText.IsCut(Of("(end not seen)")));

        panel.Alone = true;
        Arrange(panel, new Size(1040, 900));
        Assert.Equal(At("Burst 1 (Origin)").Y, At("(end not seen)").Y, 3.0);
        Assert.True(At("(end not seen)").X > At("Burst 1 (Origin)").X + Of("Burst 1 (Origin)").ActualWidth);
    });

    [Fact]
    public void A_wide_window_has_the_bursts_and_the_buff_side_by_side_over_the_skills() => StaThread.Run(() =>
    {
        var panel = Open(InventedStats.Full());
        Point At(string text) => All<TextBlock>(panel).First(t => t.Text == text).TranslatePoint(default, panel);
        panel.Alone = true;
        Arrange(panel, new Size(1040, 900));
        Assert.True(At("Buff").X > At("Bursts").X + 100 && Math.Abs(At("Buff").Y - At("Bursts").Y) < 12);
        Assert.True(At("Skills").Y > At("Buff").Y + 100 && At("Skills").X == At("Bursts").X);
        Assert.Contains("Up at", Texts(panel));
        Assert.DoesNotContain("DPS during it", Texts(panel)); // in the table
        Arrange(panel, new Size(500, 1500));
        Assert.True(At("Buff").Y > At("Skills").Y + 100 && At("Skills").X == At("Buff").X);
        Arrange(panel, new Size(420, 1500)); // as small as the window goes
        Assert.Equal([], All<TextBlock>(panel).Where(t => IsThere(t) && Theme.TrimmedText.IsCut(t)).Select(t => t.Text));
        Assert.All(All<StatsTable>(panel).Where(IsThere), t => Assert.True(t.DesiredSize.Width <= 420 - 28, $"{t.DesiredSize.Width}"));
    });

    [Fact]
    public void Time_without_damage_is_switched_and_its_length_is_said() => StaThread.Run(() =>
    {
        var full = InventedStats.Full();
        var panel = Open(full);
        var wanted = new List<bool>();
        panel.LeaveOutWanted += wanted.Add;
        var box = All<CheckBox>(panel).Single(b => Name(b) == "Leave out time without damage");
        Assert.Equal((true, true), (box.IsChecked, box.IsEnabled));
        var says = All<TextBlock>(panel).Single(t => Said(t).StartsWith("Leave out", StringComparison.Ordinal));
        Assert.EndsWith("(1:14)", Said(says));

        box.IsChecked = false;
        box.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
        Assert.Equal([false], wanted);
        panel.Show(full with { Counting = new(LeaveOut: false) });
        Assert.False(box.IsChecked);
        Assert.EndsWith("(1:14)", Said(says));

        panel.Show(full with { Stats = full.Stats with { WithoutDamage = 0 } });
        Assert.Equal((true, false), (box.IsChecked, box.IsEnabled));
        Assert.EndsWith("(none in this fight)", Said(says));
        panel.Show(full with { Whole = full.Whole with { Damage = null } });
        Assert.False(IsThere(box)); // nobody can tell
        Assert.Equal([false], wanted);

        static string Said(TextBlock text) => string.Concat(text.Inlines.OfType<System.Windows.Documents.Run>().Select(r => r.Text)).Replace('\u00A0', ' ');
    });

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Kinds_of_parts_are_switched_on_and_off(bool alone) => StaThread.Run(() =>
    {
        var full = InventedStats.Full();
        var panel = Open(full);
        panel.Alone = alone;
        var wanted = new List<PartKinds>();
        panel.KindsWanted += wanted.Add;
        string[] names = ["Overall", "Origin bursts", "Normal bursts", "Minis", "Burst or mini", "Normal"];
        List<string> On() => [.. names.Where(n => AutomationProperties.GetItemStatus(Button(panel, n)) == "On")];
        Assert.Equal(names, On()); // overall fills in all of them

        Click(Button(panel, "Overall"));
        Click(Button(panel, "Minis"));
        panel.Show(Only(full, PartKinds.None));
        Assert.Empty(On());
        Assert.Contains("Nothing selected. Choose what to count above.", Texts(panel));
        Assert.DoesNotContain("Skills", Texts(panel));
        Assert.False(IsShown(panel, "Bursts"));
        Assert.False(IsThere(Choice(panel, "Buff to show")));
        Assert.Contains("31%", Texts(panel)); // what each kind did still shows
        Click(Button(panel, "Overall"));
        Click(Button(panel, "Origin bursts"));
        panel.Show(Only(full, PartKinds.Origin | PartKinds.Mini));
        Assert.Equal(["Origin bursts", "Minis"], On());
        Assert.Contains("All Origin bursts", Texts(panel));
        Assert.Equal(3, Parts(panel).Count);
        Click(Button(panel, "Overall")); // some are off: all on

        Assert.Equal([PartKinds.None, PartKinds.All & ~PartKinds.Mini, PartKinds.All, PartKinds.Origin, PartKinds.All], wanted);

        panel.Show(InventedStats.Little()); // no skill is Origin
        Assert.DoesNotContain(All<Button>(panel), b => Name(b) is "Origin bursts" or "Normal bursts");
        Assert.Equal("On", AutomationProperties.GetItemStatus(Button(panel, "Bursts")));
        Assert.False(Button(panel, "Minis").IsEnabled);
    });

    [Fact]
    public void A_highlighted_section_is_said_and_a_burst_can_be_one() => StaThread.Run(() =>
    {
        var full = InventedStats.Full();
        var panel = Open(full);
        panel.Alone = true;
        var wanted = new List<Span?>();
        panel.SectionWanted += wanted.Add;
        Click(Button(panel, "Burst 2, 2:06 to 2:36"));
        Assert.DoesNotContain(Texts(panel), t => t.EndsWith("highlighted on the graph", StringComparison.Ordinal));

        panel.Show(full with { Stats = full.Stats with { Sections = [new Span(60, 180)] } });
        Assert.Contains("Only 1:00 to 3:00, highlighted on the graph", Texts(panel));
        Assert.Contains("Share of the section", Texts(panel));
        Assert.Equal("On", AutomationProperties.GetItemStatus(Button(panel, "Whole section")));

        panel.Show(full with { Stats = full.Stats with { Sections = [Burst2] } });
        Assert.Contains("Only Burst 2, 2:06 to 2:36, highlighted on the graph", Texts(panel));
        Click(Button(panel, "Burst 2, 2:06 to 2:36")); // lets it go
        Click(All<Button>(panel).Single(b => Equals(b.Content, "Whole fight")));

        Assert.Equal([Burst2, null, null], wanted);
    });

    [Fact]
    public void Each_time_of_the_buff_opens_for_the_skills_used_in_it() => StaThread.Run(() =>
    {
        var full = InventedStats.Full();
        var panel = Open(full);
        panel.Alone = true;
        bool IsUsed(string what) => All<StackPanel>(panel).Any(p => p.ToolTip as string == what && IsThere(p));
        Assert.Superset(new HashSet<string> { "296.4T", "All times together", "0:08", "143.2T" }, Texts(panel).ToHashSet());
        Assert.False(IsUsed("Quick Slash, used 3 times, 1 from skips"));

        Click(Button(panel, "Skills used: 0:08"));
        Assert.True(IsUsed("Quick Slash, used 3 times, 1 from skips"));
        Click(Button(panel, "Skills used: All times together"));
        Assert.True(IsUsed("Quick Slash, used 5 times, 2 from skips"));
        panel.Show(full); // stays open
        Assert.True(IsUsed("Quick Slash, used 3 times, 1 from skips"));
        Click(Button(panel, "Skills used: 0:08"));
        Assert.False(IsUsed("Quick Slash, used 3 times, 1 from skips"));
    });

    [Fact]
    public void The_place_on_the_page_stays_with_another_fight() => StaThread.Run(() =>
    {
        var panel = Open(InventedStats.Full());
        var size = new Size(StatsPanel.Widest, 300);
        Arrange(panel, size);
        var scroller = All<ScrollViewer>(panel).First();
        scroller.ScrollToVerticalOffset(100);
        Arrange(panel, size);

        panel.Show(InventedStats.Little());
        Arrange(panel, size);

        Assert.Equal(100, scroller.VerticalOffset);
    });

    [Fact]
    public void Numbers_are_written_as_they_are_known()
    {
        Assert.Null(StatsText.Unread(0.96));
        Assert.StartsWith("Damage read for 94% of the fight.", StatsText.Unread(0.9499));
        Assert.Equal("The damage wasn't read in this section.", StatsText.Unread(0, "section"));
        Assert.Equal(("<1%", "0%"), (StatsText.Share(0.001), StatsText.Share(0)));
        Assert.Equal(("–", "", "Best", "<1% below best"),
            (StatsText.AgainstBest(null, false), StatsText.AgainstBest(0, true), StatsText.AgainstBest(0, false), StatsText.AgainstBest(0.002, false)));
    }

    // As the graph shows it with only some kinds of parts on; the numbers of skills and buffs stay.
    private static StatsPage Only(StatsPage page, PartKinds kinds)
    {
        var whole = page.Whole;
        bool IsIn(FightPart part) => (PartKind.Of(part, whole) & kinds) != 0;
        return page with
        {
            Within = whole, Kinds = kinds,
            Stats = kinds == PartKinds.None ? FightStats.Nothing : whole with
            {
                Sections = PartKind.Times(whole, kinds), Parts = [.. whole.Parts.Where(IsIn)], Bursts = [.. whole.Bursts.Where(b => (PartKind.Of(b) & kinds) != 0)],
                Damage = FightStats.Sum(whole.Parts.Where(IsIn).Select(p => p.Damage)), Length = whole.Parts.Where(IsIn).Sum(p => p.Time.Seconds),
            },
        };
    }

    private static double Wants(TextBlock text)
    {
        var free = new TextBlock { Text = text.Text, FontSize = text.FontSize, FontWeight = text.FontWeight, FontFamily = text.FontFamily };
        free.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        return free.DesiredSize.Width;
    }

    internal static StatsPanel Open(StatsPage page, ISkillLooks looks)
    {
        var panel = new StatsPanel(looks);
        panel.Resources.MergedDictionaries.Add(new ResourceDictionary { Source = new Uri("/MapleOverlay;component/Theme/Theme.xaml", UriKind.Relative) });
        panel.SetResourceReference(System.Windows.Documents.TextElement.ForegroundProperty, "Theme.Text");
        panel.Show(page);
        return panel;
    }

    private static StatsPanel Open(StatsPage page)
    {
        var images = new FakeTemplateImages();
        foreach (var (id, picture) in InventedFights.Pictures)
        {
            images.Set(id, picture);
        }
        return Open(page, new SkillLooks(images));
    }

    private static void Arrange(FrameworkElement root, Size size)
    {
        root.Measure(size);
        root.Arrange(new Rect(size));
        root.UpdateLayout();
        System.Windows.Threading.Dispatcher.CurrentDispatcher.Invoke(() => { }, System.Windows.Threading.DispatcherPriority.ApplicationIdle);
    }

    // As tall as the whole page.
    internal static int[] Render(StatsPanel panel, string name, double width)
    {
        const double Head = 60;
        Arrange(panel, new Size(width, 9000)); // no scroll bar takes room
        var size = new Size(width, Math.Ceiling(((FrameworkElement)All<ScrollViewer>(panel).First().Content).ActualHeight + Head));
        Arrange(panel, size);
        var picture = new RenderTargetBitmap((int)size.Width * 2, (int)size.Height * 2, 192, 192, PixelFormats.Pbgra32);
        picture.Render(panel);
        if (Environment.GetEnvironmentVariable("MAPLEOVERLAY_RENDER_DIR") is { Length: > 0 } folder)
        {
            Directory.CreateDirectory(folder);
            var png = new PngBitmapEncoder { Frames = { BitmapFrame.Create(picture) } };
            using var file = File.Create(Path.Combine(folder, $"{name}.png"));
            png.Save(file);
        }
        var pixels = new int[picture.PixelWidth * picture.PixelHeight];
        picture.CopyPixels(pixels, picture.PixelWidth * 4, 0);
        return pixels;
    }

    private static void Click(Button button) => button.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));

    private static string Name(DependencyObject element) => AutomationProperties.GetName(element);

    private static Button Button(DependencyObject from, string name) => All<Button>(from).Single(b => Name(b) == name);

    private static ComboBox Choice(DependencyObject from, string name) => All<ComboBox>(from).Single(b => Name(b) == name);

    private static NumberBox Number(DependencyObject from, string name) => All<NumberBox>(from).Single(b => Name(b) == name);

    /// <summary>The listed parts, by the names of their lines.</summary>
    private static List<string> Parts(DependencyObject from) => [.. All<Button>(from).Select(Name).Where(n => n.Contains(" to ", StringComparison.Ordinal))];

    private static bool IsShown(DependencyObject from, string text) => All<TextBlock>(from).Any(t => t.Text == text && IsThere(t));

    // Nothing it is in is folded away; there is no window that would make it visible.
    private static bool IsThere(DependencyObject? element)
    {
        for (; element is not null; element = LogicalTreeHelper.GetParent(element))
        {
            if (element is UIElement { Visibility: not Visibility.Visible })
            {
                return false;
            }
        }
        return true;
    }

    private static List<string> Texts(DependencyObject from) => [.. All<TextBlock>(from).Select(t => t.Text)];

    private static IEnumerable<T> All<T>(DependencyObject from) =>
        LogicalTreeHelper.GetChildren(from).OfType<DependencyObject>()
            .SelectMany(child => (child is T match ? new[] { match } : []).Concat(All<T>(child)));
}
