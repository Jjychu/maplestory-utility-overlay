using MapleOverlay.Features.DamageGraph.Graph;

namespace MapleOverlay.Features.DamageGraph.Stats;

/// <summary>The kinds of parts a fight is made of, to count or to leave out.</summary>
[Flags]
internal enum PartKinds
{
    None = 0,
    Origin = 1,

    /// <summary>Bursts without Origin; all of them if no skill was chosen as Origin.</summary>
    Burst = 2,
    Mini = 4,

    /// <summary>It wasn't read whether it was a burst or a mini burst.</summary>
    Unsure = 8,

    /// <summary>The time outside of bursts.</summary>
    Normal = 16,
    All = Origin | Burst | Mini | Unsure | Normal,
}

/// <summary>Tells the parts of a fight apart by their kinds.</summary>
internal static class PartKind
{
    public static IReadOnlyList<PartKinds> Each { get; } = [PartKinds.Origin, PartKinds.Burst, PartKinds.Mini, PartKinds.Unsure, PartKinds.Normal];

    public static PartKinds Of(BurstStats burst) => Of(burst.Kind, burst.WithOrigin);

    /// <param name="stats">The numbers the part is from.</param>
    public static PartKinds Of(FightPart part, FightStats stats) =>
        Of(part.Kind, stats.Bursts.FirstOrDefault(b => b.Kind == part.Kind && b.Number == part.Number)?.WithOrigin);

    /// <summary>The kinds there are.</summary>
    public static PartKinds In(FightStats stats) => stats.Parts.Aggregate(PartKinds.None, (all, p) => all | Of(p, stats));

    /// <summary>When the parts of some kinds were, in the order of time.</summary>
    public static IReadOnlyList<Span> Times(FightStats stats, PartKinds kinds) => [.. stats.Parts.Where(p => (Of(p, stats) & kinds) != 0).Select(p => p.Time)];

    private static PartKinds Of(BurstKind? kind, bool? withOrigin) => kind switch
    {
        null => PartKinds.Normal,
        BurstKind.MiniBurst => PartKinds.Mini,
        BurstKind.Unknown => PartKinds.Unsure,
        _ => withOrigin == true ? PartKinds.Origin : PartKinds.Burst,
    };
}
