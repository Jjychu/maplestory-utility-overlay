using System.Windows;
using System.Windows.Controls;
using MapleOverlay.App.Settings;
using MapleOverlay.Core;
using MapleOverlay.Features.SkillNotifier;
using MapleOverlay.TestSupport;

namespace MapleOverlay.App.Tests;

/// <summary>The Compact style's list + editor arrangement of the skill, summon and banner pages.</summary>
public sealed class CompactListTests
{
    private sealed class Compact : IAppActions
    {
        public bool CompactLayout => true;

        public void EditLayout()
        {
        }

        public void Calibrate()
        {
        }
    }

    private static IEnumerable<Button> Cells(SkillNotifierSettingsView view) =>
        ((Panel)LogicalTreeHelper.FindLogicalNode(view, "SlotGrid")!).Children.OfType<Button>();

    [Fact]
    public void Compact_keeps_the_slot_grid_with_the_boss_options_under_it() => StaThread.Run(() =>
    {
        var settings = new SkillNotifierSettings();
        var first = settings.AddSkill("One")!;
        first.Slot = new QuickslotSlot(0, 0);
        var second = settings.AddSkill("Two")!;
        second.Slot = new QuickslotSlot(0, 1);
        var quickslots = new FakeQuickslots();
        quickslots.SetUp(8);
        var view = new SkillNotifierSettingsView(settings, _ => { }, quickslots, actions: new Compact());

        Assert.Equal(16, Cells(view).Count());
        var bar = (Panel)LogicalTreeHelper.FindLogicalNode(view, "BarStack")!;
        var boss = (FrameworkElement)LogicalTreeHelper.FindLogicalNode(view, "BossFightRow")!;
        Assert.Contains(bar.Children.OfType<Border>(), line => line.Child is DockPanel panel && panel.Children.Contains(boss));
        Cells(view).Single(c => ReferenceEquals(c.Tag, second)).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Assert.Same(second, view.Selected);
    });

    [Fact]
    public void Banners_page_shows_one_source_at_a_time_in_both_styles() => StaThread.Run(() =>
    {
        var cards = new[] { new Expander { Header = "A" }, new Expander { Header = "B" } };
        var page = new BannersSettingsView(cards);
        Assert.Equal(0, page.Shown);
        page.Show(1);
        Assert.Equal(1, page.Shown);
        Assert.True(cards[1].IsExpanded);
    });
}
