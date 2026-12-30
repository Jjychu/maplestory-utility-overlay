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

/// <summary>"What gets recorded" on the Damage Graph page, with the app's theme.</summary>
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
        Assert.Contains("No skills yet.", Texts());

        _context.Bar.Picks = [new PickedSlot(new QuickslotSlot(0, 2), Picture(200, 90, 40)), new PickedSlot(new QuickslotSlot(1, 5), null)];
        Click("+ Skill");
        Assert.Equal(["Skill 1", "Skill 2"], _module.Skills.Select(s => s.Name));
        Assert.Contains("Row 1 • Slot 3", Texts());
        Assert.DoesNotContain("No skills yet.", Texts());
        Assert.True(_context.Bar.Asked!.Multiple);

        _context.Bar.Picks = [new PickedSlot(new QuickslotSlot(1, 0), null)];
        Click("Change slot");
        Assert.Equal(new QuickslotSlot(1, 0), _module.Skills[0].Slot);
        Assert.Equal([new QuickslotSlot(1, 5)], _context.Bar.Asked!.Taken); // the other skill's
        Assert.Contains("Row 2 • Slot 1", Texts());

        var name = All<TextBox>().First(b => !b.IsReadOnly);
        Click("Rename");
        name.Text = "Rally";
        name.RaiseEvent(new KeyboardFocusChangedEventArgs(Keyboard.PrimaryDevice, 0, name, null) { RoutedEvent = Keyboard.LostKeyboardFocusEvent });
        Assert.Equal("Rally", _module.Skills[0].Name);
        Assert.Contains("Rally", Texts());

        var charges = All<CheckBox>().First(c => Equals(c.Content, "Has charges"));
        charges.IsChecked = true;
        charges.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
        Assert.True(_module.Skills[0].HasCharges);
        var most = All<MapleOverlay.Features.Common.NumberBox>().First(b => b.Unit == " max");
        Assert.Equal((3, Visibility.Visible), ((int)most.Value, most.Visibility));
        most.Value = 2;
        Assert.Equal(2, _module.Skills[0].MostCharges);

        _context.App.Answer = false;
        Click("Delete");
        Assert.Equal(2, _module.Skills.Count);
        _context.App.Answer = true;
        Click("Delete");
        Assert.Equal("Skill 2", Assert.Single(_module.Skills).Name);
        Assert.DoesNotContain("Rally", Texts());
    });

    [Fact]
    public void The_bursts_and_origin_have_rows_of_their_own_to_pick_their_slots() => StaThread.Run(() =>
    {
        Show();
        Assert.Contains("Not picked: the button that runs the whole sequence", Texts());
        _context.Bar.Picks = [new PickedSlot(new QuickslotSlot(0, 4), Picture(220, 80, 60))];
        Click("Pick the slot of Burst");
        Assert.False(_context.Bar.Asked!.Multiple);
        Assert.Contains("Row 1 • Slot 5", Texts());
        Assert.Empty(_module.Skills);
        _context.Bar.Picks = [new PickedSlot(new QuickslotSlot(0, 6), Picture(80, 80, 220))];
        Click("Pick the slot of Origin");
        Assert.Contains(new QuickslotSlot(0, 4), _context.Bar.Asked!.Taken);
        _context.Bar.Picks = [new PickedSlot(new QuickslotSlot(1, 4), null)];
        Click("Change the slot of Burst");
        Assert.DoesNotContain(new QuickslotSlot(0, 4), _context.Bar.Asked!.Taken);
        Show(name: "damage-graph-page-bursts");
        Assert.Equal(2, _module.QuickslotWatches.Count);
        Click("Clear the slot of Burst");
        Assert.Equal("Origin", Assert.Single(_module.AllSkills).Name);

        _context.OtherFeatures = [new WatchedFeature("Skill Notifier", true, [new WatchedItem("skill-notifier-burst", "Burst", new QuickslotSlot(0, 0))])];
        _view = null;
        Show();
        Assert.Contains("From Skill Notifier", Texts());
        Assert.DoesNotContain(All<Button>(), b => AutomationProperties.GetName(b) == "Pick the slot of Burst");
    });

    [Fact]
    public void Ascent_is_with_the_bursts_and_what_other_features_watch_can_be_left_out() => StaThread.Run(() =>
    {
        _module.AddSkill(new QuickslotSlot(1, 12), Picture(200, 90, 40), "Ascent");
        _module.AddSkill(new QuickslotSlot(1, 5), Picture(60, 160, 90), "Orbit");
        _context.OtherFeatures = [new WatchedFeature("Summon Notifier", true,
            [new WatchedItem("summon-janus", "Janus", IsBuff: true, Picture: Picture(120, 200, 230)), new WatchedItem("summon-erda-shower", "Erda Shower", IsBuff: true)])];
        Show();
        Assert.Contains("Bursts/Ascent", Texts());
        Assert.Single(Texts(), t => t == "Ascent");
        Assert.Contains("Row 2 • Slot 13", Texts());
        _context.Bar.Picks = [new PickedSlot(new QuickslotSlot(1, 0), Picture(200, 90, 40))];
        Click("Change the slot of Ascent");
        Assert.Equal((2, new QuickslotSlot(1, 0)), (_module.Skills.Count, _module.Skills[0].Slot!.Value)); // the same entry, so graphs keep its colour

        Click("Leave out Janus");
        Assert.Equal(["summon-janus"], _module.LeftOut);
        Assert.Contains("Left out of fights, on in Summon Notifier", Texts());
        All<Expander>().Single(e => AutomationProperties.GetName(e) == "Unused").IsExpanded = true;
        Show(name: "damage-graph-page-left-out");
        Click("Record Janus");
        Assert.Empty(_module.LeftOut);
        Assert.Empty(_module.Buffs);

        Click("Clear the slot of Ascent");
        Assert.Equal("Orbit", Assert.Single(_module.Skills).Name);
        _context.Bar.Picks = [new PickedSlot(new QuickslotSlot(1, 12), null)];
        Click("Pick the slot of Ascent");
        Assert.Equal(RecordedSkill.AscentId, Assert.Single(_module.QuickslotWatches, w => w.Slot == new QuickslotSlot(1, 12)).SkillId);
    });

    [Fact]
    public void An_ascents_row_says_whether_it_has_charges_also_for_one_from_the_skills() => StaThread.Run(() =>
    {
        CheckBox Charges() => All<CheckBox>().Single(c => AutomationProperties.GetName(c) == "Ascent has charges");
        MapleOverlay.Features.Common.NumberBox Most() => All<MapleOverlay.Features.Common.NumberBox>().Single(b => b.Unit == " max");
        void Tick()
        {
            Charges().IsChecked = true;
            Charges().RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
        }
        Show();
        Assert.DoesNotContain(All<CheckBox>(), c => Equals(c.Content, "Has charges"));
        _context.Bar.Picks = [new PickedSlot(new QuickslotSlot(1, 7), Picture(200, 90, 40))];
        Click("Pick the slot of Ascent");
        Assert.Equal((false, Visibility.Collapsed), (Charges().IsChecked == true, Most().Visibility));
        Tick();
        Assert.Equal(Visibility.Visible, Most().Visibility);
        Most().Value = 2;
        _context.Bar.Picks = [new PickedSlot(new QuickslotSlot(1, 8), Picture(200, 90, 40))];
        Click("Change the slot of Ascent");
        Assert.Equal((true, 2), (Charges().IsChecked == true, (int)Most().Value));
        Assert.Equal([new ChargeWatch(RecordedSkill.AscentId, new QuickslotSlot(1, 8), 2)], _module.ChargeWatches);
        Show(name: "damage-graph-page-ascent-charges");
        Show(450, "damage-graph-page-ascent-charges-narrow");
        Assert.All(All<FrameworkElement>().Where(e => e is Button or CheckBox && e.IsVisibleInTree(_host!)), e =>
            Assert.InRange(e.TransformToAncestor(_host!).TransformBounds(new Rect(e.RenderSize)).Right, 0, 450.5));

        // One in the list of skills, with charges, as it could be set up before.
        Click("Clear the slot of Ascent");
        var skill = _module.AddSkill(new QuickslotSlot(1, 9), Picture(200, 90, 40), "Ascent")!;
        _module.SetHasCharges(skill, true);
        _view = null;
        Show();
        Assert.Contains("No skills yet.", Texts());
        Assert.True(Charges().IsChecked);
        Click("Change the slot of Ascent");
        Assert.Equal([new ChargeWatch(skill.Id, new QuickslotSlot(1, 8), 3)], _module.ChargeWatches);
        Assert.Empty(_module.Bursts);
    });

    [Fact]
    public void The_lists_fold_and_stay_so_and_what_is_off_elsewhere_has_its_own() => StaThread.Run(() =>
    {
        Show();
        Expander ListOf(string name) => All<Expander>().Single(e => AutomationProperties.GetName(e) == name);
        Assert.Equal((true, true, false), (ListOf("Skills").IsExpanded, ListOf("Buffs and summons").IsExpanded, ListOf("Unused").IsExpanded));
        Assert.Equal(Visibility.Collapsed, ((Grid)ListOf("Unused").Parent).Visibility); // nothing in it
        ListOf("Skills").IsExpanded = false;

        _context.OtherFeatures = [new WatchedFeature("Summon Notifier", true, [new WatchedItem("summon-janus", "Janus", IsBuff: true, IsOn: false)])];
        _view = null;
        Show();
        Assert.False(ListOf("Skills").IsExpanded);
        Assert.Equal(Visibility.Visible, ((Grid)ListOf("Unused").Parent).Visibility);

        Click("+ Skill"); // to see what was added
        Assert.True(ListOf("Skills").IsExpanded);
    });

    [Fact]
    public void Without_a_quickslot_bar_adding_sets_the_bar_up_first() => StaThread.Run(() =>
    {
        _context.Bar.IsSetUp = false;
        Show();
        Click("+ Skill");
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
                new WatchedItem("skill-notifier-2", "Switched off", null, IsOn: false, OffSlot: new QuickslotSlot(0, 7), Picture: Picture(90, 90, 220))]),
            new WatchedFeature("Summon Notifier", true, [new WatchedItem("summon-1", "Gene Iframe", IsBuff: true), new WatchedItem("summon-janus", "Janus", IsBuff: true, IsOn: false)]),
            new WatchedFeature("Charge Tracker", false, [new WatchedItem("charge-1", "Stacks", IsBuff: true)]),
        ];
        _module.AddBuff();
        var boxed = _module.AddBuff()!;
        _module.RenameBuff(boxed, "Holy Symbol");
        _context.Images.Set(boxed.Id, Picture(230, 200, 60));
        _context.Images.Set("summon-1", Picture(120, 200, 230));
        Show();
        All<Expander>().Single(e => AutomationProperties.GetName(e) == "Unused").IsExpanded = true;
        Show(name: "damage-graph-page");

        var texts = Texts();
        Assert.Contains("From Skill Notifier", texts);
        Assert.Contains("From Summon Notifier", texts);
        Assert.Contains("Off in Skill Notifier, not recorded", texts);
        Assert.Contains("Off in Charge Tracker, not recorded", texts);
        Assert.Contains("Its icon isn't boxed yet, so it isn't recorded", texts);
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

    [Fact]
    public void What_is_off_elsewhere_is_taken_with_Record_and_a_new_buff_is_boxed_in_calibration() => StaThread.Run(() =>
    {
        _context.OtherFeatures =
        [
            new WatchedFeature("Skill Notifier", true, [new WatchedItem("skill-notifier-2", "Orbit", null, IsOn: false, OffSlot: new QuickslotSlot(0, 7))]),
            new WatchedFeature("Summon Notifier", true, [new WatchedItem("summon-janus", "Janus", IsBuff: true, IsOn: false)]),
        ];
        Show();
        Click("Record Orbit");
        Click("Record Janus");
        _view!.RaiseEvent(new RoutedEventArgs(FrameworkElement.LoadedEvent));
        Assert.Equal(("Orbit", new QuickslotSlot(0, 7)), (_module.Skills[0].Name, _module.Skills[0].Slot!.Value));
        Assert.Equal("summon-janus", Assert.Single(_module.Buffs).Id);

        Click("+ Buff or summon");
        Assert.Equal((_module.Buffs[1].Id, false), _context.App.Boxed);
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

        public (string Id, bool Redraw)? Boxed { get; private set; }

        public void Calibrate(string stepId, bool redraw) => Boxed = (stepId, redraw);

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

        public FakeTemplateImages Images { get; } = new();

        public ITemplateImages TemplateImages => Images;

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
