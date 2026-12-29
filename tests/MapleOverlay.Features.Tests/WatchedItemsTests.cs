using MapleOverlay.Core;
using MapleOverlay.Features.Charges;
using MapleOverlay.Features.Fatal;
using MapleOverlay.Features.SkillNotifier;
using MapleOverlay.Features.Summons;

namespace MapleOverlay.Features.Tests;

/// <summary>What each feature says it has set up (<see cref="IWatchedItems"/>): the ids of its events, named.</summary>
public class WatchedItemsTests
{
    private static readonly QuickslotSlot A = new(0, 1);

    [Fact]
    public void The_skill_notifier_names_its_skills_the_burst_buttons_and_the_burst_buffs()
    {
        var module = new SkillNotifierModule();
        var on = module.Settings.AddSkill("Orbit")!;
        on.Slot = A;
        on.Enabled = true;
        var off = module.Settings.AddSkill("Shield")!;
        off.Slot = new QuickslotSlot(0, 2);
        off.Enabled = false;

        var items = module.WatchedItems;

        Assert.Equal(new WatchedItem(on.Id, "Orbit", A), items[0]);
        Assert.Equal(new WatchedItem(off.Id, "Shield", null, IsOn: false, OffSlot: new QuickslotSlot(0, 2)), items[1]);
        Assert.Contains(items, i => i.Id == "skill-notifier-mini-burst" && i.Name.Length > 0);
        // Every cell it asks to have watched is there with its slot.
        Assert.All(module.QuickslotWatches, w => Assert.Contains(items, i => i.Id == w.SkillId && i.Slot == w.Slot && i.IsOn));
    }

    [Fact]
    public void A_summon_has_a_slot_only_while_that_slot_is_watched()
    {
        var module = new SummonTimersModule();
        var summon = module.Settings.AddClassSummon("Fountain")!;
        summon.Enabled = true;
        summon.Slot = A;
        summon.Glow = summon.GlowWhenReady = true;
        Assert.Contains(new WatchedItem(summon.Id, "Fountain", A, IsBuff: true), module.WatchedItems);

        summon.GlowWhenReady = false;
        Assert.Contains(new WatchedItem(summon.Id, "Fountain", IsBuff: true), module.WatchedItems);
    }

    [Fact]
    public void The_charge_tracker_names_its_buffs_and_not_its_quickslot_skills()
    {
        var module = new ChargeTrackerModule();
        module.AddQuickslotSkill(A, null);
        var buff = module.AddBuff()!;

        Assert.Equal([new WatchedItem(buff.Id, buff.Name, IsBuff: true)], module.WatchedItems);
    }

    [Fact]
    public void Fatal_is_named() => Assert.Equal([new WatchedItem("fatal", "Fatal", IsBuff: true)], new FatalModule().WatchedItems);
}
