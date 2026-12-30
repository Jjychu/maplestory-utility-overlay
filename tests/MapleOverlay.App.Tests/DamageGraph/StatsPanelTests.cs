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
    [InlineData("74-stats-run", StatsPanel.Widest)]
    [InlineData("75-stats-of-one-burst", StatsPanel.Widest)]
    public void The_panel_is_drawn(string name, double width) => StaThread.Run(() =>
    {
        var full = InventedStats.Full();
        var panel = Open(name switch
        {
            "71-stats-little" => InventedStats.Little(),
            "74-stats-run" => InventedStats.Run(),
            "75-stats-of-one-burst" => full with { Picked = Burst2, Stats = full.Stats with { Section = Burst2 } },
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

        Assert.Superset(new HashSet<string>
        {
            "Active DPS", "5.4T/s", "3:57 of doing damage", "Total damage", "1,286.4T", "Length", "4:46", "In bursts", "73%",
            "Burst 1", "0:05 to 0:35", "Mini 1", "Normal 2", "Burst or mini 1", "Best", "15% below best", "≥ 78.2T", "No skill used", "(2 skips)",
            "Off cooldown", "From skips", "17", "Bind", "Ring", "Uptime", "Damage in it", "36%",
        }, Texts(panel).ToHashSet());
        Assert.Contains(All<StackPanel>(panel), p => p.ToolTip is "Quick Slash, used 5 times, 2 from skips");
        Assert.DoesNotContain(Texts(panel), t => t.StartsWith("Damage read for", StringComparison.Ordinal)); // nearly all of it was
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
        Assert.DoesNotContain("Average", Texts(panel));

        Click(Button(panel, "Only bursts"));
        Assert.Equal(["Burst 1, 0:05 to 0:35", "Burst 2, 2:06 to 2:36", "Burst 3, 4:08 to 4:38"], Parts(panel));
        Assert.Contains("224.7T", Texts(panel)); // their average
        Assert.Equal("On", AutomationProperties.GetItemStatus(Button(panel, "Only bursts")));

        panel.Show(InventedStats.Full()); // stays
        Assert.Equal(3, Parts(panel).Count);
        Click(Button(panel, "Only mini bursts"));
        Assert.Equal(["Mini 1, 1:04 to 1:24"], Parts(panel));
        Assert.DoesNotContain("Average", Texts(panel)); // of one there is no best or worst

        panel.Pick(Burst2); // picked on the graph
        Assert.Equal(9, Parts(panel).Count);
        Assert.Equal("On", AutomationProperties.GetItemStatus(Button(panel, "All parts")));
    });

    [Fact]
    public void One_part_alone_can_be_asked_for_and_the_whole_fight_again() => StaThread.Run(() =>
    {
        var full = InventedStats.Full();
        var panel = Open(full with { Picked = Burst2 });
        var wanted = new List<Span?>();
        panel.SectionWanted += wanted.Add;
        var back = All<Button>(panel).Single(b => Equals(b.Content, "Whole fight"));
        Assert.False(IsThere(back));

        Click(Button(panel, "Only Burst 2"));
        panel.Show(full with { Picked = Burst2, Stats = full.Stats with { Section = Burst2, Length = 30, ReadShare = 0.5 } });

        Assert.Contains("Only Burst 2, 2:06 to 2:36", Texts(panel));
        Assert.Contains("0:30", Texts(panel));
        Assert.Contains(Texts(panel), t => t.StartsWith("Damage read for 50% of the section.", StringComparison.Ordinal));
        Assert.Equal(9, Parts(panel).Count); // of the whole fight
        Assert.DoesNotContain(All<Button>(panel), b => Name(b) == "Only Burst 2");
        Assert.True(IsThere(back));
        Click(back);
        Assert.Equal([Burst2, null], wanted);

        panel.Show(full with { Stats = full.Stats with { Section = new Span(100, 200) } });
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
