using MapleOverlay.Features.DamageGraph.Graph;

namespace MapleOverlay.Features.DamageGraph.Stats;

/// <summary>How the time and the first seconds of bursts are counted. The same for every fight.</summary>
/// <param name="LeaveOut">The stretches without damage count nowhere: not in times, in the damage per second or in how long a skill waited.</param>
/// <param name="OriginFirst">How many seconds the start of a burst with Origin is.</param>
/// <param name="First">The same for every other burst and mini burst.</param>
internal sealed record Counting(bool LeaveOut = true, double OriginFirst = Counting.OriginAtFirst, double First = Counting.AtFirst)
{
    public const double OriginAtFirst = 24, AtFirst = 14, Fewest = 1, Most = 60;
}

/// <summary>The first seconds of a burst, or of some together, as far as they are in what is counted.</summary>
/// <param name="Seconds">How many there were: fewer than asked for in a shorter burst, 0 if a section begins after them.</param>
internal sealed record BurstStart(double Seconds, Amount? Damage, Amount? Share)
{
    public Amount? Dps => FightStats.Rate(Damage, Seconds);
}

/// <summary>One burst or mini burst.</summary>
/// <param name="Number">Counted from 1 in the order of time, bursts and mini bursts each for themselves.</param>
/// <param name="WithOrigin">Whether Origin was used in it, or shortly before as chosen; null if no skill was chosen as Origin.</param>
/// <param name="Seconds">How long it was, without what is left out.</param>
/// <param name="Start">Its first seconds.</param>
/// <param name="BelowBest">How far its damage is below the best of its kind, 0 to 1; 0 for the best, null where it isn't known exactly.</param>
internal sealed record BurstStats(
    BurstKind Kind, int Number, Span Time, bool? WithOrigin, double Seconds, Amount? Damage, Amount? Share, BurstStart Start, Amount? HpLost, double? BelowBest)
{
    /// <summary>It lasted as long as its kind does and none of it is cut off, and its damage is known exactly: it can be compared with others.</summary>
    public bool IsWhole { get; init; }

    /// <summary>Why its end isn't certain; null if it was seen.</summary>
    public string? Unseen { get; init; }
}

/// <summary>What some of the bursts come to.</summary>
/// <param name="Start">The first seconds of each, together.</param>
internal sealed record BurstSum(int Count, double Seconds, Amount? Damage, Amount? Share, BurstStart Start)
{
    public Amount? Dps => FightStats.Rate(Damage, Seconds);
}

/// <summary>All bursts or all mini bursts together. Only those whose damage is known exactly and that weren't cut short count.</summary>
internal sealed record BurstGroup(BurstKind Kind, int Count, double Average, double Best, double Worst);

/// <summary>A burst, a mini burst or the time between two of them, and the skills used in it.</summary>
/// <param name="Kind">Null for the time outside of bursts.</param>
/// <param name="Number">Counted from 1 over the whole fight, each kind for itself.</param>
/// <param name="Used">Each skill used in it, in the order of first use.</param>
internal sealed record FightPart(BurstKind? Kind, int Number, Span Time, IReadOnlyList<PartUse> Used)
{
    /// <summary>How long it was, without what is left out.</summary>
    public double Seconds { get; init; }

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
    /// in a fight saved without ready times; together fewer than <see cref="Uses"/> where that wasn't seen for some.
    /// </summary>
    public int? OffCooldown { get; init; }

    /// <inheritdoc cref="OffCooldown"/>
    public int? FromSkips { get; init; }

    /// <summary>The other uses: how the skill came ready for them wasn't seen.</summary>
    public int? NotSeen => Uses - OffCooldown - FromSkips;

    /// <summary>How long it stood ready before its uses; null if it wasn't seen coming ready for any.</summary>
    public SkillWaits? Waits { get; init; }

    /// <summary>It has charges and no cooldown that tells anything (Ascent): nothing is said of how it came ready.</summary>
    public bool HasCharges { get; init; }
}

/// <summary>How a skill had come ready for a use.</summary>
internal enum UseWay
{
    NaturalCooldown,
    Skip,
    NotSeen,

    /// <summary>A use of a skill with charges.</summary>
    Charge,
}

/// <summary>One use of a skill.</summary>
internal readonly record struct SkillUsed(string Id, double Seconds, UseWay Way);

/// <summary>
/// How long a skill stood ready before it was used, without changes of phase and what is left out. Only of the uses it was
/// seen coming ready for: their number is that of the four last ones together.
/// </summary>
/// <param name="Within1">Used less than 1 s after it came ready.</param>
/// <param name="Within2">After 1 s to less than 2 s.</param>
/// <param name="Within5">After 2 s to 5 s.</param>
/// <param name="Over5">After more than 5 s.</param>
internal readonly record struct SkillWaits(double Average, double Longest, int Within1, int Within2, int Within5, int Over5)
{
    public static SkillWaits? Of(IReadOnlyCollection<double> waits) => waits.Count == 0 ? null
        : new(waits.Average(), waits.Max(), waits.Count(w => w < 1), waits.Count(w => w is >= 1 and < 2), waits.Count(w => w is >= 2 and <= 5), waits.Count(w => w > 5));
}

/// <summary>The bind, Ring of Restraint or a buff: how long it was up and the damage done in that time.</summary>
/// <param name="Id">Null for the bind.</param>
/// <param name="Seconds">Without what is left out.</param>
/// <param name="Share">Of the time that is counted, 0 to 1.</param>
internal sealed record BuffStats(string? Id, double Seconds, double Share)
{
    /// <summary>The damage done while it was up, by whatever; null if it isn't known.</summary>
    public Amount? Damage { get; init; }

    /// <summary>Of all damage, 0 to 1.</summary>
    public Amount? DamageShare { get; init; }

    public Amount? Dps => FightStats.Rate(Damage, Seconds);
}

/// <summary>One time that a buff or the bind was up.</summary>
/// <param name="Seconds">How long, without what is left out.</param>
/// <param name="InBurst">How many of its seconds were in a burst or mini burst.</param>
/// <param name="Burst">The one most of those were in; null if it was up outside of all.</param>
internal sealed record BuffTime(Span Time, double Seconds, Amount? Damage, Amount? Share, double InBurst, (BurstKind Kind, int Number)? Burst)
{
    public Amount? Dps => FightStats.Rate(Damage, Seconds);

    /// <summary>Why its end isn't certain; null if it was seen.</summary>
    public string? Unseen { get; init; }

    /// <summary>Each skill used in that time, in the order of first use.</summary>
    public IReadOnlyList<PartUse> Used { get; init; } = [];
}

/// <summary>A buff or the bind (<see cref="BuffStats.Id"/> null), all of it together and each time it was up.</summary>
internal sealed record BuffDetail(BuffStats All, IReadOnlyList<BuffTime> Times)
{
    /// <summary>While the bind was up too; null if it never was, and for the bind itself.</summary>
    public BuffStats? InBind { get; init; }
}

/// <summary>
/// The numbers of one fight. What wasn't read is never taken for a time without damage; a number that part of is missing from
/// says so (<see cref="Certainty"/>) or is null.
/// </summary>
internal sealed partial record FightStats
{
    /// <summary>Of no part of the fight.</summary>
    public static FightStats Nothing { get; } = new() { Length = 0 };

    /// <summary>How long it is, without what is left out.</summary>
    public required double Length { get; init; }

    /// <summary>The stretches without damage in it, whether they are left out or not.</summary>
    public double WithoutDamage { get; init; }

    /// <summary>When those were.</summary>
    public IReadOnlyList<Span> NoDamage { get; init; } = [];

    /// <summary>The sections of the fight all numbers are of, taken together, in the order of time; none for the whole fight.</summary>
    public IReadOnlyList<Span> Sections { get; init; } = [];

    /// <summary>The section, if it is just one.</summary>
    public Span? Section => Sections is [var only] ? only : null;

    /// <summary>The bursts and the times between them, in the order of time.</summary>
    public IReadOnlyList<FightPart> Parts { get; init; } = [];

    /// <summary>In how much of it the damage was read, 0 to 1.</summary>
    public double ReadShare { get; init; }

    public Amount? Damage { get; init; }

    /// <summary>All damage over all the time that is counted, so that the three numbers agree with each other.</summary>
    public Amount? Dps => Rate(Damage, Length);

    /// <summary>The share of all damage that was done in bursts and mini bursts.</summary>
    public Amount? InBursts { get; init; }

    public IReadOnlyList<BurstStats> Bursts { get; init; } = [];

    /// <summary>The bursts the player wants left out: they are in no other number of bursts, and their time counts as outside of bursts.</summary>
    public IReadOnlyList<BurstStats> Ignored { get; init; } = [];

    /// <summary>The bursts and the mini bursts, those there are.</summary>
    public IReadOnlyList<BurstGroup> Groups { get; init; } = [];

    /// <summary>All bursts together, with Origin and without; mini bursts aren't in it. Null without any.</summary>
    public BurstSum? AllBursts { get; init; }

    public IReadOnlyList<SkillStats> Skills { get; init; } = [];

    /// <summary>Every use of them, in the order of time.</summary>
    public IReadOnlyList<SkillUsed> Uses { get; init; } = [];

    /// <summary>False in fights saved before ready times were: then no use is told apart.</summary>
    public bool HasReadyTimes { get; init; }

    /// <summary>The bind first, then Ring of Restraint if it was chosen, then the buffs.</summary>
    public IReadOnlyList<BuffStats> Buffs { get; init; } = [];

    /// <summary>Those of <see cref="Buffs"/> that were up, in the same order, with each time.</summary>
    public IReadOnlyList<BuffDetail> Details { get; init; } = [];
}
