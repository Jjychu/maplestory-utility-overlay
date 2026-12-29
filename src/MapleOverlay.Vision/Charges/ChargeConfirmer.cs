using MapleOverlay.Core.Events;

namespace MapleOverlay.Vision.Charges;

/// <summary>
/// Publishes <see cref="ChargeCountRead"/> when the count changes: at once for a clean read, so fast counts keep up, and
/// after the same count on two looks in a row for a poorer one. The game shows no number (or no buff) at zero, so two
/// looks in a row that see none publish 0; a single one (a flash over the icon) keeps the last count, as does a time it
/// can't be seen (<see cref="Hold"/>).
/// </summary>
internal sealed class ChargeConfirmer(string id)
{
    private int? _candidate;
    private int? _published;
    private bool _blank;

    public void Look(int? read, bool sure, TimeSpan timestamp, IEventPublisher events)
    {
        if (read is { } count)
        {
            if (sure || count == _candidate)
            {
                Publish(count, timestamp, events);
            }
        }
        else if (_blank)
        {
            Publish(0, timestamp, events);
        }
        _candidate = read;
        _blank = read is null;
    }

    /// <summary>The icon is known to be gone (not merely unread): zero now.</summary>
    public void Gone(TimeSpan timestamp, IEventPublisher events)
    {
        _candidate = null;
        Publish(0, timestamp, events);
    }

    /// <summary>The icon can't be seen (the bar is hidden or covered): nothing is learned from this frame.</summary>
    public void Hold()
    {
        _candidate = null;
        _blank = false;
    }

    /// <summary>
    /// The icon went unseen for a while: the count is published again when it is next read, even if it is the same, so
    /// that whoever follows its steps knows where it stands.
    /// </summary>
    public void Forget() => _published = null;

    private void Publish(int count, TimeSpan timestamp, IEventPublisher events)
    {
        if (count != _published)
        {
            _published = count;
            events.Publish(new ChargeCountRead(id, count, timestamp));
        }
    }
}
