namespace MapleOverlay.Features.Fatal;

/// <summary>
/// Fatal timing, with no UI or detector dependency. Fatal triggers every 30 s, measured from the start of
/// the previous trigger. Times are on the <see cref="Core.IClock.Now"/> timeline.
/// </summary>
/// <remarks>
/// <para>A trigger is the Fatal buff appearing (<see cref="OnTrigger"/>). Each new trigger resets the countdown.</para>
/// <para>
/// The buff normally disappears between triggers. If it is gone when the countdown runs out and does not
/// come back within <see cref="MissedTriggerGrace"/>, Fatal has stopped (e.g. the fight ended) and the
/// tracker goes idle. If the buff is still showing when the countdown runs out, no new "appeared" event can
/// arrive, so the tracker assumes it re-triggered on time and starts the next cycle by itself.
/// </para>
/// </remarks>
public sealed class FatalTracker
{
    /// <summary>Time from the start of one trigger to the start of the next.</summary>
    public static readonly TimeSpan TriggerInterval = TimeSpan.FromSeconds(30);

    /// <summary>
    /// How long after the expected trigger the tracker waits for the buff to show up again before going idle.
    /// Covers detector debounce and capture rate.
    /// </summary>
    public static readonly TimeSpan MissedTriggerGrace = TimeSpan.FromSeconds(5);

    private TimeSpan? _lastStart;
    private bool _zeroReported;

    /// <summary>True while a countdown is running (or just ran out and the next trigger is awaited).</summary>
    public bool IsActive => _lastStart.HasValue;

    /// <summary>True between the buff appearing and disappearing.</summary>
    public bool IsBuffShowing { get; private set; }

    /// <summary>Start of the last trigger, or null when idle.</summary>
    public TimeSpan? LastTriggerStart => _lastStart;

    /// <summary>When the next trigger is expected, or null when idle.</summary>
    public TimeSpan? NextTrigger => _lastStart + TriggerInterval;

    /// <summary>The Fatal buff appeared at <paramref name="start"/>: a new trigger. Resets the countdown.</summary>
    public void OnTrigger(TimeSpan start)
    {
        _lastStart = start;
        _zeroReported = false;
        IsBuffShowing = true;
    }

    /// <summary>The Fatal buff stopped showing at <paramref name="at"/>.</summary>
    public void OnBuffGone(TimeSpan at)
    {
        // A "gone" from before the current trigger is stale (events can be queued); ignore it.
        if (_lastStart is { } start && at < start)
        {
            return;
        }
        IsBuffShowing = false;
    }

    /// <summary>
    /// Moves the tracker to <paramref name="now"/>. Returns true once per cycle, on the update where the
    /// countdown reaches zero.
    /// </summary>
    public bool Update(TimeSpan now)
    {
        if (_lastStart is not { } start)
        {
            return false;
        }

        var next = start + TriggerInterval;
        if (now < next)
        {
            return false;
        }

        var reachedZero = !_zeroReported;
        _zeroReported = true;

        if (IsBuffShowing)
        {
            // Still showing: assume it re-triggered on time and roll to the current cycle.
            while (start + TriggerInterval <= now)
            {
                start += TriggerInterval;
            }
            _lastStart = start;
            _zeroReported = false;
        }
        else if (now >= next + MissedTriggerGrace)
        {
            Reset();
        }

        return reachedZero;
    }

    /// <summary>Time left until the next trigger (zero once it is due), or null when idle.</summary>
    public TimeSpan? Remaining(TimeSpan now)
    {
        if (_lastStart is not { } start)
        {
            return null;
        }
        var left = start + TriggerInterval - now;
        if (left < TimeSpan.Zero)
        {
            return TimeSpan.Zero;
        }
        return left > TriggerInterval ? TriggerInterval : left;
    }

    /// <summary>Forgets everything and goes idle.</summary>
    public void Reset()
    {
        _lastStart = null;
        _zeroReported = false;
        IsBuffShowing = false;
    }
}
