namespace MapleOverlay.Features.DamageGraph.Stats;

/// <summary>
/// Remembers the figures of the fights that were read, by name, so that the next comparison doesn't read them again. Any
/// thread may use it.
/// </summary>
internal sealed class FightFiguresCache
{
    private readonly object _lock = new();
    private readonly Dictionary<string, FightFigures> _known = new(StringComparer.Ordinal);
    private int _forgotten;

    /// <summary>The figures of a fight, read now if they aren't known; null if it can't be read.</summary>
    public FightFigures? Of(IFightStore store, string name)
    {
        ArgumentNullException.ThrowIfNull(store);
        int forgotten;
        lock (_lock)
        {
            if (_known.TryGetValue(name, out var known))
            {
                return known;
            }
            forgotten = _forgotten;
        }
        if (store.Load(name) is not { } fight)
        {
            return null;
        }
        var figures = FightFigures.From(fight);
        lock (_lock)
        {
            if (forgotten == _forgotten) // else it may have been read before the change it was forgotten for
            {
                _known[name] = figures;
            }
        }
        return figures;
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
