namespace MapleOverlay.Core;

/// <summary>
/// Waits for a value to stop changing. <see cref="Observe"/> is called with the current value as often as it is known;
/// <see cref="TryTakeSettled"/> returns the value once it has stayed the same for the quiet period, and only once per value.
/// Used so the calibration question doesn't come up while the player is still dragging the game window bigger.
/// Time comes from an <see cref="IClock"/>; the caller polls (a UI timer), so there is no thread in here. Single-threaded.
/// </summary>
public sealed class SettleDebouncer<T>(IClock clock, TimeSpan quiet) where T : struct, IEquatable<T>
{
    private T? _latest;
    private TimeSpan _since;
    private bool _delivered;

    /// <summary>True while a value was seen that has not yet settled or been taken.</summary>
    public bool IsPending => _latest is not null && !_delivered;

    /// <summary>Notes the current value. Seeing a different one than before restarts the quiet period.</summary>
    public void Observe(T value)
    {
        if (_latest is not { } known || !known.Equals(value))
        {
            _latest = value;
            _since = clock.Now;
            _delivered = false;
        }
    }

    /// <summary>Forgets everything (the game went away): the next value settles afresh, even if it equals the last.</summary>
    public void Reset()
    {
        _latest = null;
        _delivered = false;
    }

    /// <summary>The value, once, when it has been unchanged for the quiet period; otherwise null.</summary>
    public T? TryTakeSettled()
    {
        if (_latest is { } value && !_delivered && clock.Now - _since >= quiet)
        {
            _delivered = true;
            return value;
        }
        return null;
    }
}
