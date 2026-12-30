namespace MapleOverlay.Vision.BossBar;

/// <summary>What one frame changed about the boss fight.</summary>
public enum BossFightChange
{
    None,
    Started,
    Ended,
}

/// <summary>
/// Turns "is the boss bar on this frame" into a fight that starts and ends. A fight starts once the bar has shown for
/// <see cref="StartAfter"/> and ends once it has been gone for <see cref="EndAfter"/> (15 s unless changed) of frames on which the game's own
/// UI shows: a phase change is a black screen, a cutscene that hides the whole UI, then the next bar, and the UI comes
/// back a few seconds before the bar does. Time between frames counts at most <see cref="MaxStep"/>, so a
/// pause in capture doesn't end a fight; while the game is minimized all of it counts (<see cref="Unseen"/>). One instance lives as long as the app, so rebuilding the detectors
/// (a resize, a new calibration, a changed skill) doesn't forget a fight. Used on the capture thread only; the
/// properties may be read from other threads for display.
/// </summary>
public sealed class BossFightTracker
{
    public static readonly TimeSpan StartAfter = TimeSpan.FromSeconds(0.5);
    public static readonly TimeSpan DefaultEndAfter = TimeSpan.FromSeconds(15);
    public static readonly TimeSpan MinEndAfter = TimeSpan.FromSeconds(5);
    public static readonly TimeSpan MaxEndAfter = TimeSpan.FromSeconds(120);
    public static readonly TimeSpan MaxStep = TimeSpan.FromSeconds(1);

    private TimeSpan? _seenSince;
    private TimeSpan? _last;
    private TimeSpan _missing;
    private volatile bool _inFight;
    private int _startedCount;
    private long _endAfterTicks = DefaultEndAfter.Ticks;

    /// <summary>
    /// How long the bar must be gone (UI showing) before the fight ends: the player's choice, kept between
    /// <see cref="MinEndAfter"/> and <see cref="MaxEndAfter"/>. May be set from any thread; the next frame uses it.
    /// </summary>
    public TimeSpan EndAfter
    {
        get => TimeSpan.FromTicks(Interlocked.Read(ref _endAfterTicks));
        set => Interlocked.Exchange(ref _endAfterTicks, Math.Clamp(value.Ticks, MinEndAfter.Ticks, MaxEndAfter.Ticks));
    }

    /// <summary>True between a <see cref="BossFightChange.Started"/> and the next <see cref="BossFightChange.Ended"/>.</summary>
    public bool InFight => _inFight;

    /// <summary>How many fights have started; a detector notices a new one by this changing (also one rebuilt meanwhile).</summary>
    public int StartedCount => Volatile.Read(ref _startedCount);

    /// <summary>How long the bar has been missing, counted as for ending the fight (zero outside a fight).</summary>
    public TimeSpan Missing => _missing;

    /// <summary>The game is minimized or closed: the bar counts as gone. Called now and then, never while frames come.</summary>
    public BossFightChange Unseen(TimeSpan now)
    {
        _seenSince = null;
        var step = _last is { } last && now > last ? now - last : TimeSpan.Zero;
        _last = now;
        return Miss(step);
    }

    /// <param name="now">The frame's timestamp.</param>
    /// <param name="barSeen">The bar is on this frame.</param>
    /// <param name="uiHidden">The game's UI isn't showing (a cutscene): the time doesn't count toward the end.</param>
    public BossFightChange Update(TimeSpan now, bool barSeen, bool uiHidden)
    {
        var step = _last is { } last && now > last ? now - last : TimeSpan.Zero;
        if (step > MaxStep)
        {
            step = MaxStep;
        }
        _last = now;

        if (barSeen)
        {
            _missing = TimeSpan.Zero;
            if (_inFight)
            {
                return BossFightChange.None;
            }
            _seenSince ??= now;
            if (now - _seenSince.Value < StartAfter)
            {
                return BossFightChange.None;
            }
            _seenSince = null;
            _inFight = true;
            Interlocked.Increment(ref _startedCount);
            return BossFightChange.Started;
        }

        _seenSince = null;
        return uiHidden ? BossFightChange.None : Miss(step);
    }

    private BossFightChange Miss(TimeSpan step)
    {
        if (!_inFight)
        {
            return BossFightChange.None;
        }
        _missing += step;
        if (_missing < EndAfter)
        {
            return BossFightChange.None;
        }
        _missing = TimeSpan.Zero;
        _inFight = false;
        return BossFightChange.Ended;
    }
}
