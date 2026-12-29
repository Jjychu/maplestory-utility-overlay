using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using MapleOverlay.Features.DamageGraph;
using MapleOverlay.Features.DamageGraph.Graph;
using MapleOverlay.TestSupport;

namespace MapleOverlay.App.Tests.DamageGraph;

/// <summary>
/// The graph window with invented fights and the app's theme. With MAPLEOVERLAY_RENDER_DIR set, each picture is also saved there.
/// </summary>
public class FightGraphWindowTests
{
    private const int Width = 1180, Height = 740;

    public static TheoryData<string> Pictures => new(Views.Keys.ToArray());

    private static readonly Dictionary<string, (Func<SavedFight> Fight, GraphOptions Options, Action<FightGraphWindow>? Then)> Views = new()
    {
        ["1-one-phase"] = (InventedFights.OnePhase, new(), null),
        ["2-three-phases"] = (InventedFights.ThreePhases, new(), null),
        ["3-zoomed-in"] = (InventedFights.ThreePhases, new(), w => w.View.Zoom(6, 500)),
        ["4-pointing"] = (InventedFights.BusyBurst, new(), w => w.View.PointAt(24.4)),
        ["5-total-with-hp-flipped"] = (InventedFights.OnePhase, new() { FlipBossHp = true, Shown = { [GraphKeys.Total] = true } }, null),
        ["6-hp-in-own-graph"] = (InventedFights.ThreePhases, new() { SeparateBossHp = true, JoinPhases = false }, null),
        ["7-table-open"] = (InventedFights.ThreePhases, new() { TableOpen = true }, null),
        ["8-show-and-colours"] = (InventedFights.BusyBurst, new() { Shown = { [GraphKeys.Bind] = true } }, w =>
        {
            w.ShowOptions(true);
            Arrange(w);
            All<Button>(w).Single(b => Name(b) == "Colour of Boss HP").RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
        }),
        ["9-one-skill-stands-out"] = (InventedFights.BusyBurst, new(), w => w.View.Highlighted = "skill-notifier-1"),
    };

    [Theory]
    [MemberData(nameof(Pictures))]
    public void A_fight_is_drawn(string name) => StaThread.Run(() =>
    {
        var (fight, options, then) = Views[name];
        var window = Open(new Store { ["a"] = fight() }, options, _ => { });
        Arrange(window);
        then?.Invoke(window);

        var pixels = Render(window, name);

        Assert.True(pixels.Distinct().Count() > 50); // lines, text and pictures, not an empty box
        window.Close();
    });

    [Fact]
    public void Older_and_newer_step_over_files_that_cannot_be_read_and_stop_at_the_ends() => StaThread.Run(() =>
    {
        var window = Open(new Store { ["1"] = InventedFights.OnePhase(), ["2"] = null, ["3"] = InventedFights.BusyBurst() }, new(), _ => { });
        var (older, newer) = (Button(window, "‹"), Button(window, "›"));
        Assert.Equal((true, false), (older.IsEnabled, newer.IsEnabled));
        Assert.Contains(All<TextBlock>(window), t => t.Text.Contains("1:20 long"));

        older.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));

        Assert.Equal((false, true), (older.IsEnabled, newer.IsEnabled));
        Assert.Contains(All<TextBlock>(window), t => t.Text.Contains("1:52 long"));
        window.Close();
    });

    [Fact]
    public void What_is_shown_and_the_options_are_saved_at_each_change() => StaThread.Run(() =>
    {
        var saved = new List<string>();
        var options = new GraphOptions { SkillColors = InventedFights.ThreePhases().Marks.Where(m => m.Id is not null).Select(m => m.Id!).Distinct().ToDictionary(id => id, _ => 0) };
        var window = Open(new Store { ["a"] = InventedFights.ThreePhases() }, options,
            o => saved.Add($"{o.SeparateBossHp} {o.JoinPhases} {string.Join(",", o.Shown.Select(s => $"{s.Key}={s.Value}"))}"));
        Arrange(window);
        window.ShowOptions(true);

        Click(Box(window, "Boss HP in its own graph"));
        Click(Box(window, "Join phases"));
        Click(Box(window, "Total damage"));
        Click(All<CheckBox>(window).First(c => Name(c) == "Skill 33")); // the quick button

        Assert.Equal(["True True ", "True False ", "True False total=True", "True False total=True,skill:skill-notifier-33=False"], saved);
        Assert.All(All<CheckBox>(window).Where(c => Name(c) == "Skill 33"), c => Assert.False(c.IsChecked));
        window.Close();
    });

    [Fact]
    public void A_picked_colour_is_kept_and_default_takes_it_back() => StaThread.Run(() =>
    {
        var options = new GraphOptions();
        MapleOverlay.Core.Alerts.IGlowColorChoice? choice = null;
        var window = Open(new Store { ["a"] = InventedFights.OnePhase() }, options, _ => { }, colorChoice: c => choice = c);
        window.ShowOptions(true);
        var swatch = All<Button>(window).Single(b => Name(b) == "Colour of Boss HP");
        swatch.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));

        choice!.GlowColor = "#112233";

        Assert.Equal("#112233", options.Colors[GraphKeys.BossHp]);
        Assert.Equal(Color.FromRgb(0x11, 0x22, 0x33), ((SolidColorBrush)All<Button>(window).Single(b => Name(b) == "Colour of Boss HP").Background).Color);
        Button(window, "Default").RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
        Assert.Empty(options.Colors);
        window.Close();
    });

    [Fact]
    public void Zooming_keeps_the_moment_pointed_at_and_stays_in_the_fight() => StaThread.Run(() =>
    {
        var window = Open(new Store { ["a"] = InventedFights.ThreePhases() }, new(), _ => { });
        Arrange(window);
        var view = window.View;
        Assert.Equal((0, 286), (view.From, view.Shown));
        var width = view.ActualWidth - FightGraphView.Left - FightGraphView.Right;

        view.Zoom(3, FightGraphView.Left + (width / 2));
        Assert.Equal(143, view.From + (view.Shown / 2), 6);
        view.Zoom(50, FightGraphView.Left);
        Assert.Equal(FightGraphView.MinShown, view.Shown);
        view.From = 1000;
        Assert.Equal(276, view.From, 6);
        Button(window, "Whole fight").RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
        Assert.Equal((0, 286), (view.From, view.Shown));
        window.Close();
    });

    [Fact]
    public void A_run_without_a_boss_offers_nothing_about_hp() => StaThread.Run(() =>
    {
        var run = InventedFights.OnePhase() with { Kind = FightKind.Run, BossHp = [] };
        var window = Open(new Store { ["a"] = run }, new() { SeparateBossHp = true }, _ => { });
        window.ShowOptions(true);
        Render(window, null);

        Assert.DoesNotContain(All<CheckBox>(window), c => Name(c).Contains("HP"));
        window.Close();
    });

    /// <summary>Saves a picture of the window with a fight.</summary>
    internal static void Draw(SavedFight fight, GraphOptions options, ISkillLooks looks, string name)
    {
        var window = Open(new Store { ["a"] = fight }, options, _ => { }, looks);
        Render(window, name);
        window.Close();
    }

    private static FightGraphWindow Open(IFightStore store, GraphOptions options, Action<GraphOptions> save, ISkillLooks? looks = null,
        Action<MapleOverlay.Core.Alerts.IGlowColorChoice>? colorChoice = null)
    {
        var images = new FakeTemplateImages();
        foreach (var (id, picture) in InventedFights.Pictures)
        {
            images.Set(id, picture);
        }
        var browser = new FightBrowser(store);
        Assert.True(browser.Newest());
        var window = new FightGraphWindow(browser, options, save, looks ?? new SkillLooks(images), (choice, recent) =>
        {
            colorChoice?.Invoke(choice);
            return new MapleOverlay.App.Alerts.ColorOptionsView(choice, recent);
        });
        window.Resources.MergedDictionaries.Add(new ResourceDictionary { Source = new Uri("/MapleOverlay;component/Theme/Theme.xaml", UriKind.Relative) });
        window.SetResourceReference(FrameworkElement.StyleProperty, "DarkWindow");
        return window;
    }

    private static Size Arrange(FightGraphWindow window)
    {
        var root = (FrameworkElement)window.Content;
        var size = new Size(Width, Height);
        root.Measure(size);
        root.Arrange(new Rect(size));
        root.UpdateLayout();
        System.Windows.Threading.Dispatcher.CurrentDispatcher.Invoke(() => { }, System.Windows.Threading.DispatcherPriority.ApplicationIdle);
        return size;
    }

    private static int[] Render(FightGraphWindow window, string? name)
    {
        var size = Arrange(window);
        var picture = new RenderTargetBitmap((int)size.Width * 2, (int)size.Height * 2, 192, 192, PixelFormats.Pbgra32);
        var back = new DrawingVisual();
        using (var dc = back.RenderOpen())
        {
            dc.DrawRectangle((Brush)window.FindResource("Theme.Bg"), null, new Rect(size));
        }
        picture.Render(back);
        picture.Render((Visual)window.Content);
        if (name is not null && Environment.GetEnvironmentVariable("MAPLEOVERLAY_RENDER_DIR") is { Length: > 0 } folder)
        {
            Directory.CreateDirectory(folder);
            var png = new PngBitmapEncoder();
            png.Frames.Add(BitmapFrame.Create(picture));
            using var file = File.Create(Path.Combine(folder, $"{name}.png"));
            png.Save(file);
        }
        var pixels = new int[picture.PixelWidth * picture.PixelHeight];
        picture.CopyPixels(pixels, picture.PixelWidth * 4, 0);
        return pixels;
    }

    private static void Click(CheckBox box)
    {
        box.IsChecked = box.IsChecked != true;
        box.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
    }

    private static string Name(DependencyObject element) => System.Windows.Automation.AutomationProperties.GetName(element);

    private static CheckBox Box(DependencyObject from, string name) => All<CheckBox>(from).Single(c => Name(c) == name);

    private static Button Button(DependencyObject from, string content) => All<Button>(from).Single(b => Equals(b.Content, content));

    private static IEnumerable<T> All<T>(DependencyObject from) =>
        LogicalTreeHelper.GetChildren(from).OfType<DependencyObject>()
            .SelectMany(child => (child is T match ? new[] { match } : []).Concat(All<T>(child)));

    /// <summary>Fights by name; null is a file that can't be read.</summary>
    private sealed class Store : Dictionary<string, SavedFight?>, IFightStore
    {
        public string Folder => "";

        public IReadOnlyList<string> List() => [.. Keys.OrderDescending(StringComparer.Ordinal)];

        public SavedFight? Load(string name) => this[name];

        public SavedFight? LoadLast() => List().Select(Load).FirstOrDefault(f => f is not null);

        public void Save(SavedFight fight) => throw new NotSupportedException();
    }
}
