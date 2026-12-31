namespace MapleOverlay.Vision.Charges;

/// <summary>What a look at the slot said about the casts of a charge.</summary>
/// <param name="Cast">When a cast was made; null if none was seen.</param>
/// <param name="IsFirst">It was the first of a charge, so the number goes down for it too.</param>
internal readonly record struct CastSeen(TimeSpan? Cast, bool IsFirst);

/// <summary>
/// Tells the casts of a charge that has several from its <see cref="CastFrame"/>. A cast makes the frame whole, for the
/// first time, with another picture or after it had drained; the last one takes it away. A frame that drained to its end
/// is gone without a cast. A window over the slot can't be taken for a cast: under it the frame is never whole. Nor can an
/// icon or effect that looks a little like a frame: what goes is only a cast if it was once seen whole.
/// </summary>
internal sealed class CastCounter
{
    /// <summary>With no more than this left the frame went because the time was up.</summary>
    public const double RanOut = 0.2;

    /// <summary>A frame not seen for longer may have run out meanwhile.</summary>
    public static readonly TimeSpan UnseenFor = TimeSpan.FromSeconds(2);

    private CastFrame? _now; // the frame as last believed, with the least that was left of it since its cast
    private TimeSpan _seen;
    private bool _wasWhole; // without which it may never have been a frame
    private CastFrame? _next;
    private TimeSpan _nextSince;
    private TimeSpan? _goneSince;

    /// <summary>A look at a slot that shows the frame.</summary>
    public CastSeen Look(CastFrame frame, TimeSpan at)
    {
        _goneSince = null;
        if (!frame.IsWhole)
        {
            _next = null;
            // Come upon midway (the bar was hidden): the number tells of its first cast.
            _now = _now is { } known && CastFrame.IsSame(known.Picture, frame.Picture) ? known with { Left = Math.Min(known.Left, frame.Left) } : _now ?? frame;
            _seen = at;
            return default;
        }
        if (_now is { } now && now.IsWhole && CastFrame.IsSame(now.Picture, frame.Picture))
        {
            (_next, _seen) = (null, at);
            return default;
        }
        // Seen twice, so that a picture caught while it changes isn't one of its own.
        if (_next is not { } next || !CastFrame.IsSame(next.Picture, frame.Picture))
        {
            (_next, _nextSince) = (frame, at);
            return default;
        }
        var isFirst = _now is null;
        (_now, _next, _seen, _wasWhole) = (frame, null, at, true);
        return new CastSeen(_nextSince, isFirst);
    }

    /// <summary>A look at the slot with its own icon in sight and no frame.</summary>
    public CastSeen LookWithout(TimeSpan at)
    {
        _next = null;
        if (_now is not { } now)
        {
            return default;
        }
        if (_goneSince is not { } gone)
        {
            _goneSince = at;
            return default;
        }
        var wasCast = _wasWhole && now.Left > RanOut && gone - _seen <= UnseenFor;
        (_now, _goneSince, _wasWhole) = (null, null, false);
        return wasCast ? new CastSeen(gone, false) : default;
    }

    /// <summary>The slot can't be seen.</summary>
    public void Unseen() => (_next, _goneSince) = (null, null);
}
