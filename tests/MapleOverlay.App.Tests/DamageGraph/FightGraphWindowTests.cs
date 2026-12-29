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
    private const int Width = 1180;

    public static TheoryData<string> Pictures => new(Views.Keys.ToArray());

    private static readonly Dictionary<string, (Func<SavedFight> Fight, GraphOptions Options, double From, double? Pointed)> Views = new()
    {
        ["1-one-phase"] = (InventedFights.OnePhase, new(), 0, null),
        ["2-three-phases-start"] = (InventedFights.ThreePhases, new(), 0, null),
        ["3-three-phases-middle"] = (InventedFights.ThreePhases, new(), 80, null),
        ["4-busy-burst"] = (InventedFights.BusyBurst, new(), 0, null),
        ["5-pointing"] = (InventedFights.BusyBurst, new(), 0, 24.4),
        ["6-total-with-hp-flipped"] = (InventedFights.OnePhase, new() { TotalDamage = true, FlipBossHp = true }, 0, null),
        ["7-hp-in-own-graph"] = (InventedFights.ThreePhases, new() { SeparateBossHp = true, JoinPhases = false }, 60, null),
        ["8-some-skills-hidden"] = (InventedFights.BusyBurst, new() { HiddenSkills = ["skill-notifier-1", "skill-notifier-2", "charge-3"] }, 0, null),
    };

    [Theory]
    [MemberData(nameof(Pictures))]
    public void A_fight_is_drawn(string name) => StaThread.Run(() =>
    {
        var (fight, options, from, pointed) = Views[name];
        var window = Open(new Store { ["a"] = fight() }, options, _ => { });
        Arrange(window);
        window.View.From = from;
        Arrange(window);
        if (pointed is { } at)
        {
            window.View.PointAt(at);
        }

        var pixels = Render(window, name);

        Assert.True(pixels.Distinct().Count() > 50); // lines, text and pictures, not an empty box
        window.Close();
    });

    [Fact]
    public void Older_and_newer_step_over_files_that_cannot_be_read_and_stop_at_the_ends() => StaThread.Run(() =>
    {
        var window = Open(new Store { ["1"] = InventedFights.OnePhase(), ["2"] = null, ["3"] = InventedFights.BusyBurst() }, new(), _ => { });
        var (older, newer) = (Button(window, "‹ Older fight"), Button(window, "Newer fight ›"));
        Assert.Equal((true, false), (older.IsEnabled, newer.IsEnabled));
        Assert.Contains(All<TextBlock>(window), t => t.Text.Contains("1:20 long"));

        older.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));

        Assert.Equal((false, true), (older.IsEnabled, newer.IsEnabled));
        Assert.Contains(All<TextBlock>(window), t => t.Text.Contains("1:52 long"));
        window.Close();
    });

    [Fact]
    public void Options_and_hidden_skills_are_saved_at_each_change() => StaThread.Run(() =>
    {
        var saved = new List<string>();
        var window = Open(new Store { ["a"] = InventedFights.ThreePhases() }, new(),
            o => saved.Add($"{o.TotalDamage} {o.SeparateBossHp} {o.JoinPhases} {string.Join(",", o.HiddenSkills)}"));
        Arrange(window);

        All<RadioButton>(window).Single(r => Equals(r.Content, "total")).IsChecked = true;
        All<RadioButton>(window).Single(r => Equals(r.Content, "own graph")).IsChecked = true;
        Click(All<CheckBox>(window).Single(c => Equals(c.Content, "Join phases")));
        Click(All<CheckBox>(window).Single(c => System.Windows.Automation.AutomationProperties.GetName(c) == "Skill 33"));

        Assert.Equal(["True False True ", "True True True ", "True True False ", "True True False skill-notifier-33"], saved);
        window.Close();
    });

    [Fact]
    public void A_run_without_a_boss_offers_no_hp_options() => StaThread.Run(() =>
    {
        var run = InventedFights.OnePhase() with { Kind = FightKind.Run, BossHp = [] };
        var window = Open(new Store { ["a"] = run }, new() { SeparateBossHp = true }, _ => { });
        Render(window, null);

        var option = All<RadioButton>(window).Single(r => Equals(r.Content, "own graph"));
        Assert.Equal(Visibility.Collapsed, ((FrameworkElement)option.Parent).Visibility);
        window.Close();
    });

    /// <summary>Saves a picture of the window with a fight.</summary>
    internal static void Draw(SavedFight fight, GraphOptions options, ISkillLooks looks, string name)
    {
        var window = Open(new Store { ["a"] = fight }, options, _ => { }, looks);
        Render(window, name);
        window.Close();
    }

    private static FightGraphWindow Open(IFightStore store, GraphOptions options, Action<GraphOptions> save, ISkillLooks? looks = null)
    {
        var images = new FakeTemplateImages();
        foreach (var (id, picture) in InventedFights.Pictures)
        {
            images.Set(id, picture);
        }
        var browser = new FightBrowser(store);
        Assert.True(browser.Newest());
        var window = new FightGraphWindow(browser, options, save, looks ?? new SkillLooks(images));
        window.Resources.MergedDictionaries.Add(new ResourceDictionary { Source = new Uri("/MapleOverlay;component/Theme/Theme.xaml", UriKind.Relative) });
        window.SetResourceReference(FrameworkElement.StyleProperty, "DarkWindow");
        return window;
    }

    // As tall as the page needs, so that a picture shows all of it.
    private static Size Arrange(FightGraphWindow window)
    {
        var root = (FrameworkElement)window.Content;
        root.Measure(new Size(Width, double.PositiveInfinity));
        var size = new Size(Width, Math.Ceiling(root.DesiredSize.Height));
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
