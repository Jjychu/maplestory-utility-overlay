using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using MapleOverlay.Features.Common;
using MapleOverlay.Features.DamageGraph;
using MapleOverlay.Features.DamageGraph.Graph;
using MapleOverlay.Features.DamageGraph.Stats;
using MapleOverlay.TestSupport;

namespace MapleOverlay.App.Tests.DamageGraph;

/// <summary>
/// The statistics window with made-up numbers and the app's theme. With MAPLEOVERLAY_RENDER_DIR set, its pictures are also
/// saved there.
/// </summary>
public class StatsWindowTests
{
    [Theory]
    [InlineData("70-stats", 760)]
    [InlineData("71-stats-little", 760)]
    [InlineData("72-stats-narrow", 520)]
    [InlineData("73-stats-wide", 1200)]
    [InlineData("75-stats-narrowest", 500)]
    [InlineData("74-stats-run", 760)]
    public void The_page_is_drawn(string name, double width) => StaThread.Run(() =>
    {
        var window = Open(name switch { "71-stats-little" => InventedStats.Little(), "74-stats-run" => InventedStats.Run(), _ => InventedStats.Full() });
        if (width == 760)
        {
            All<Button>(window).Where(b => Name(b).StartsWith("Burst 2,", StringComparison.Ordinal)).ToList().ForEach(Click);
        }

        var pixels = Render(window, name, width);

        Assert.True(pixels.Distinct().Count() > 50); // text and bars, not an empty box
        window.Close();
    });

    [Fact]
    public void It_says_which_fight_it_is_and_how_much_was_read() => StaThread.Run(() =>
    {
        var window = Open(InventedStats.Full());

        Assert.StartsWith("Stats: Boss fight, Fri 2 Jan 2026", window.Title);
        Assert.Contains(Texts(window), t => t.EndsWith("Recorded on Hero", StringComparison.Ordinal));
        Assert.Contains("Damage read for 96% of the fight.", Texts(window));
        Assert.Equal("Pink Bean", Boss(window).Text);

        window.Show(InventedStats.Little());

        Assert.Contains("Damage read for 41% of the fight. The numbers are of the part that was read.", Texts(window));
        Assert.Equal("", Boss(window).Text);

        window.Show(InventedStats.Run());

        Assert.StartsWith("Stats: Run without a boss", window.Title);
        Assert.DoesNotContain(Texts(window), t => t.Contains("Recorded on"));
        Assert.Equal(Visibility.Collapsed, ((UIElement)Boss(window).Parent).Visibility);
        window.Close();
    });

    [Fact]
    public void The_numbers_are_there_in_plain_words() => StaThread.Run(() =>
    {
        var window = Open(InventedStats.Full());

        Assert.Superset(new HashSet<string>
        {
            "5.4T/s", "3:57 of doing damage", "4.9T/s", "1,286.4T", "4:46", "52%", "3.1× your normal",
            "Without Origin", "15% below your best", "Best", "≥ 78.2T", "7 of 10 s", "8.2 s", "1.8 s after ready", "about 2", "none", "Off cooldown", "From skips", "17",
        }, Texts(window).ToHashSet());
        Assert.Contains("without phase changes", All<Border>(window).Select(b => b.ToolTip).OfType<string>().Single(t => t.Contains("do count in it")));
        window.Close();
    });

    [Fact]
    public void What_is_not_known_or_not_chosen_shows_no_zeros() => StaThread.Run(() =>
    {
        var window = Open(InventedStats.Little());
        var texts = Texts(window);

        Assert.DoesNotContain("Origin", texts);
        Assert.DoesNotContain("Boss HP lost", texts);
        Assert.DoesNotContain("Average delay", texts);
        Assert.DoesNotContain("From skips", texts);
        Assert.DoesNotContain("0T", texts);
        Assert.DoesNotContain("Damage during it", texts);
        Assert.Contains("Total damage, at least", texts);
        Assert.Contains("Skips, delay and missed uses need a fight recorded from now on.", texts);
        Assert.Contains("No bind was recorded in this fight.", texts);

        window.Show(InventedStats.Run());

        Assert.Contains("No burst was recorded in this fight.", Texts(window));
        Assert.Contains("It wasn't used in this fight.", Texts(window));
        window.Close();
    });

    [Fact]
    public void A_time_is_shown_on_the_graph_and_let_go_by_a_second_click_or_another_fight() => StaThread.Run(() =>
    {
        var window = Open(InventedStats.Full());
        var pointed = new List<Span?>();
        window.Pointed += pointed.Add;
        var burst = Time(window, "Burst 2, 2:06 – 2:36");

        Click(burst);
        Assert.Equal("Shown on the graph", AutomationProperties.GetItemStatus(burst));
        Click(burst);
        Assert.Equal("", AutomationProperties.GetItemStatus(burst));
        Click(Time(window, "Longest time without damage, 1:38 – 1:46"));
        window.Show(InventedStats.Full());
        Assert.Equal("Shown on the graph", AutomationProperties.GetItemStatus(Time(window, "Longest time without damage, 1:38 – 1:46")));
        window.Show(InventedStats.Little());

        Assert.Equal([new Span(126, 156), null, new Span(98, 106.2), null], pointed);
        window.Close();
        Assert.Equal(4, pointed.Count);
    });

    [Fact]
    public void Choices_are_told_and_showing_a_fight_tells_none() => StaThread.Run(() =>
    {
        var told = new List<StatChoices>();
        var page = InventedStats.Little();
        var window = Open(page);
        window.ChoicesChanged += told.Add;
        var (origin, ror) = (Choice(window, "Origin skill"), Choice(window, "Ring of Restraint"));
        var (before, lasts) = (Number(window, "Seconds before the burst"), Number(window, "Seconds Ring of Restraint lasts"));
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

        window.Show(InventedStats.Full());
        window.Show(InventedStats.Run() with { SkillIds = [] });

        Assert.Equal(5, told.Count);
        Assert.Equal("charge-3", ((StatsPick)ror.SelectedItem).Id); // chosen, though this fight doesn't have it
        window.Close();
    });

    [Fact]
    public void The_boss_is_named_by_typing_or_from_the_names_used_before() => StaThread.Run(() =>
    {
        var named = new List<string?>();
        var window = Open(InventedStats.Little());
        window.BossNamed += named.Add;

        ((MenuItem)window.BossMenu()[1]).RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
        Assert.Equal("Slime King", Boss(window).Text);
        Leave(Boss(window)); // nothing changed
        Boss(window).Text = "  ";
        Leave(Boss(window));
        Boss(window).Text = " Zakum ";
        window.Close();

        Assert.Equal(["Slime King", null, "Zakum"], named);
    });

    [Fact]
    public void Only_these_groups_are_there() => StaThread.Run(() =>
    {
        var window = Open(InventedStats.Full());

        Assert.Equal(["Overview", "Burst", "Skills used in each part", "Bind", "Ring of Restraint", "Skills and wasted time"], All<Expander>(window).Select(Name));
        Assert.DoesNotContain(Texts(window), t => t.StartsWith("Best 30", StringComparison.Ordinal));
        window.Close();
    });

    [Fact]
    public void Folded_groups_and_the_place_on_the_page_stay_with_another_fight() => StaThread.Run(() =>
    {
        var window = Open(InventedStats.Full());
        var burst = Group(window, "Burst");
        burst.IsExpanded = false;
        Arrange(window, new Size(760, 500));
        var scroller = All<ScrollViewer>(window).First();
        scroller.ScrollToVerticalOffset(150);
        Arrange(window, new Size(760, 500));

        window.Show(InventedStats.Little());
        Arrange(window, new Size(760, 500));

        Assert.Same(burst, Group(window, "Burst"));
        Assert.False(burst.IsExpanded);
        Assert.Equal(150, scroller.VerticalOffset);
        window.Close();
    });

    [Theory]
    [InlineData(760, 0)]
    [InlineData(520, 2)]
    [InlineData(500, 3)]
    public void Without_room_some_columns_go_under_their_row(double width, int folded) => StaThread.Run(() =>
    {
        var window = Open(InventedStats.Full());
        Arrange(window, new Size(width, 2400));

        Assert.Equal(folded, All<StatsTable>(window).Count(t => t.Folded));
        window.Close();
    });

    [Fact]
    public void Uses_that_are_neither_off_cooldown_nor_from_a_skip_are_told()
    {
        Assert.Null(StatsText.Unsplit(new("a", 5, 0, null, null) { OffCooldown = 3, FromSkips = 2 }));
        Assert.StartsWith("For 2 more uses", StatsText.Unsplit(new("a", 7, 0, null, null) { OffCooldown = 3, FromSkips = 2 }));
        Assert.Equal("This skill wasn't seen coming ready.", StatsText.Unsplit(new("a", 7, 0, null, null)));
    }

    [Fact]
    public void One_part_alone_can_be_asked_for_and_the_whole_fight_again() => StaThread.Run(() =>
    {
        var window = Open(InventedStats.Full());
        var chosen = new List<Span?>();
        window.SectionChosen += chosen.Add;
        var back = All<Button>(window).Single(b => Equals(b.Content, "Whole fight"));
        Assert.Equal(Visibility.Collapsed, back.Visibility);
        Assert.Contains("For one section alone, drag over the chart with the right mouse button.", Texts(window));
        Assert.Contains("No skill used", Texts(window));
        Assert.Contains("(2 skips)", Texts(window));
        Assert.Contains(All<StackPanel>(window), p => p.ToolTip is "Quick Slash, used 5 times, 2 from skips");

        Click(All<Button>(window).Single(b => Name(b) == "Only Mini burst 1"));
        var part = new Span(64, 84);
        var full = InventedStats.Full();
        window.Show(full with { Stats = full.Stats with { Section = part } });

        Assert.Contains("Only 1:04 – 1:24 of the fight", Texts(window));
        Assert.Contains("Section length", Texts(window));
        Assert.Contains("Damage read for 96% of the section.", Texts(window));
        Assert.DoesNotContain(All<Button>(window), b => Name(b) == "Only Mini burst 1");
        Assert.Equal(Visibility.Visible, back.Visibility);
        Click(back);
        Assert.Equal([part, null], chosen);
        window.Close();
    });

    [Fact]
    public void Numbers_are_written_as_they_are_known()
    {
        Assert.Equal("Damage read for 99% of the fight.", StatsText.Read(0.999));
        Assert.Equal("The damage wasn't read in this fight.", StatsText.Read(0));
        Assert.Equal(("<1%", "0%"), (StatsText.Share(0.001), StatsText.Share(0)));
        Assert.Equal(("–", "", "Best"), (StatsText.AgainstBest(null, false), StatsText.AgainstBest(0, true), StatsText.AgainstBest(0, false)));
    }

    private static StatsWindow Open(StatsPage page)
    {
        var images = new FakeTemplateImages();
        foreach (var (id, picture) in InventedFights.Pictures)
        {
            images.Set(id, picture);
        }
        var window = new StatsWindow(new SkillLooks(images));
        window.Resources.MergedDictionaries.Add(new ResourceDictionary { Source = new Uri("/MapleOverlay;component/Theme/Theme.xaml", UriKind.Relative) });
        window.SetResourceReference(FrameworkElement.StyleProperty, "DarkWindow");
        window.Show(page);
        return window;
    }

    private static void Arrange(Window window, Size size)
    {
        var root = (FrameworkElement)window.Content;
        root.Measure(size);
        root.Arrange(new Rect(size));
        root.UpdateLayout();
        System.Windows.Threading.Dispatcher.CurrentDispatcher.Invoke(() => { }, System.Windows.Threading.DispatcherPriority.ApplicationIdle);
    }

    // As tall as the whole page.
    private static int[] Render(StatsWindow window, string name, double width)
    {
        Arrange(window, new Size(width, 9000)); // no scroll bar takes room
        var size = new Size(width, Math.Ceiling(All<ScrollViewer>(window).First().ExtentHeight));
        Arrange(window, size);
        var picture = new RenderTargetBitmap((int)size.Width * 2, (int)size.Height * 2, 192, 192, PixelFormats.Pbgra32);
        var back = new DrawingVisual();
        using (var dc = back.RenderOpen())
        {
            dc.DrawRectangle((Brush)window.FindResource("Theme.Bg"), null, new Rect(size));
        }
        picture.Render(back);
        picture.Render((Visual)window.Content);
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

    private static void Leave(TextBox box) =>
        box.RaiseEvent(new KeyboardFocusChangedEventArgs(Keyboard.PrimaryDevice, 0, box, null) { RoutedEvent = Keyboard.LostKeyboardFocusEvent });

    private static string Name(DependencyObject element) => AutomationProperties.GetName(element);

    private static Button Time(DependencyObject from, string name) => All<Button>(from).Single(b => Name(b) == name);

    private static ComboBox Choice(DependencyObject from, string name) => All<ComboBox>(from).Single(b => Name(b) == name);

    private static NumberBox Number(DependencyObject from, string name) => All<NumberBox>(from).Single(b => Name(b) == name);

    private static bool IsThere(FrameworkElement box) => ((UIElement)box.Parent).Visibility == Visibility.Visible;

    private static TextBox Boss(DependencyObject from) => All<TextBox>(from).Single(b => Name(b) == "Boss");

    private static Expander Group(DependencyObject from, string name) => All<Expander>(from).Single(b => Name(b) == name);

    private static List<string> Texts(DependencyObject from) => [.. All<TextBlock>(from).Select(t => t.Text)];

    private static IEnumerable<T> All<T>(DependencyObject from) =>
        LogicalTreeHelper.GetChildren(from).OfType<DependencyObject>()
            .SelectMany(child => (child is T match ? new[] { match } : []).Concat(All<T>(child)));
}
