using MapleOverlay.Core.Events;

namespace MapleOverlay.Vision.Charges;

/// <summary>
/// Tells the uses of a skill with charges from the count on its quickslot: each charge fewer is one. Made for recording, so
/// it takes its time: a new count is believed only once it stayed for a while with the bar showing. As the bar fades out or
/// in, or a window passes over it, other numbers or none are read for a moment.
/// </summary>
/// <param name="most">The most charges the skill can have; a higher number is misread.</param>
internal sealed class ChargeUseCounter(string id, int most)
{
    /// <summary>How long a new count has to stay.</summary>
    public static readonly TimeSpan Settle = TimeSpan.FromSeconds(0.4);

    public string Id => id;

    /// <summary>The count last believed; null before the first.</summary>
    public int? Count => _count;

    /// <summary>How long no number has to stay to be zero when no cooldown shows either.</summary>
    public static readonly TimeSpan SettleBlank = TimeSpan.FromSeconds(2);

    /// <summary>After a longer time unseen the count says nothing about uses: it may be another character's.</summary>
    public static readonly TimeSpan UnseenFor = TimeSpan.FromSeconds(20);

    private readonly SortedDictionary<int, TimeSpan> _firstSeen = [];
    private int? _count;
    private TimeSpan _countSeen;
    private int? _next;
    private TimeSpan _nextSince;
    private bool _wasUnseen;
    private int _toldAlready;

    /// <summary>
    /// The first cast of a charge was told by its frame (<see cref="CastCounter"/>), which covers the number: the count is
    /// seen going down only afterwards, and isn't another use.
    /// </summary>
    public void ToldAlready() => _toldAlready++;

    /// <param name="read">The number on the slot; null for none, with the icon in sight.</param>
    /// <param name="onCooldown">A cooldown shows on the slot.</param>
    public void Look(int? read, bool onCooldown, TimeSpan at, IEventPublisher events)
    {
        if (read > most)
        {
            _next = null;
            return;
        }
        var count = read ?? 0;
        if (count == _count)
        {
            Believe(count, at);
            return;
        }
        if (count != _next)
        {
            (_next, _nextSince) = (count, at);
            _firstSeen.TryAdd(count, at);
        }
        if (at - _nextSince < (read is null && !onCooldown ? SettleBlank : Settle))
        {
            return;
        }
        if (read is null && !onCooldown && _count > 1 && !_firstSeen.ContainsKey(1))
        {
            return; // the last charge wasn't seen: more likely the icon shows no count just now
        }
        if (_count is { } before)
        {
            TellUses(before, count, events);
        }
        Believe(count, at);
    }

    /// <summary>The slot can't be seen. A count that is lower afterwards was used meanwhile.</summary>
    public void Unseen(TimeSpan at)
    {
        _next = null;
        _firstSeen.Clear();
        _wasUnseen = true;
        if (at - _countSeen > UnseenFor)
        {
            _count = null;
        }
    }

    private void Believe(int count, TimeSpan at)
    {
        (_count, _countSeen, _next, _wasUnseen, _toldAlready) = (count, at, null, false, 0);
        _firstSeen.Clear();
    }

    // The last use at the first sight of the new count, the ones before where their counts were seen. Those that went by too
    // fast are spread from the last sight of the old count on. Unseen, all that is known is that they came after that.
    private void TellUses(int before, int now, IEventPublisher events)
    {
        var at = _countSeen;
        for (var left = before - 1; left >= now; left--)
        {
            if (!_wasUnseen)
            {
                if (_firstSeen.TryGetValue(left, out var seen))
                {
                    at = seen > at ? seen : at;
                }
                else if (left < before - 1)
                {
                    // At least the use of the lowest count was seen: halfway to the next one that was.
                    var next = _firstSeen.Last(s => s.Key < left).Value;
                    at += next > at ? (next - at) / 2 : TimeSpan.Zero;
                }
            }
            if (_toldAlready > 0)
            {
                _toldAlready--;
                continue;
            }
            // Kept in the log: a use too many can only be traced by what was read.
            System.Diagnostics.Trace.TraceInformation($"A use of {id} was counted from its number going from {before} to {now}{(_wasUnseen ? " while out of sight" : "")}.");
            events.Publish(new ChargeUsed(id, at));
        }
    }
}
