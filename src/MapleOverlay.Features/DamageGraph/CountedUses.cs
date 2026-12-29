using MapleOverlay.Core;
using MapleOverlay.Core.Events;

namespace MapleOverlay.Features.DamageGraph;

/// <summary>Tells the uses of skills that another feature follows by their count, by the rule set there (<see cref="CountRule"/>).</summary>
/// <param name="find">The skill or buff with an id if it is switched on; null otherwise.</param>
internal sealed class CountedUses(Func<string, WatchedItem?> find, Action<ChargeUsed> used)
{
    private readonly Dictionary<string, (int Count, bool IsBuff)> _last = new(StringComparer.Ordinal);

    public void On(ChargeCountRead evt)
    {
        ArgumentNullException.ThrowIfNull(evt);
        if (find(evt.Id) is not { UsedBy: { } rule } item)
        {
            _last.Remove(evt.Id);
            return;
        }
        if (evt.NoNumber && !rule.NoNumberIsZero)
        {
            return; // couldn't be read: the last number stands
        }
        var known = _last.TryGetValue(evt.Id, out var last);
        _last[evt.Id] = (evt.Count, item.IsBuff);
        if (known && IsUse(rule, last.Count, evt.Count))
        {
            used(new ChargeUsed(evt.Id, evt.Timestamp));
        }
    }

    /// <summary>The quickslots can't be seen: the next number there says nothing of when it changed.</summary>
    public void QuickslotsUnseen()
    {
        foreach (var id in _last.Where(l => !l.Value.IsBuff).Select(l => l.Key).ToList())
        {
            _last.Remove(id);
        }
    }

    // A count that starts over may be read again only at 1.
    private static bool IsUse(CountRule rule, int before, int now) =>
        rule.At is { } at ? before < at && now >= at : before > 0 && (now == 0 || (now == 1 && before > 2));
}
