using MapleOverlay.Core;
using MapleOverlay.Core.Events;

namespace MapleOverlay.Features.DamageGraph;

/// <summary>Tells the uses of skills that another feature follows by their count: each time it goes down by 1.</summary>
/// <param name="find">The skill or buff with an id if it is switched on; null otherwise.</param>
internal sealed class CountedUses(Func<string, WatchedItem?> find, Action<ChargeUsed> used)
{
    private readonly Dictionary<string, (int Count, bool IsBuff)> _last = new(StringComparer.Ordinal);

    public void On(ChargeCountRead evt)
    {
        ArgumentNullException.ThrowIfNull(evt);
        if (find(evt.Id) is not { TicksDown: true } item)
        {
            _last.Remove(evt.Id);
            return;
        }
        var known = _last.TryGetValue(evt.Id, out var last);
        _last[evt.Id] = (evt.Count, item.IsBuff);
        if (known && last.Count - evt.Count == 1)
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
}
