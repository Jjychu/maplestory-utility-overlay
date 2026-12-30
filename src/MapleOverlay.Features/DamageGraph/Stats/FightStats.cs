using MapleOverlay.Features.DamageGraph.Graph;

namespace MapleOverlay.Features.DamageGraph.Stats;

/// <summary>One burst or mini burst.</summary>
/// <param name="Number">Counted from 1 in the order of time, bursts and mini bursts each for themselves.</param>
/// <param name="WithOrigin">Whether Origin was used in it, or shortly before as chosen; null if no skill was chosen as Origin.</param>
/// <param name="Opening">The damage of its first <see cref="FightStats.Openings"/> seconds; null where it is shorter than that or wasn't read.</param>
/// <param name="BelowBest">How far its damage is below the best of its kind, 0 to 1; 0 for the best, null where it isn't known exactly.</param>
internal sealed record BurstStats(
    BurstKind Kind, int Number, Span Time, bool? WithOrigin, Amount? Damage, Amount? Share, IReadOnlyList<Amount?> Opening, Amount? HpLost, double? BelowBest)
{
    /// <summary>It lasted as long as its kind does and none of it is cut off, and its damage is known exactly: it can be compared with others.</summary>
    public bool IsWhole { get; init; }
}

/// <summary>All bursts or all mini bursts together. Only those whose damage is known exactly and that weren't cut short count.</summary>
internal sealed record BurstGroup(BurstKind Kind, int Count, double Average, double Best, double Worst);

/// <summary>A burst, a mini burst or the time between two of them, and the skills used in it.</summary>
/// <param name="Kind">Null for the time outside of bursts.</param>
/// <param name="Number">Counted from 1 over the whole fight, each kind for itself.</param>
/// <param name="Used">Each skill used in it, in the order of first use.</param>
internal sealed record FightPart(BurstKind? Kind, int Number, Span Time, IReadOnlyList<PartUse> Used)
{
    public Amount? Damage { get; init; }

    /// <summary>Of all damage, 0 to 1.</summary>
    public Amount? Share { get; init; }
}

/// <summary>A skill in a part of the fight: how often it was used, and how many of those uses came after a skipped or reset cooldown.</summary>
internal readonly record struct PartUse(string Id, int Uses, int FromSkips);

/// <summary>One skill.</summary>
internal sealed record SkillStats(string Id, int Uses, int InBurst)
{
    /// <summary>
    /// Uses after the cooldown had run out, the first of the fight among them, and uses after it was skipped or reset. Both null
    /// if the skill was never seen coming ready; together fewer than <see cref="Uses"/> where that wasn't seen for some.
    /// </summary>
    public int? OffCooldown { get; init; }

    /// <inheritdoc cref="OffCooldown"/>
    public int? FromSkips { get; init; }
}

/// <summary>The bind, Ring of Restraint or a buff: how long it was up and the damage done in that time.</summary>
/// <param name="Id">Null for the bind.</param>
/// <param name="Share">Of the fight without the changes of phase, 0 to 1.</param>
internal sealed record BuffStats(string? Id, double Seconds, double Share)
{
    /// <summary>The damage done while it was up, by whatever; null if it isn't known.</summary>
    public Amount? Damage { get; init; }

    /// <summary>Of all damage, 0 to 1.</summary>
    public Amount? DamageShare { get; init; }
}

/// <summary>
/// The numbers of one fight. What wasn't read is never taken for a time without damage; a number that part of is missing from
/// says so (<see cref="Certainty"/>) or is null.
/// </summary>
internal sealed partial record FightStats
{
    /// <summary>The first seconds of a burst that are looked at by themselves.</summary>
    public static readonly double[] Openings = [14, 20, 24];

    public required double Length { get; init; }

    /// <summary>The section of the fight all numbers are of; null for the whole fight.</summary>
    public Span? Section { get; init; }

    /// <summary>The bursts and the times between them, in the order of time.</summary>
    public IReadOnlyList<FightPart> Parts { get; init; } = [];

    /// <summary>In how much of it the damage was read, 0 to 1.</summary>
    public double ReadShare { get; init; }

    public Amount? Damage { get; init; }

    /// <summary>Damage per second without the changes of phase, stretches without damage and what wasn't read.</summary>
    public double? ActiveDps { get; init; }

    public double ActiveSeconds { get; init; }

    /// <summary>The share of all damage that was done in bursts and mini bursts.</summary>
    public Amount? InBursts { get; init; }

    public IReadOnlyList<BurstStats> Bursts { get; init; } = [];

    /// <summary>The bursts and the mini bursts, those there are.</summary>
    public IReadOnlyList<BurstGroup> Groups { get; init; } = [];

    public IReadOnlyList<SkillStats> Skills { get; init; } = [];

    /// <summary>False in fights saved before ready times were: then no use is told apart.</summary>
    public bool HasReadyTimes { get; init; }

    /// <summary>The bind first, then Ring of Restraint if it was chosen, then the buffs.</summary>
    public IReadOnlyList<BuffStats> Buffs { get; init; } = [];
}
