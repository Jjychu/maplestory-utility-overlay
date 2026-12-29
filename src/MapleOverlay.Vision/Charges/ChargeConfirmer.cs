using MapleOverlay.Core.Events;

namespace MapleOverlay.Vision.Charges;

/// <summary>
/// Publishes <see cref="ChargeCountRead"/> when the count changes: at once for a clean read, so fast counts keep up, and
/// after the same count on two looks in a row for a poorer one or one far from the last (<see cref="Step"/>), which may be
/// misread. Some skills show no number at zero, so two looks in a row that see none publish 0, marked as "no number"; a single one (a flash over the icon) keeps the last count, as does a time it
/// can't be seen (<see cref="Hold"/>). On the quickslot bar, which fades out and in around a cutscene and is misread for some
/// frames then, a far count, and any new one after the bar was gone, has to stay for a moment.
/// </summary>
internal sealed class ChargeConfirmer(string id, bool onBar = false)
{
    /// <summary>A count further than this from the last one needs a second look, however clean.</summary>
    public const int Step = 3;

    /// <summary>How long a far count has to be read on the quickslot bar.</summary>
    public static readonly TimeSpan FarFor = TimeSpan.FromSeconds(0.25);

    /// <summary>How long a new count has to be read after the bar was gone.</summary>
    public static readonly TimeSpan BackFor = TimeSpan.FromSeconds(0.4);

    private int? _candidate;
    private TimeSpan? _doubtedSince;
    private bool _wasGone;
    private int? _last;
    private (int Count, bool NoNumber)? _published;
    private bool _blank;

    public void Look(int? read, bool sure, TimeSpan timestamp, IEventPublisher events)
    {
        if (read is { } count)
        {
            if (IsBelieved(count, sure, timestamp))
            {
                (_doubtedSince, _wasGone) = (null, false);
                _last = count;
                Publish(count, false, timestamp, events);
            }
        }
        else if (_blank && _published != (0, false)) // known to be zero already
        {
            Publish(0, true, timestamp, events);
        }
        _candidate = read;
        _blank = read is null;
        if (read is null)
        {
            _doubtedSince = null;
        }
    }

    private bool IsBelieved(int count, bool sure, TimeSpan at)
    {
        var clear = sure || count == _candidate;
        if (_last is not { } last || count == last)
        {
            return clear;
        }
        var far = Math.Abs(count - last) > Step;
        if (!onBar || !(far || _wasGone))
        {
            return far ? count == _candidate : clear;
        }
        // Back from being gone it is one and the same count that has to stay; a far one may go on changing.
        if (_wasGone && count != _candidate)
        {
            _doubtedSince = at;
        }
        _doubtedSince ??= at;
        return clear && at - _doubtedSince >= (_wasGone ? BackFor : FarFor);
    }

    /// <summary>The icon is known to be gone (not merely unread): zero now.</summary>
    public void Gone(TimeSpan timestamp, IEventPublisher events)
    {
        _candidate = null;
        _last = 0;
        Publish(0, false, timestamp, events);
    }

    /// <summary>The icon can't be seen (the bar is hidden or covered): nothing is learned from this frame.</summary>
    public void Hold()
    {
        _candidate = null;
        _doubtedSince = null;
        _blank = false;
    }

    /// <summary>
    /// The icon went unseen for a while: the count is published again when it is next read, even if it is the same, so
    /// that whoever follows its steps knows where it stands.
    /// </summary>
    public void Forget() => (_published, _wasGone) = (null, true);

    private void Publish(int count, bool noNumber, TimeSpan timestamp, IEventPublisher events)
    {
        if (_published != (count, noNumber))
        {
            _published = (count, noNumber);
            events.Publish(new ChargeCountRead(id, count, timestamp, noNumber));
        }
    }
}
