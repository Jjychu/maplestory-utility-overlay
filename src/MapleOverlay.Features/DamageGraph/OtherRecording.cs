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

        /// <summary>It is a burst button: only the Skill Notifier can tell a burst from a mini burst.</summary>
        Bursts,

        /// <summary>It is off, but something else on its slot is recorded, such as the other look of the same skill.</summary>
        SlotRecorded,
    }

    public bool IsRecorded => Why is null;

    /// <summary>Whether the module's own list can take it.</summary>
    public bool CanRecord => Why == Off.SwitchedOff && (Item.IsBuff || Slot is not null);

    private QuickslotSlot? Slot => Item.Slot ?? Item.OffSlot;

    /// <summary>
    /// Everything the other features have set up but what the own list has too. The bursts' buffs are left out: they only
    /// help to tell which burst it was.
    /// </summary>
    public static IReadOnlyList<OtherRecording> Find(IReadOnlyList<WatchedFeature> features, IReadOnlyList<RecordedSkill> skills, IReadOnlyList<RecordedBuff> buffs)
    {
        var recordedSlots = features.Where(f => f.IsOn).SelectMany(f => f.Items).Where(i => i is { IsOn: true, IsBuff: false, Slot: not null }).Select(i => i.Slot).ToHashSet();
        return
        [
            .. from feature in features
               from item in feature.Items
               where !BurstCooldowns.IsBurstBuff(item.Id) || !item.IsBuff
               let row = new OtherRecording(item, feature.Name, WhyNot(feature, item))
               where !(item.IsBuff ? buffs.Any(b => b.Id == item.Id) : row.Slot is not null && skills.Any(s => s.Slot == row.Slot))
               select row,
        ];

        Off? WhyNot(WatchedFeature feature, WatchedItem item) =>
            feature.IsOn && item.IsOn ? null
            : item.Id is BurstCooldowns.BurstId or BurstCooldowns.MiniBurstId ? Off.Bursts
            : !item.IsBuff && recordedSlots.Contains(item.Slot ?? item.OffSlot) ? Off.SlotRecorded
            : Off.SwitchedOff;
    }
}
