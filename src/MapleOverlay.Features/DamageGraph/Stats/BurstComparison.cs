using MapleOverlay.Features.DamageGraph.Graph;

namespace MapleOverlay.Features.DamageGraph.Stats;

/// <summary>The bursts of one kind side by side, with what they come to on average.</summary>
/// <param name="Average">One number for each of <see cref="BurstNumbers"/>; null with fewer than two bursts that can be compared.</param>
internal sealed record BurstComparison(BurstKind Kind, IReadOnlyList<ComparedBurst> Bursts, IReadOnlyList<double?>? Average)
{
    /// <summary>One comparison for each kind there is, bursts first.</summary>
    public static IReadOnlyList<BurstComparison> Of(IReadOnlyList<BurstStats> bursts) =>
        [.. bursts.GroupBy(b => b.Kind).OrderBy(g => g.Key).Select(g => Of(g.Key, [.. g]))];

    /// <summary>The average of some bursts of one kind; null with fewer than two that can be compared.</summary>
    public static IReadOnlyList<double?>? AverageOf(IEnumerable<BurstStats> bursts) => bursts.ToList() is [var first, ..] some ? Of(first.Kind, some).Average : null;

    private static BurstComparison Of(BurstKind kind, List<BurstStats> bursts)
    {
        var rows = bursts.ConvertAll(b => (Burst: b, Numbers: BurstNumbers.Of(b)));
        // One that was cut short or not fully read is neither the best nor counted in an average; its first seconds are, if they were read.
        var fair = Enumerable.Range(0, BurstNumbers.Count)
            .Select(i => rows.Where(r => IsFair(r.Burst, i) && r.Numbers[i] is { Certainty: Certainty.Exact }).Select(r => r.Numbers[i]!.Value.Value).ToList())
            .ToList();
        var compared = kind != BurstKind.Unknown; // those may be bursts or mini bursts
        return new BurstComparison(kind,
            [.. rows.Select(r => new ComparedBurst(r.Burst, r.Numbers,
                [.. r.Numbers.Select((n, i) => compared && fair[i].Count > 1 && n is { Certainty: Certainty.Exact } && IsFair(r.Burst, i) && n.Value.Value >= fair[i].Max())]))],
            compared && fair[BurstNumbers.Damage].Count > 1 ? [.. fair.Select(f => f.Count > 0 ? f.Average() : (double?)null)] : null);

        static bool IsFair(BurstStats burst, int number) => BurstNumbers.IsOpening(number) || burst.BelowBest is not null;
    }
}

/// <param name="IsBest">For each number, whether it is the best of its kind; never so where there is nothing to compare with.</param>
internal sealed record ComparedBurst(BurstStats Burst, IReadOnlyList<Amount?> Numbers, IReadOnlyList<bool> IsBest);

/// <summary>The numbers bursts are compared by, in the order of the table's columns.</summary>
internal static class BurstNumbers
{
    public const int Damage = 0, Share = 1, Dps = 2, FirstOpening = 3;

    public static int HpLost => FirstOpening + FightStats.Openings.Length;

    public static int Count => HpLost + 1;

    public static bool IsOpening(int number) => number >= FirstOpening && number < HpLost;

    public static IReadOnlyList<Amount?> Of(BurstStats burst) =>
        [burst.Damage, burst.Share, burst.Damage is { } d && burst.Time.Seconds > 0 ? d with { Value = d.Value / burst.Time.Seconds } : null, .. burst.Opening, burst.HpLost];
}
