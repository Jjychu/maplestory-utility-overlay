using MapleOverlay.App.Pipeline;
using MapleOverlay.Calibration;
using MapleOverlay.Core;
using MapleOverlay.Features.DamageGraph;

namespace MapleOverlay.App.FightVideos;

/// <summary>What to look for in a video besides the damage, the boss bar and its HP %.</summary>
internal sealed record FightVideoSetup
{
    public IReadOnlyList<QuickslotWatch> Quickslots { get; init; } = [];

    public IReadOnlyList<ChargeWatch> Charges { get; init; } = [];

    public CountdownIcons Countdowns { get; init; } = CountdownIcons.None;

    public Func<string, bool> OwnsCharge { get; init; } = _ => false;

    /// <summary>What the features have set up, which names what is recorded.</summary>
    public IReadOnlyList<WatchedFeature> Features { get; init; } = [];

    public IReadOnlyList<RecordedSkill> Skills { get; init; } = [];

    public IReadOnlyList<RecordedBuff> Buffs { get; init; } = [];

    /// <summary>The character whose setup this is, for the graph's own arrangement; null for none.</summary>
    public string? Character { get; init; }

    /// <summary>The character's quickslot bar, for a video it can't be made out in; null: the one the app has now.</summary>
    public QuickslotBarSetup? Bar { get; init; }

    /// <summary>Whether the calibrated icons (buffs, the bind) are looked for.</summary>
    public bool UsesIcons { get; init; }

    /// <summary>Damage and boss HP only.</summary>
    public static FightVideoSetup DamageOnly { get; } = new();

    // It is in saved fights: never change it.
    internal const string OriginId = RecordedSkill.OriginId;

    /// <summary>The slots of the burst, the mini burst and the origin skill; any of them can be left out.</summary>
    public static FightVideoSetup Slots(QuickslotSlot? burst, QuickslotSlot? mini, QuickslotSlot? origin)
    {
        var watches = new List<QuickslotWatch>();
        var items = new List<WatchedItem>();
        void Add(string id, string name, QuickslotSlot? slot, bool isBurst)
        {
            if (slot is not null)
            {
                watches.Add(new QuickslotWatch(id, slot, Icon: null, NoFlash: isBurst, RecordOnly: true));
                items.Add(new WatchedItem(id, name, slot));
            }
        }
        Add(DamageGraphModule.BurstSkillId, "Burst", burst, isBurst: true);
        Add(DamageGraphModule.MiniBurstSkillId, "Mini Burst", mini, isBurst: true);
        Add(OriginId, "Origin", origin, isBurst: false);
        return new FightVideoSetup { Quickslots = watches, Features = [new WatchedFeature("Video", true, items)] };
    }
}

/// <summary>How the game's UI is drawn in a video.</summary>
/// <param name="Bar">Its quickslot bar, if it was seen.</param>
internal sealed record FightVideoLayout(string UiScale, QuickslotBarSetup? Bar);
