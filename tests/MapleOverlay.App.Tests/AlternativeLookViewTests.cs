using System.Windows;
using System.Windows.Controls;
using MapleOverlay.Core;
using MapleOverlay.Features.SkillNotifier;
using MapleOverlay.TestSupport;

namespace MapleOverlay.App.Tests;

/// <summary>The skill page's button between a skill and its alternative look.</summary>
public class AlternativeLookViewTests
{
    private static Button Switch(SkillNotifierSettingsView view) =>
        (Button)LogicalTreeHelper.FindLogicalNode(view, "LookSwitchButton");

    [Fact]
    public void Only_a_skill_with_an_alternative_look_has_the_button_and_it_names_the_other_one() => StaThread.Run(() =>
    {
        var settings = new SkillNotifierSettings();
        var main = settings.AddSkill("Stance")!;
        main.Slot = new QuickslotSlot(0, 1);
        var alone = settings.AddSkill("Alone")!;
        alone.Slot = new QuickslotSlot(0, 2);
        var look = settings.AddSkill("Stance alt")!;
        look.Slot = main.Slot;
        look.AlternativeOf = main.Id;
        var quickslots = new FakeQuickslots();
        quickslots.SetUp(8);
        var view = new SkillNotifierSettingsView(settings, _ => { }, quickslots);

        view.Select(alone);
        Assert.Equal(Visibility.Collapsed, Switch(view).Visibility);

        view.Select(main);
        Assert.Equal(Visibility.Visible, Switch(view).Visibility);
        Assert.Equal("Alt", Switch(view).Content);

        Switch(view).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Assert.Same(look, view.Selected);
        Assert.Equal("Main", Switch(view).Content);

        Switch(view).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Assert.Same(main, view.Selected);
    });
}
