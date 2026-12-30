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
    [InlineData("79-stats-window-one-part", 960)]
    [InlineData("80-stats-window-narrow", 500)]
    public void The_panel_is_drawn(string name, double width) => StaThread.Run(() =>
    {
        var full = InventedStats.Full();
        var panel = Open(name switch
        {
            "71-stats-little" => InventedStats.Little(),
            "74-stats-run" => InventedStats.Run(),
            "79-stats-window-one-part" => full with { Stats = full.Stats with { Sections = [Burst2] } },
            "75-stats-of-one-burst" => full with { Picked = Burst2, Stats = full.Stats with { Sections = [Burst2] } },
            _ => full with { Picked = Burst2 },
        });
        panel.Alone = width > StatsPanel.Widest;
        if (name.StartsWith("75", StringComparison.Ordinal))
        {
            Click(Button(panel, "Stats settings"));
            Click(Button(panel, "Only bursts"));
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
            "Active DPS", "5.4T/s", "3:57 of doing damage", "Total damage", "1,286.4T", "Length", "4:46", "In bursts", "73%",
            "Overall", "Burst 1 (Origin)", "0:05", "231.8T", "Mini 1", "Normal 2", "Burst or mini 1", "≥ 78.2T",
            "Off cooldown", "From skips", "17", "Bind", "Ring", "Uptime", "Damage in it", "36%",
        }, Texts(panel).ToHashSet());
        Assert.DoesNotContain(Texts(panel), t => t.StartsWith("Damage read for", StringComparison.Ordinal)); // nearly all of it was
        Assert.Equal("0:05 to 0:35, 15% below best. Click to add it or take it out.", Button(panel, "Burst 1 (Origin), 0:05 to 0:35").ToolTip);

        panel.Alone = false;
        Assert.Superset(new HashSet<string> { "Best", "−15%", "No skill used" }, Texts(panel).ToHashSet());
        Assert.Contains(All<StackPanel>(panel), p => p.ToolTip is "Quick Slash, used 5 times, 2 from skips");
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
        Assert.Superset(new HashSet<string> { "Buff", "296.4T", "Up 0:30 (12%), 9.9T/s in it", "With the bind", "All buffs" }, Texts(panel).ToHashSet());
        Assert.DoesNotContain("143.2T", Texts(panel)); // beside the graph the times are folded at first

        Click(Button(panel, "Ring: each time it was up"));
        Assert.Superset(new HashSet<string> { "0:08", "143.2T", "9.5T/s", "Burst 1 (Origin)", "Burst 2, 6 s" }, Texts(panel).ToHashSet());

        box.SelectedIndex = 0; // the bind; the times stay open
        Assert.Equal([""], picked);
        Assert.Contains("104.2T", Texts(panel));
        Assert.DoesNotContain("143.2T", Texts(panel));
        Assert.DoesNotContain("With the bind", Texts(panel));

        panel.Show(full with { Buff = "fatal" }); // as remembered
        Assert.Equal("fatal", ((StatsPick)box.SelectedItem).Id);
        Assert.True(IsThere(Button(panel, "Fatal: each time it was up")));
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
        var panel = Open(InventedStats.Full() with { Picked = Burst2 });
        Click(Button(panel, "Ring: each time it was up"));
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
        Assert.Contains(texts, t => t.StartsWith("Which uses came from skips isn't known", StringComparison.Ordinal));
        Assert.Contains("No buff or bind was recorded in this fight.", texts);

        panel.Show(InventedStats.Run());
        Assert.Contains("No skill was recorded in this fight.", Texts(panel));
        Click(Button(panel, "Only bursts"));
        Assert.Contains("No burst was recorded in this fight.", Texts(panel));
        Click(Button(panel, "Only mini bursts"));
        Assert.Contains("No mini burst was recorded in this fight.", Texts(panel));
    });

    [Fact]
    public void A_click_on_a_part_asks_for_it_and_the_picked_one_is_open() => StaThread.Run(() =>
    {
        var panel = Open(InventedStats.Full());
        var wanted = new List<Span?>();
        panel.PartWanted += wanted.Add;
        Assert.False(IsShown(panel, "Boss HP lost"));

        Click(Button(panel, "Burst 2, 2:06 to 2:36"));
        Assert.Equal([Burst2], wanted);
        Assert.False(IsShown(panel, "Boss HP lost")); // the graph says what is picked

        panel.Pick(Burst2);
        Assert.Equal("Marked on the graph", AutomationProperties.GetItemStatus(Button(panel, "Burst 2, 2:06 to 2:36")));
        Assert.True(IsShown(panel, "First 14 s"));
        Assert.True(IsShown(panel, "Boss HP lost"));
        Assert.True(IsShown(panel, "Not used"));
        Click(Button(panel, "Burst 2, 2:06 to 2:36"));
        Assert.Null(wanted[1]);

        panel.Pick(new Span(35, 64)); // a part outside bursts has no numbers of its own to open
        Assert.False(IsShown(panel, "Boss HP lost"));
        Assert.True(IsThere(Button(panel, "Only Normal 1")));
        Assert.False(IsThere(Button(panel, "Only Burst 2")));
    });

    [Fact]
    public void The_list_can_have_only_bursts_or_only_mini_bursts() => StaThread.Run(() =>
    {
        var panel = Open(InventedStats.Full());
        Assert.Equal(9, Parts(panel).Count);
        Assert.DoesNotContain("Average burst", Texts(panel));

        Click(Button(panel, "Only bursts"));
        Assert.Equal(["Burst 1 (Origin), 0:05 to 0:35", "Burst 2, 2:06 to 2:36", "Burst 3 (Origin), 4:08 to 4:38"], Parts(panel));
        Assert.Contains("224.7T", Texts(panel)); // their average
        Assert.Equal("On", AutomationProperties.GetItemStatus(Button(panel, "Only bursts")));

        panel.Show(InventedStats.Full()); // stays
        Assert.Equal(3, Parts(panel).Count);
        Click(Button(panel, "Only mini bursts"));
        Assert.Equal(["Mini 1, 1:04 to 1:24"], Parts(panel));
        Assert.DoesNotContain("Average burst", Texts(panel)); // of one there is no best or worst

        panel.Pick(Burst2); // picked on the graph
        Assert.Equal(9, Parts(panel).Count);
        Assert.Equal("On", AutomationProperties.GetItemStatus(Button(panel, "All parts")));
    });

    [Fact]
    public void One_part_alone_can_be_asked_for_and_the_whole_fight_again() => StaThread.Run(() =>
    {
        var full = InventedStats.Full();
        var panel = Open(full with { Picked = Burst2 });
        var wanted = new List<IReadOnlyList<Span>>();
        panel.SectionsWanted += wanted.Add;
        var back = All<Button>(panel).Single(b => Equals(b.Content, "Whole fight"));
        Assert.False(IsThere(back));

        Click(Button(panel, "Only Burst 2"));
        panel.Show(full with { Picked = Burst2, Stats = full.Stats with { Sections = [Burst2], Length = 30, ReadShare = 0.5 } });

        Assert.Contains("Only Burst 2, 2:06 to 2:36", Texts(panel));
        Assert.Contains("0:30", Texts(panel));
        Assert.Contains(Texts(panel), t => t.StartsWith("Damage read for 50% of the section.", StringComparison.Ordinal));
        Assert.Equal(9, Parts(panel).Count); // of the whole fight
        Assert.DoesNotContain(All<Button>(panel), b => Name(b) == "Only Burst 2");
        Assert.True(IsThere(back));
        Click(back);
        Assert.Equal([[Burst2], []], wanted);

        panel.Show(full with { Stats = full.Stats with { Sections = [new Span(100, 200)] } });
        Assert.Contains("Only 1:40 to 3:20", Texts(panel));
    });

    [Fact]
    public void A_part_can_be_watched_once_a_recording_is_linked() => StaThread.Run(() =>
    {
        var full = InventedStats.Full();
        var panel = Open(full);
        var watched = new List<double>();
        panel.WatchWanted += watched.Add;
        Assert.False(Button(panel, "Watch Burst 2 in the recording").IsEnabled);

        panel.Show(full with { Fight = full.Fight with { Recording = @"C:\nowhere\fight.mp4" } });
        Click(Button(panel, "Watch Burst 2 in the recording"));

        Assert.Equal([126d], watched);
    });

    [Fact]
    public void Choices_are_told_and_showing_a_fight_tells_none() => StaThread.Run(() =>
    {
        var told = new List<StatChoices>();
        var page = InventedStats.Little();
        var panel = Open(page);
        panel.ChoicesChanged += told.Add;
        var (origin, ror) = (Choice(panel, "Origin skill"), Choice(panel, "Ring of Restraint"));
        var (before, lasts) = (Number(panel, "Seconds before the burst"), Number(panel, "Seconds Ring of Restraint lasts"));
        Assert.False(IsThere(origin));
        Click(Button(panel, "Stats settings"));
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
    });

    [Fact]
    public void A_wide_window_of_its_own_compares_the_bursts() => StaThread.Run(() =>
    {
        const string Title = "Bursts side by side";
        var panel = Open(InventedStats.Full());
        Arrange(panel, new Size(1040, 900));
        Assert.DoesNotContain(Title, Texts(panel)); // beside the graph it stays as it is
        Assert.DoesNotContain("Average burst", Texts(panel));

        panel.Alone = true;
        Arrange(panel, new Size(StatsPanel.WideFrom - 1, 900));
        Assert.DoesNotContain(Title, Texts(panel));
        Arrange(panel, new Size(1040, 900));
        var texts = Texts(panel);
        Assert.Superset(new HashSet<string> { Title, "Average burst", "224.7T", "DPS", "9T/s", "Against best" }, texts.ToHashSet());
        Assert.DoesNotContain("Average mini", texts); // there is only one
        Point At(string text) => All<TextBlock>(panel).First(t => t.Text == text).TranslatePoint(default, panel);
        Assert.True(At("Buff").X > At("Overall").X && Math.Abs(At("Buff").Y - At("Skills").Y) < 12);
        var table = All<StatsTable>(panel).First();
        Assert.True(table.DesiredSize.Width <= 1040 - 28, $"{table.DesiredSize.Width}");

        panel.Show(InventedStats.Run());
        Assert.DoesNotContain(Title, Texts(panel)); // no burst
        panel.Show(InventedStats.Full());
        Arrange(panel, new Size(500, 900));
        Assert.DoesNotContain(Title, Texts(panel));
        Assert.True(At("Buff").Y > At("Skills").Y + 100 && At("Skills").X == At("Buff").X);
    });

    [Fact]
    public void In_a_window_the_parts_are_in_a_row_and_several_can_be_on() => StaThread.Run(() =>
    {
        var (first, mini) = (new Span(5, 35), new Span(64, 84));
        var full = InventedStats.Full();
        var panel = Open(full);
        panel.Alone = true;
        Arrange(panel, new Size(960, 900));
        var wanted = new List<IReadOnlyList<Span>>();
        panel.SectionsWanted += wanted.Add;
        string State(string name) => AutomationProperties.GetItemStatus(Button(panel, name));
        void Choose(params Span[] parts) => panel.Show(full with { Stats = full.Stats with { Sections = parts } });
        Assert.Equal(9, Parts(panel).Count);
        Assert.Equal(("On", ""), (State("Overall, the whole fight"), State("Burst 1 (Origin), 0:05 to 0:35")));
        Assert.Contains("Bursts side by side", Texts(panel));

        Click(Button(panel, "Mini 1, 1:04 to 1:24"));
        Choose(mini);
        Assert.Equal(("", "On"), (State("Overall, the whole fight"), State("Mini 1, 1:04 to 1:24")));
        Assert.True(IsShown(panel, "Boss HP lost")); // what is told of one burst alone
        Assert.DoesNotContain("Bursts side by side", Texts(panel));

        Click(Button(panel, "Burst 1 (Origin), 0:05 to 0:35")); // comes to it, in the order of time
        Choose(first, mini);
        Assert.Contains("Burst 1 (Origin) + Mini 1", Texts(panel));
        Assert.Contains("Bursts side by side", Texts(panel));
        Assert.DoesNotContain("2:06 to 2:36", Texts(panel)); // only those two

        Click(Button(panel, "All bursts"));
        Click(Button(panel, "Mini 1, 1:04 to 1:24"));
        Click(Button(panel, "Overall, the whole fight"));
        Choose(first, Burst2, new Span(248, 278));
        Assert.Equal("On", State("All bursts"));
        Click(Button(panel, "All bursts"));
        Choose(new Span(100, 200)); // dragged over the chart: no part
        Click(Button(panel, "Burst 1 (Origin), 0:05 to 0:35"));

        Assert.Equal([[mini], [first, mini], [first, mini, Burst2, new Span(248, 278)], [first], [], [], [first]], wanted);
    });

    [Fact]
    public void Bursts_with_origin_and_without_are_told_apart_and_together() => StaThread.Run(() =>
    {
        var full = InventedStats.Full();
        var panel = Open(full);
        var split = new HashSet<string> { "Origin and normal bursts", "Origin bursts", "402.8T", "26%", "Normal bursts", "271.3T", "12%", "All bursts", "674.1T", "37%" };
        Assert.Superset(split, Texts(panel).ToHashSet()); // beside the graph too

        panel.Alone = true;
        Arrange(panel, new Size(1040, 900));
        Assert.Superset(split, Texts(panel).ToHashSet());
        Assert.Contains("Average (Origin)", Texts(panel));
        Assert.DoesNotContain("Average (normal)", Texts(panel)); // there is one
        var wanted = new List<IReadOnlyList<Span>>();
        panel.SectionsWanted += wanted.Add;
        Click(Button(panel, "Origin bursts"));
        Click(Button(panel, "Normal bursts"));
        Assert.Equal([[new Span(5, 35), new Span(248, 278)], [Burst2]], wanted);

        panel.Show(InventedStats.Little() with { Fight = full.Fight }); // no skill is Origin
        Assert.DoesNotContain("Origin and normal bursts", Texts(panel));
        Assert.DoesNotContain(Parts(panel), p => p.Contains("(Origin)", StringComparison.Ordinal));
    });

    [Fact]
    public void In_a_window_the_ring_and_the_bind_have_a_button_each() => StaThread.Run(() =>
    {
        var panel = Open(InventedStats.Full());
        Assert.DoesNotContain(All<Button>(panel), b => Name(b) == "Show Bind");
        panel.Alone = true;
        Assert.Equal("On", AutomationProperties.GetItemStatus(Button(panel, "Show Ring")));
        Assert.Contains("143.2T", Texts(panel));

        Click(Button(panel, "Show Bind"));

        Assert.Equal(("", "On"), (AutomationProperties.GetItemStatus(Button(panel, "Show Ring")), AutomationProperties.GetItemStatus(Button(panel, "Show Bind"))));
        Assert.Null(((StatsPick)Choice(panel, "Buff to show").SelectedItem).Id);
        Assert.Contains("104.2T", Texts(panel));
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
    public void Uses_that_are_neither_off_cooldown_nor_from_a_skip_are_told()
    {
        Assert.Null(StatsText.Unsplit(new("a", 5, 0) { OffCooldown = 3, FromSkips = 2 }));
        Assert.StartsWith("For 2 more uses", StatsText.Unsplit(new("a", 7, 0) { OffCooldown = 3, FromSkips = 2 }));
        Assert.Equal("This skill wasn't seen coming ready.", StatsText.Unsplit(new("a", 7, 0)));
    }

    [Fact]
    public void Numbers_are_written_as_they_are_known()
    {
        Assert.Null(StatsText.Unread(0.96));
        Assert.StartsWith("Damage read for 94% of the fight.", StatsText.Unread(0.9499));
        Assert.Equal("The damage wasn't read in this section.", StatsText.Unread(0, section: true));
        Assert.Equal(("<1%", "0%"), (StatsText.Share(0.001), StatsText.Share(0)));
        Assert.Equal(("–", "", "Best", "<1% below best"),
            (StatsText.AgainstBest(null, false), StatsText.AgainstBest(0, true), StatsText.AgainstBest(0, false), StatsText.AgainstBest(0.002, false)));
    }

    private static double Wants(TextBlock text)
    {
        var free = new TextBlock { Text = text.Text, FontSize = text.FontSize, FontWeight = text.FontWeight, FontFamily = text.FontFamily };
        free.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        return free.DesiredSize.Width;
    }

    private static StatsPanel Open(StatsPage page)
    {
        var images = new FakeTemplateImages();
        foreach (var (id, picture) in InventedFights.Pictures)
        {
            images.Set(id, picture);
        }
        var panel = new StatsPanel(new SkillLooks(images));
        panel.Resources.MergedDictionaries.Add(new ResourceDictionary { Source = new Uri("/MapleOverlay;component/Theme/Theme.xaml", UriKind.Relative) });
        panel.SetResourceReference(System.Windows.Documents.TextElement.ForegroundProperty, "Theme.Text");
        panel.Show(page);
        return panel;
    }

    private static void Arrange(FrameworkElement root, Size size)
    {
        root.Measure(size);
        root.Arrange(new Rect(size));
        root.UpdateLayout();
        System.Windows.Threading.Dispatcher.CurrentDispatcher.Invoke(() => { }, System.Windows.Threading.DispatcherPriority.ApplicationIdle);
    }

    // As tall as the whole page.
    private static int[] Render(StatsPanel panel, string name, double width)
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
