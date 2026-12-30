using MapleOverlay.Features.DamageGraph.Graph;
using MapleOverlay.Features.DamageGraph.Stats;

namespace MapleOverlay.Features.Tests.DamageGraph.Stats;

public class BurstComparisonTests
{
    private static Amount? Exact(double? value) => value is { } v ? new Amount(v, Certainty.Exact) : null;

    private static BurstStats Of(BurstKind kind, int number, double seconds, double damage, double? belowBest, params double?[] opening) =>
        new(kind, number, new Span(100, 100 + seconds), null, Exact(damage), Exact(damage / 1000), [.. opening.Select(Exact)], null, belowBest);

    [Fact]
    public void Each_number_has_its_own_best_and_average()
    {
        var bursts = BurstComparison.Of([Of(BurstKind.Burst, 1, 30, 300, 0, 100, 200, 250), Of(BurstKind.Burst, 2, 30, 240, 0.2, 160, 180, 200)]).Single();

        Assert.Equal([true, true, true, false, true, true, false], bursts.Bursts[0].IsBest);
        Assert.Equal([false, false, false, true, false, false, false], bursts.Bursts[1].IsBest);
        Assert.Equal([270, 0.27, 9, 130, 190, 225, null], bursts.Average!.Select(a => a is { } v ? Math.Round(v, 6) : (double?)null));
        Assert.Equal(10, bursts.Bursts[0].Numbers[BurstNumbers.Dps]!.Value.Value);
    }

    [Fact]
    public void One_that_was_cut_short_counts_only_with_its_first_seconds()
    {
        // The last is cut by the end of the fight: its damage per second is high because only its start is there.
        var bursts = BurstComparison.Of(
            [Of(BurstKind.Burst, 1, 30, 300, 0, 100, 200, 250), Of(BurstKind.Burst, 2, 30, 240, 0.2, 160, 180, 200), Of(BurstKind.Burst, 3, 15, 270, null, 220, null, null)]).Single();

        Assert.Equal([false, false, false, true, false, false, false], bursts.Bursts[2].IsBest);
        Assert.Equal((270, 9, 160), (bursts.Average![BurstNumbers.Damage], bursts.Average[BurstNumbers.Dps], bursts.Average[BurstNumbers.FirstOpening]));
    }

    [Fact]
    public void Kinds_are_kept_apart_and_one_alone_is_not_the_best()
    {
        var kinds = BurstComparison.Of([Of(BurstKind.MiniBurst, 1, 20, 90, 0, 60, 90, null), Of(BurstKind.Burst, 1, 30, 300, 0, 100, 200, 250),
            Of(BurstKind.Unknown, 1, 20, 50, 0, 40, 50, null), Of(BurstKind.Unknown, 2, 20, 60, 0, 50, 60, null)]);

        Assert.Equal([BurstKind.Burst, BurstKind.MiniBurst, BurstKind.Unknown], kinds.Select(k => k.Kind));
        Assert.All(kinds, k => Assert.Null(k.Average));
        Assert.DoesNotContain(true, kinds.SelectMany(k => k.Bursts).SelectMany(b => b.IsBest));
    }

    [Fact]
    public void What_was_only_partly_read_is_never_the_best()
    {
        var part = Of(BurstKind.Burst, 3, 30, 900, null, 900, 900, 900) with { Damage = new Amount(900, Certainty.AtLeast), Opening = [new Amount(900, Certainty.AtLeast), null, null] };
        var bursts = BurstComparison.Of([Of(BurstKind.Burst, 1, 30, 300, 0, 100, 200, 250), Of(BurstKind.Burst, 2, 30, 240, 0.2, 160, 180, 200), part]).Single();

        Assert.DoesNotContain(true, bursts.Bursts[2].IsBest);
        Assert.Equal(Certainty.AtLeast, bursts.Bursts[2].Numbers[BurstNumbers.Dps]!.Value.Certainty);
        Assert.Equal(270, bursts.Average![BurstNumbers.Damage]);
    }
}
