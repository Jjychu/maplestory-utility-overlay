using MapleOverlay.Features.DamageGraph.Graph;

namespace MapleOverlay.Features.DamageGraph.Stats;

/// <summary>Compares a fight with the saved ones of the same character, kind and boss.</summary>
internal static class PastFights
{
    /// <summary>Reads the fights the cache doesn't know yet: not for the UI thread.</summary>
    /// <param name="rules">What counts as a burst for a character, asked on this thread; the usual if left out.</param>
    public static Comparison Compare(IFightStore store, string name, FightFiguresCache cache, CancellationToken stop, Func<string?, BurstRules>? rules = null)
    {
        ArgumentNullException.ThrowIfNull(store);
        ArgumentNullException.ThrowIfNull(name);
        ArgumentNullException.ThrowIfNull(cache);
        stop.ThrowIfCancellationRequested();
        if (cache.Of(store, name, rules) is not { } own)
        {
            return new Comparison(0, null, []);
        }
        if (own is { Kind: FightKind.Boss, Boss: null })
        {
            return new Comparison(0, null, [], NeedsBoss: true);
        }

        var others = new List<FightFigures>();
        var (isOlder, lastName, last) = (false, (string?)null, (FightFigures?)null);
        foreach (var other in store.List()) // newest first
        {
            stop.ThrowIfCancellationRequested();
            if (other == name)
            {
                isOlder = true;
                continue;
            }
            if (cache.Of(store, other, rules) is not { } fight || !fight.IsLike(own))
            {
                continue;
            }
            others.Add(fight);
            if (isOlder && last is null)
            {
                (lastName, last) = (other, fight);
            }
        }
        return new Comparison(others.Count, lastName, [.. Enum.GetValues<Figure>().Where(own.Values.ContainsKey).Select(figure =>
        {
            var now = own.Values[figure];
            var known = others.Select(o => o.Of(figure)).OfType<double>().ToList();
            double? best = known.Count > 0 ? known.Max() : null;
            return new ComparedFigure(figure, now, last?.Of(figure), known.Count > 0 ? known.Average() : null, best, now > best);
        })]);
    }
}

/// <summary>What is kept of a fight to compare it with others.</summary>
/// <param name="Boss">Without spaces around it; null for none.</param>
/// <param name="Values">Only the figures that are known exactly.</param>
internal sealed record FightFigures(FightKind Kind, string? Character, string? Boss, IReadOnlyDictionary<Figure, double> Values)
{
    public static FightFigures From(SavedFight fight, BurstRules rules)
    {
        ArgumentNullException.ThrowIfNull(fight);
        var stats = FightStats.Of(new FightGraph(fight, rules), new StatChoices()); // no choice changes any of the figures
        var values = new Dictionary<Figure, double>();
        Add(Figure.ActiveDps, stats.ActiveDps);
        Add(Figure.Damage, Exact(stats.Damage));
        Add(Figure.Best30, Exact(stats.Best30?.Damage));
        Add(Figure.AverageBurst, stats.Groups.FirstOrDefault(g => g.Name == "Bursts")?.Average);
        Add(Figure.BurstShare, Exact(stats.BurstShare));
        return new FightFigures(fight.Kind, fight.Character, string.IsNullOrWhiteSpace(fight.Boss) ? null : fight.Boss.Trim(), values);

        void Add(Figure figure, double? value)
        {
            if (value is { } known)
            {
                values[figure] = known;
            }
        }

        static double? Exact(Amount? amount) => amount is { Certainty: Certainty.Exact } known ? known.Value : null;
    }

    public double? Of(Figure figure) => Values.TryGetValue(figure, out var value) ? value : null;

    public bool IsLike(FightFigures other) =>
        Kind == other.Kind && Character == other.Character
        && (Kind != FightKind.Boss || string.Equals(Boss, other.Boss, StringComparison.OrdinalIgnoreCase));
}
