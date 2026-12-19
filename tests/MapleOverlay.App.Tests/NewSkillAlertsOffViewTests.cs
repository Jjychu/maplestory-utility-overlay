using MapleOverlay.Core;
using MapleOverlay.Features.SkillNotifier;
using MapleOverlay.TestSupport;

namespace MapleOverlay.App.Tests;

/// <summary>"+ Add skill" and "+ Alt skill" both add through the page's Add: the new skill has all four alerts off.</summary>
public class NewSkillAlertsOffViewTests
{
    [Fact]
    public void A_picked_skill_and_an_alt_look_start_with_every_alert_off() => StaThread.Run(() =>
    {
        var settings = new SkillNotifierSettings();
        var quickslots = new FakeQuickslots();
        quickslots.SetUp(8);
        var view = new SkillNotifierSettingsView(settings, _ => { }, quickslots);
        var slot = new QuickslotSlot(0, 1);

        view.Add(new PickedSlot(slot, null));
        view.Add(new PickedSlot(slot, null)); // the same slot again: the alternative look

        Assert.Equal(2, settings.Skills.Count);
        Assert.Equal(settings.Skills[0].Id, settings.Skills[1].AlternativeOf);
        Assert.All(settings.Skills, s => Assert.False(s.ShowBanner || s.PlaySound || s.Glow || s.BorderGlow));
    });
}
