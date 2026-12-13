using System.Windows.Input;

namespace MapleOverlay.App.QuickMenu;

/// <summary>
/// Moves for a held arrow: nothing for <see cref="DelayMilliseconds"/> after the press, then one step every
/// <see cref="RepeatMilliseconds"/>. The menu times this itself, so it is the same on every PC whatever the keyboard's
/// own repeat settings are, and only an arrow pressed while the menu was up repeats.
/// </summary>
internal sealed class ArrowHold
{
    public const int DelayMilliseconds = 160;
    public const int RepeatMilliseconds = 50;

    private long _next;

    /// <summary>The arrow being held, or null.</summary>
    public Key? Held { get; private set; }

    public void Press(Key key, long now)
    {
        Held = key;
        _next = now + DelayMilliseconds;
    }

    /// <summary>The arrow to move by now, or null if the next step isn't due.</summary>
    public Key? Due(long now)
    {
        if (Held is null || now < _next)
        {
            return null;
        }
        // From when it was due, so a late tick doesn't slow the rate; after a stall, no burst to catch up.
        _next = Math.Max(_next + RepeatMilliseconds, now + (RepeatMilliseconds / 2));
        return Held;
    }

    public void Release(Key key)
    {
        if (key == Held)
        {
            Held = null;
        }
    }
}
