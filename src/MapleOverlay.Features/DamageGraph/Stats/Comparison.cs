namespace MapleOverlay.Features.DamageGraph.Stats;

/// <summary>What is compared between fights. More is better for all of them.</summary>
internal enum Figure
{
    ActiveDps,
    Damage,
    Best30,
    AverageBurst,
    BurstShare,
}

/// <summary>One number beside those of the fights before.</summary>
/// <param name="IsBest">It is better than in every other fight compared, also later ones.</param>
internal sealed record ComparedFigure(Figure Figure, double Now, double? Last, double? Average, double? Best, bool IsBest);

/// <summary>A fight beside the others of the same character, kind and boss.</summary>
/// <param name="Others">How many others there are.</param>
/// <param name="LastName">The fight just before this one, as the store names it.</param>
/// <param name="NeedsBoss">A boss fight whose boss has no name yet: there is nothing to compare it with.</param>
internal sealed record Comparison(int Others, string? LastName, IReadOnlyList<ComparedFigure> Figures, bool NeedsBoss = false);
