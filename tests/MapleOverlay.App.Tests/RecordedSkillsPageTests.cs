using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using MapleOverlay.Core;
using MapleOverlay.Core.Alerts;
using MapleOverlay.Core.Events;
using MapleOverlay.Core.Settings;
using MapleOverlay.Features.DamageGraph;
using MapleOverlay.TestSupport;

namespace MapleOverlay.App.Tests;

/// <summary>The "Recorded skills" card on the Damage Graph page, with the app's theme.</summary>
public class RecordedSkillsPageTests
{
    private readonly Context _context = new();
    private readonly DamageGraphModule _module = new(new NoFights(), () => throw new InvalidOperationException());
    private DamageGraphSettingsView? _view;
    private Grid? _host;

    public RecordedSkillsPageTests() => _module.Initialize(_context);

    private void Show(double width = 700, string? name = null)
    {
        if (_view is null)
        {
            _ = Application.Current; // the theme's address needs it (see Gotchas in decisions.md)
            _view = new DamageGraphSettingsView(_module, _context);
            _host = new Grid { UseLayoutRounding = true };
            _host.Resources.MergedDictionaries.Add(new ResourceDictionary { Source = new Uri("/MapleOverlay;component/Theme/Theme.xaml", UriKind.Relative) });
            _host.SetResourceReference(Panel.BackgroundProperty, "Theme.Bg");
            _host.SetResourceReference(System.Windows.Documents.TextElement.ForegroundProperty, "Theme.Text");
            _host.Children.Add(_view);
        }
        _host!.Measure(new Size(width, double.PositiveInfinity));
        _host.Arrange(new Rect(0, 0, width, _host.DesiredSize.Height));
        _host.UpdateLayout();
        if (name is not null && Environment.GetEnvironmentVariable("MAPLEOVERLAY_RENDER_DIR") is { Length: > 0 } folder)
        {
            var picture = new RenderTargetBitmap((int)(_host.ActualWidth * 2), (int)(_host.ActualHeight * 2), 192, 192, PixelFormats.Pbgra32);
            picture.Render(_host);
            var png = new PngBitmapEncoder();
            png.Frames.Add(BitmapFrame.Create(picture));
            Directory.CreateDirectory(folder);
            using var file = File.Create(Path.Combine(folder, $"{name}.png"));
            png.Save(file);
        }
    }

    private IEnumerable<T> All<T>() where T : DependencyObject => All<T>(_view!);

    private static IEnumerable<T> All<T>(DependencyObject from) where T : DependencyObject =>
        LogicalTreeHelper.GetChildren(from).OfType<DependencyObject>()
            .SelectMany(child => (child is T match ? new[] { match } : []).Concat(All<T>(child)));

    private Button ButtonOf(string name, int index = 0) =>
        All<Button>().Where(b => Equals(b.Content, name) || AutomationProperties.GetName(b) == name).ElementAt(index);

    private void Click(string name, int index = 0) => ButtonOf(name, index).RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));

    private List<string> Texts() => [.. All<TextBlock>().Where(t => t.Visibility == Visibility.Visible).Select(t => t.Text)];

    [Fact]
    public void Skills_are_picked_on_the_bar_moved_renamed_marked_and_deleted() => StaThread.Run(() =>
    {
        Show();
        Assert.Contains("None yet.", Texts());

        _context.Bar.Picks = [new PickedSlot(new QuickslotSlot(0, 2), Picture(200, 90, 40)), new PickedSlot(new QuickslotSlot(1, 5), null)];
        Click("+ Add skill");
        Assert.Equal(["Skill 1", "Skill 2"], _module.Skills.Select(s => s.Name));
        Assert.Contains("Row 1 • Slot 3", Texts());
        Assert.DoesNotContain("None yet.", Texts());
        Assert.True(_context.Bar.Asked!.Multiple);

        _context.Bar.Picks = [new PickedSlot(new QuickslotSlot(1, 0), null)];
        Click("Change slot");
        Assert.Equal(new QuickslotSlot(1, 0), _module.Skills[0].Slot);
        Assert.Equal([new QuickslotSlot(1, 5)], _context.Bar.Asked!.Taken); // the other skill's
        Assert.Contains("Row 2 • Slot 1", Texts());

        var name = All<TextBox>().First();
        Click("Rename");
        name.Text = "Ascent";
        name.RaiseEvent(new KeyboardFocusChangedEventArgs(Keyboard.PrimaryDevice, 0, name, null) { RoutedEvent = Keyboard.LostKeyboardFocusEvent });
        Assert.Equal("Ascent", _module.Skills[0].Name);
        Assert.Contains("Ascent", Texts());

        var charges = All<CheckBox>().First(c => Equals(c.Content, "Has charges"));
        charges.IsChecked = true;
        charges.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
        Assert.True(_module.Skills[0].HasCharges);

        _context.App.Answer = false;
        Click("Delete");
        Assert.Equal(2, _module.Skills.Count);
        _context.App.Answer = true;
        Click("Delete");
        Assert.Equal("Skill 2", Assert.Single(_module.Skills).Name);
        Assert.DoesNotContain("Ascent", Texts());
    });

    [Fact]
    public void Without_a_quickslot_bar_adding_sets_the_bar_up_first() => StaThread.Run(() =>
    {
        _context.Bar.IsSetUp = false;
        Show();
        Click("+ Add skill");
        Assert.Equal(1, _context.Bar.Setups);
        Assert.Null(_context.Bar.Asked);
    });

    [Fact]
    public void The_page_says_what_the_other_features_record_and_fits_the_narrowest_window() => StaThread.Run(() =>
    {
        Show(name: "damage-graph-page-empty");
        _view = null;
        _module.AddSkill(new QuickslotSlot(0, 2), Picture(200, 90, 40));
        _module.RenameSkill(_module.Skills[0], "Ascent");
        _module.SetHasCharges(_module.Skills[0], true);
        _module.AddSkill(new QuickslotSlot(1, 5), Picture(60, 160, 90));
        _module.RenameSkill(_module.Skills[1], "Orbit");
        _module.AddSkill(new QuickslotSlot(1, 11), null);
        _module.RenameSkill(_module.Skills[2], "A long name of thirty letters!");
        _context.OtherFeatures =
        [
            new WatchedFeature("Skill Notifier", true,
                [new WatchedItem("skill-notifier-1", "Orbit", new QuickslotSlot(1, 5)), new WatchedItem("skill-notifier-burst", "Burst", new QuickslotSlot(0, 0)),
                new WatchedItem("skill-notifier-2", "Switched off", null, IsOn: false)]),
            new WatchedFeature("Summon Notifier", true, [new WatchedItem("summon-1", "Gene Iframe"), new WatchedItem("summon-janus", "Janus")]),
            new WatchedFeature("Charge Tracker", false, [new WatchedItem("charge-1", "Stacks")]),
        ];
        Show(name: "damage-graph-page");

        var texts = Texts();
        Assert.Contains("Skill Notifier: Orbit, Burst", texts);
        Assert.Contains("Summon Notifier: Gene Iframe, Janus", texts);
        Assert.DoesNotContain(texts, t => t.Contains("Stacks"));
        Assert.Contains("Also in Skill Notifier, recorded once", texts);

        Show(450, "damage-graph-page-narrow");
        var shown = All<FrameworkElement>().Where(e => e is Button or CheckBox or TextBlock && e.IsVisibleInTree(_host!)).ToList();
        Assert.True(shown.Count > 20);
        Assert.All(shown, e =>
        {
            var bounds = e.TransformToAncestor(_host!).TransformBounds(new Rect(e.RenderSize));
            Assert.True(bounds.Left >= 0 && bounds.Right <= 450.5, $"{e} ends at {bounds.Right}");
        });
    });

    /// <summary>A made-up icon: a disc on a dark ground.</summary>
    private static TemplateImageData Picture(byte r, byte g, byte b)
    {
        var pixels = new byte[32 * 32 * 4];
        for (var i = 0; i < 32 * 32; i++)
        {
            var (x, y) = ((i % 32) - 15.5, (i / 32) - 15.5);
            var light = Math.Max(0.2, 1 - (Math.Sqrt((x * x) + (y * y)) / 16));
            (pixels[i * 4], pixels[(i * 4) + 1], pixels[(i * 4) + 2], pixels[(i * 4) + 3]) = ((byte)(b * light), (byte)(g * light), (byte)(r * light), 255);
        }
        return new TemplateImageData(32, 32, pixels);
    }

    private sealed class NoFights : IFightStore
    {
        public string Folder => "";

        public void Save(SavedFight fight) => throw new NotSupportedException();

        public SavedFight? LoadLast() => null;

        public IReadOnlyList<string> List() => [];

        public SavedFight? Load(string name) => null;
    }

    private sealed class Bar : IQuickslots
    {
        public bool IsSetUp { get; set; } = true;

        public int Columns => 15;

        public int Setups { get; private set; }

        public IReadOnlyList<PickedSlot> Picks { get; set; } = [];

        public SlotPickRequest? Asked { get; private set; }

        public ClientRect? Cell(QuickslotSlot slot) => null;

        public QuickslotSlot? SlotAt(ClientRect box) => null;

        public Task<IReadOnlyDictionary<QuickslotSlot, TemplateImageData>?> CaptureCellsAsync() =>
            Task.FromResult<IReadOnlyDictionary<QuickslotSlot, TemplateImageData>?>(null);

        public Task<IReadOnlyList<PickedSlot>> PickSlotsAsync(SlotPickRequest request)
        {
            Asked = request;
            return Task.FromResult(Picks);
        }

        public void ShowSetup() => Setups++;

        public event EventHandler? Changed
        {
            add { }
            remove { }
        }
    }

    private sealed class Answers : IAppActions
    {
        public bool Answer { get; set; } = true;

        public bool Confirm(string title, string question, string action) => Answer;

        public void EditLayout()
        {
        }

        public void Calibrate()
        {
        }
    }

    private sealed class Context : IModuleContext
    {
        public IEventSubscriber Events { get; } = new EventBus(new ManualUiDispatcher());

        public IClock Clock { get; } = new FakeClock();

        public ISettingsSection Settings { get; } = new InMemorySettingsSection();

        public IAlertServices Alerts { get; } = new FakeAlertServices();

        public ITemplateImages TemplateImages { get; } = new FakeTemplateImages();

        public Bar Bar { get; } = new();

        public Answers App { get; } = new();

        public IQuickslots Quickslots => Bar;

        public IAppActions Actions => App;

        public IReadOnlyList<WatchedFeature> OtherFeatures { get; set; } = [];
    }
}

file static class Tree
{
    /// <summary>Laid out and not collapsed anywhere up to <paramref name="root"/> (no window, so IsVisible is always false).</summary>
    public static bool IsVisibleInTree(this FrameworkElement element, FrameworkElement root)
    {
        for (DependencyObject? at = element; at is not null && at != root; at = VisualTreeHelper.GetParent(at))
        {
            if (at is UIElement { Visibility: not Visibility.Visible })
            {
                return false;
            }
        }
        return element.IsDescendantOf(root);
    }
}
