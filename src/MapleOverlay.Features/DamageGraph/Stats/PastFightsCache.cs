using MapleOverlay.Features.DamageGraph.Graph;

namespace MapleOverlay.Features.DamageGraph.Stats;

/// <summary>
/// Remembers the figures of the fights that were read, by name, so that the next comparison doesn't read them again. Any
/// thread may use it.
/// </summary>
internal sealed class FightFiguresCache
{
    private readonly object _lock = new();
    private readonly Dictionary<string, (FightFigures Figures, BurstRules Rules)> _known = new(StringComparer.Ordinal);
    private int _forgotten;

    /// <summary>The figures of a fight, read now if they aren't known; null if it can't be read.</summary>
    public FightFigures? Of(IFightStore store, string name, Func<string?, BurstRules>? rules = null)
    {
        ArgumentNullException.ThrowIfNull(store);
        int forgotten;
        lock (_lock)
        {
            // Those worked out when something else counted as a burst are of no use.
            if (_known.TryGetValue(name, out var known) && known.Rules == RulesOf(known.Figures.Character))
            {
                return known.Figures;
            }
            forgotten = _forgotten;
        }
        if (store.Load(name) is not { } fight)
        {
            return null;
        }
        var figures = FightFigures.From(fight, RulesOf(fight.Character));
        lock (_lock)
        {
            if (forgotten == _forgotten) // else it may have been read before the change it was forgotten for
            {
                _known[name] = (figures, RulesOf(fight.Character));
            }
        }
        return figures;

        BurstRules RulesOf(string? character) => rules?.Invoke(character) ?? BurstRules.Usual;
    }

    /// <summary>The fight was changed or deleted.</summary>
    public void Forget(string name)
    {
        lock (_lock)
        {
            _known.Remove(name);
            _forgotten++;
        }
    }
}
