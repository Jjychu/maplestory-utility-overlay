using MapleOverlay.Core;
using MapleOverlay.Features.Common;

namespace MapleOverlay.Features.DamageGraph;

/// <summary>Something another feature has set up, as the list of what gets recorded shows it.</summary>
/// <param name="Feature">The feature's name as the player sees it.</param>
/// <param name="Why">Why it isn't recorded; null if it is.</param>
internal sealed record OtherRecording(WatchedItem Item, string Feature, OtherRecording.Off? Why)
{
    internal enum Off
    {
        /// <summary>It or its feature is switched off.</summary>
        SwitchedOff,

        /// <summary>It is on there, but the player leaves it out of fights.</summary>
        LeftOut,

        /// <summary>It is off, but something else on its slot is recorded, such as the other look of the same skill.</summary>
        SlotRecorded,
    }

    public bool IsRecorded => Why is null;

    /// <summary>Whether the module's own list can take it.</summary>
    public bool CanRecord => Why == Off.LeftOut || (Why == Off.SwitchedOff && (Item.IsBuff || Slot is not null));

    private QuickslotSlot? Slot => Item.Slot ?? Item.OffSlot;

    /// <summary>
    /// Everything the other features have set up but what the own list has too. The bursts' buttons are left out,
    /// as they have rows of their own, and their buffs, which only help to tell which burst it was.
    /// </summary>
    public static IReadOnlyList<OtherRecording> Find(IReadOnlyList<WatchedFeature> features, IReadOnlyList<RecordedSkill> skills, IReadOnlyList<RecordedBuff> buffs, IReadOnlySet<string>? leftOut = null)
    {
        var recordedSlots = features.Where(f => f.IsOn).SelectMany(f => f.Items).Where(i => i is { IsOn: true, IsBuff: false, Slot: not null } && leftOut?.Contains(i.Id) != true).Select(i => i.Slot).ToHashSet();
        return
        [
            .. from feature in features
               from item in feature.Items
               where !BurstCooldowns.IsBurstBuff(item.Id) && item.Id != BurstCooldowns.MiniBurstId
               let row = new OtherRecording(item, feature.Name, WhyNot(feature, item))
               where !(item.IsBuff ? buffs.Any(b => b.Id == item.Id) : row.Slot is not null && skills.Any(s => s.Slot == row.Slot))
               select row,
        ];

        Off? WhyNot(WatchedFeature feature, WatchedItem item) =>
            feature.IsOn && item.IsOn ? leftOut?.Contains(item.Id) == true ? Off.LeftOut : null
            : !item.IsBuff && recordedSlots.Contains(item.Slot ?? item.OffSlot) ? Off.SlotRecorded
            : Off.SwitchedOff;
    }
}
