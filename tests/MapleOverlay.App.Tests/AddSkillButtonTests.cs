using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using MapleOverlay.Core;
using MapleOverlay.Features.SkillNotifier;
using MapleOverlay.TestSupport;

namespace MapleOverlay.App.Tests;

/// <summary>"+ Add Skill" adds to the side of the grid that is open: skills, or alternative looks.</summary>
public class AddSkillButtonTests
{
    private static readonly QuickslotSlot SlotA = new(0, 1);
    private static readonly QuickslotSlot SlotB = new(0, 2);

    private static Button Add(SkillNotifierSettingsView view) => (Button)LogicalTreeHelper.FindLogicalNode(view, "AddButton");

    private static void Click(ButtonBase button) => button.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));

    private static IEnumerable<T> All<T>(DependencyObject from) =>
        LogicalTreeHelper.GetChildren(from).OfType<DependencyObject>()
            .SelectMany(child => (child is T match ? new[] { match } : []).Concat(All<T>(child)));

    private static void Open(SkillNotifierSettingsView view, string side) =>
        Click(All<RadioButton>((DependencyObject)LogicalTreeHelper.FindLogicalNode(view, "BarHeader")).Single(r => r.Content as string == side));

    private static (SkillNotifierSettingsView View, SkillNotifierSettings Settings, Picker Picker) Page(params QuickslotSlot?[] skills)
    {
        var settings = new SkillNotifierSettings();
        foreach (var slot in skills)
        {
            settings.AddSkill("Skill")!.Slot = slot;
        }
        var picker = new Picker();
        return (new SkillNotifierSettingsView(settings, _ => { }, picker), settings, picker);
    }

    [Fact]
    public void There_is_one_add_button_and_it_adds_to_the_open_side() => StaThread.Run(() =>
    {
        var (view, settings, picker) = Page(SlotA);
        Assert.Single(All<Button>((DependencyObject)LogicalTreeHelper.FindLogicalNode(view, "BarHeader")), b => b.Content is string s && s.StartsWith('+'));

        picker.Next = SlotB;
        Click(Add(view));
        Assert.Equal("Add Skills", picker.Asked!.Title);
        Assert.Null(settings.Skills[1].AlternativeOf);
        Assert.Same(settings.Skills[1], view.Selected);

        Open(view, "Alt Skills");
        picker.Next = SlotA;
        Click(Add(view));
        Assert.Equal("Add Alternative Looks", picker.Asked!.Title);
        Assert.Equal([SlotA, SlotB], picker.Asked.Looks!.Keys.OrderBy(s => s.Column));
        Assert.Equal(settings.Skills[0].Id, settings.Skills[2].AlternativeOf);
        Assert.Same(settings.Skills[2], view.Selected);
        Assert.True(All<RadioButton>(view).First(r => r.Content as string == "Alt Skills").IsChecked); // still that side
    });

    [Fact]
    public void Closing_the_picker_adds_nothing_and_the_button_works_again() => StaThread.Run(() =>
    {
        var (view, settings, _) = Page(SlotA);
        Open(view, "Alt Skills");

        Click(Add(view));

        Assert.Single(settings.Skills);
        Assert.True(Add(view).IsEnabled);
    });

    [Fact]
    public void It_is_greyed_out_with_the_reason_when_no_skill_can_take_an_alt_look() => StaThread.Run(() =>
    {
        (bool On, string? Tip) State(SkillNotifierSettingsView view) => (Add(view).IsEnabled, Add(view).ToolTip as string);

        var (none, _, _) = Page();
        Assert.True(Add(none).IsEnabled);
        Open(none, "Alt Skills");
        Assert.Equal((false, "Add a skill on the Skills side first."), State(none));
        Assert.True(ToolTipService.GetShowOnDisabled(Add(none)));

        var (noSlot, _, _) = Page([null]);
        Open(noSlot, "Alt Skills");
        Assert.Equal((false, "Pick the slot of a skill on the Skills side first."), State(noSlot));

        var (view, _, picker) = Page(SlotA);
        Open(view, "Alt Skills");
        Assert.True(Add(view).IsEnabled);
        Assert.Contains("alternative look", State(view).Tip);
        picker.Next = SlotA;
        Click(Add(view));
        Assert.Equal((false, "Every skill already has an alt look. Add a skill on the Skills side first."), State(view));
        Open(view, "Skills");
        Assert.Equal((true, null), State(view));
    });

    [Fact]
    public void A_full_preset_greys_it_out_on_both_sides() => StaThread.Run(() =>
    {
        var (view, _, _) = Page(new QuickslotSlot?[SkillNotifierSettings.MaxSkills]);

        foreach (var side in new[] { "Skills", "Alt Skills" })
        {
            Open(view, side);
            Assert.False(Add(view).IsEnabled);
            Assert.Contains("the most it can have", (string)Add(view).ToolTip);
        }
    });

    /// <summary>Opt-in (MAPLEOVERLAY_RENDER_DIR): the page with each side open.</summary>
    [Fact]
    public void Pictures() => StaThread.Run(() =>
    {
        if (Environment.GetEnvironmentVariable("MAPLEOVERLAY_RENDER_DIR") is not { Length: > 0 } folder)
        {
            return;
        }
        var (view, _, picker) = Page(SlotA, SlotB);
        var host = new Grid { Children = { view } };
        host.Resources.MergedDictionaries.Add(new ResourceDictionary { Source = new Uri("/MapleOverlay;component/Theme/Theme.xaml", UriKind.Relative) });
        host.SetResourceReference(Panel.BackgroundProperty, "Theme.Bg");
        host.SetResourceReference(TextElement.ForegroundProperty, "Theme.Text");
        Render(host, Path.Combine(folder, "add-skill-1-skills.png"));
        Open(view, "Alt Skills");
        picker.Next = SlotA;
        Click(Add(view));
        Render(host, Path.Combine(folder, "add-skill-2-alt.png"));
        picker.Next = SlotB;
        Click(Add(view));
        Render(host, Path.Combine(folder, "add-skill-3-greyed.png"));
    });

    private static void Render(Grid host, string path)
    {
        host.Measure(new Size(880, 420));
        host.Arrange(new Rect(0, 0, 880, 420));
        host.UpdateLayout();
        var picture = new RenderTargetBitmap(1760, 840, 192, 192, PixelFormats.Pbgra32);
        picture.Render(host);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        using var file = File.Create(path);
        new PngBitmapEncoder { Frames = { BitmapFrame.Create(picture) } }.Save(file);
    }

    /// <summary>A bar of 12 columns whose picker answers with <see cref="Next"/> (null: closed without a pick).</summary>
    private sealed class Picker : IQuickslots
    {
        private readonly FakeQuickslots _bar = new();

        public Picker() => _bar.SetUp(12);

        public QuickslotSlot? Next { get; set; }

        public SlotPickRequest? Asked { get; private set; }

        public bool IsSetUp => _bar.IsSetUp;

        public int Columns => _bar.Columns;

        public event EventHandler? Changed
        {
            add => _bar.Changed += value;
            remove => _bar.Changed -= value;
        }

        public ClientRect? Cell(QuickslotSlot slot) => _bar.Cell(slot);

        public QuickslotSlot? SlotAt(ClientRect box) => _bar.SlotAt(box);

        public Task<IReadOnlyDictionary<QuickslotSlot, TemplateImageData>?> CaptureCellsAsync() => _bar.CaptureCellsAsync();

        public void ShowSetup() => _bar.ShowSetup();

        public Task<IReadOnlyList<PickedSlot>> PickSlotsAsync(SlotPickRequest request)
        {
            Asked = request;
            IReadOnlyList<PickedSlot> picked = Next is { } slot ? [new PickedSlot(slot, null)] : [];
            Next = null;
            return Task.FromResult(picked);
        }
    }
}
