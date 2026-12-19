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

    private static IEnumerable<Button> Rows(SkillNotifierSettingsView view) =>
        ((Panel)((ScrollViewer)LogicalTreeHelper.FindLogicalNode(view, "SkillRows")!).Content).Children.OfType<Button>();

    [Fact]
    public void Normal_keeps_the_page_as_it_was() => StaThread.Run(() =>
    {
        var settings = new SkillNotifierSettings();
        settings.AddSkill("One");
        var view = new SkillNotifierSettingsView(settings, _ => { });
        Assert.Null(LogicalTreeHelper.FindLogicalNode(view, "SkillRows"));
    });

    [Fact]
    public void Compact_lists_every_skill_and_the_bursts_as_rows_and_picking_one_selects_it() => StaThread.Run(() =>
    {
        var settings = new SkillNotifierSettings();
        var first = settings.AddSkill("One")!;
        first.Slot = new QuickslotSlot(0, 0);
        var second = settings.AddSkill("Two")!;
        second.Slot = new QuickslotSlot(0, 1);
        var quickslots = new FakeQuickslots();
        quickslots.SetUp(8);
        var view = new SkillNotifierSettingsView(settings, _ => { }, quickslots, actions: new Compact());

        var rows = Rows(view).ToList();
        Assert.Equal(2 + settings.ReadyChecks.Count, rows.Count);
        var two = rows.Single(r => ReferenceEquals(r.Tag, second));
        two.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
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

    [Fact]
    public void An_alternative_look_is_drawn_inside_its_main_skills_icon_not_as_an_icon_of_its_own() => StaThread.Run(() =>
    {
        var settings = new SkillNotifierSettings();
        var main = settings.AddSkill("Stance")!;
        main.Slot = new QuickslotSlot(0, 1);
        var look = settings.AddSkill("Stance alt")!;
        look.Slot = main.Slot;
        look.AlternativeOf = main.Id;
        var quickslots = new FakeQuickslots();
        quickslots.SetUp(8);
        var view = new SkillNotifierSettingsView(settings, _ => { }, quickslots, actions: new Compact());

        var rows = Rows(view).ToList();
        Assert.DoesNotContain(rows, r => ReferenceEquals(r.Tag, look));
        var icon = rows.Single(r => ReferenceEquals(r.Tag, main));
        var corner = ((Grid)icon.Content).Children.OfType<Button>().Single();
        Assert.Same(look, corner.Tag);
        corner.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Assert.Same(look, view.Selected);
    });
}
