using MapleOverlay.App.Pipeline;
using MapleOverlay.Calibration;
using MapleOverlay.Core;
using MapleOverlay.Core.Calibration;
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

    /// <summary>The icons boxed in the video itself, in place of the calibrated ones; null for none.</summary>
    public CalibrationProfile? Icons { get; init; }

    /// <summary>
    /// Pictures from the video of what is looked for, by its id (<see cref="KnownIcons.BossBind"/> for the bind). They are
    /// saved with the fights, as nothing set up for the game need have them.
    /// </summary>
    public IReadOnlyDictionary<string, TemplateImageData> Pictures { get; init; } = new Dictionary<string, TemplateImageData>();

    /// <summary>Those of what is in a fight; null for none.</summary>
    public IReadOnlyDictionary<string, RecordedPicture>? PicturesIn(SavedFight fight)
    {
        ArgumentNullException.ThrowIfNull(fight);
        var seen = fight.Marks.Select(m => m.Type is FightMarkTypes.BindAppeared ? KnownIcons.BossBind : m.Id).OfType<string>().ToHashSet(StringComparer.Ordinal);
        var pictures = Pictures.Select(p => (Id: RecordedSkill.IdInFight(p.Key), Picture: RecordedPicture.From(p.Value)!))
            .Where(p => seen.Contains(p.Id)).ToDictionary(p => p.Id, p => p.Picture, StringComparer.Ordinal);
        return pictures.Count > 0 ? pictures : null;
    }

    /// <summary>Whether there is a buff to look for, which takes its icon.</summary>
    public bool HasBuffs => Buffs.Count > 0 || Features.Any(f => f.IsOn && f.Items.Any(i => i is { IsOn: true, IsBuff: true }));

    /// <summary>Damage and boss HP only.</summary>
    public static FightVideoSetup DamageOnly { get; } = new();
}

/// <summary>How the game's UI is drawn in a video.</summary>
/// <param name="Bar">Its quickslot bar, if it was seen.</param>
internal sealed record FightVideoLayout(string UiScale, QuickslotBarSetup? Bar);
