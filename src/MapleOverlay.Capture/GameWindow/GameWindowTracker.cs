using MapleOverlay.Core;

namespace MapleOverlay.Capture;

/// <summary>What changed about the game window.</summary>
[Flags]
public enum GameWindowChange
{
    None = 0,

    /// <summary>The game window appeared (game started, or restarted with a new window).</summary>
    Found = 1,

    /// <summary>The game window is gone (game closed, or about to be replaced by a new window).</summary>
    Lost = 2,

    /// <summary>The client area moved on screen.</summary>
    Moved = 4,

    /// <summary>The client area changed size.</summary>
    Resized = 8,

    Minimized = 16,

    Restored = 32,
}

public sealed class GameWindowChangedEventArgs(
    GameWindowChange change, GameWindowInfo? previous, GameWindowInfo? current) : EventArgs
{
    public GameWindowChange Change { get; } = change;

    public GameWindowInfo? Previous { get; } = previous;

    /// <summary>The window after the change; null when <see cref="GameWindowChange.Lost"/>.</summary>
    public GameWindowInfo? Current { get; } = current;
}

/// <summary>Knows where the game window is and reports when it appears, disappears, moves, resizes or minimizes.</summary>
public interface IGameWindowTracker
{
    /// <summary>
    /// The game window, or null if the game isn't running. While minimized, <see cref="GameWindowInfo.ClientBounds"/>
    /// keeps the last bounds seen before minimizing.
    /// </summary>
    GameWindowInfo? Current { get; }

    /// <summary>Raised on a background thread after <see cref="Current"/> changes.</summary>
    event EventHandler<GameWindowChangedEventArgs>? Changed;
}

/// <summary>
/// Polls for the game window on a timer. Handles the game starting late, closing, restarting (new window handle:
/// a <see cref="GameWindowChange.Lost"/> then a <see cref="GameWindowChange.Found"/>), minimizing, moving and resizing.
/// </summary>
public sealed class GameWindowTracker : IGameWindowTracker, IDisposable
{
    private readonly GameWindowFinder _finder;
    private readonly TimeSpan _pollInterval;
    private readonly Func<GameArea?> _gameArea;
    private readonly object _pollGate = new();
    private readonly object _stateGate = new();
    private GameWindowInfo? _current;
    private Timer? _timer;
    private bool _disposed;

    /// <param name="gameArea">
    /// The saved game area (expanded UI), read on every poll; null or no area means the whole client area. When one
    /// fits, <see cref="GameWindowInfo.ClientBounds"/> is the scene, so everything downstream sees the scene as the window.
    /// </param>
    public GameWindowTracker(GameWindowFinder finder, TimeSpan pollInterval, Func<GameArea?>? gameArea = null)
    {
        ArgumentNullException.ThrowIfNull(finder);
        if (pollInterval <= TimeSpan.Zero)
        {
            throw new ArgumentOutOfRangeException(nameof(pollInterval), pollInterval, "Must be positive.");
        }
        _finder = finder;
        _pollInterval = pollInterval;
        _gameArea = gameArea ?? (() => null);
    }

    /// <summary>Tracks the real game window using <see cref="Win32WindowSystem"/>.</summary>
    public static GameWindowTracker CreateDefault(CaptureOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        options.Validate();
        return new GameWindowTracker(new GameWindowFinder(new Win32WindowSystem(), options), options.WindowPollInterval);
    }

    public GameWindowInfo? Current
    {
        get
        {
            lock (_stateGate)
            {
                return _current;
            }
        }
    }

    public event EventHandler<GameWindowChangedEventArgs>? Changed;

    /// <summary>Raised when polling throws (e.g. a Win32 call fails); polling carries on.</summary>
    public event EventHandler<Exception>? PollFailed;

    /// <summary>Polls once now, then every poll interval on a thread-pool thread.</summary>
    public void Start()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        _timer ??= new Timer(_ => SafePoll(), null, TimeSpan.Zero, _pollInterval);
    }

    public void Stop()
    {
        _timer?.Dispose();
        _timer = null;
    }

    /// <summary>Checks the window once and raises <see cref="Changed"/> for anything that changed.</summary>
    public void Poll()
    {
        lock (_pollGate)
        {
            var previous = Current;
            GameWindowInfo? next = previous is { } known ? _finder.Refresh(known) : null;
            next ??= _finder.Find();
            if (next is { MatchedBy: not GameWindowMatch.Class }
                && _finder.Find() is { MatchedBy: GameWindowMatch.Class } better)
            {
                next = better;
            }
            if (next is { IsMinimized: false } window)
            {
                next = window with { ClientBounds = GameAreaBounds.Within(window.ClientBounds, _gameArea()) };
            }

            if (previous is { } prev && next is { } cur && prev.Handle != cur.Handle)
            {
                // Game restarted: report the old window gone before the new one.
                SetAndRaise(GameWindowChange.Lost, prev, null);
                SetAndRaise(GameWindowChange.Found | (cur.IsMinimized ? GameWindowChange.Minimized : 0), null, cur);
                return;
            }

            switch (previous, next)
            {
                case (null, null):
                    return;
                case (null, { } found):
                    SetAndRaise(GameWindowChange.Found | (found.IsMinimized ? GameWindowChange.Minimized : 0), null, found);
                    return;
                case ({ } lost, null):
                    SetAndRaise(GameWindowChange.Lost, lost, null);
                    return;
            }

            var before = previous!.Value;
            var after = next!.Value;
            if (after.IsMinimized)
            {
                // Bounds of a minimized window are off-screen placeholders; keep the last real ones.
                after = after with { ClientBounds = before.ClientBounds };
            }

            var change = GameWindowChange.None;
            if (after.IsMinimized && !before.IsMinimized)
            {
                change |= GameWindowChange.Minimized;
            }
            else if (!after.IsMinimized && before.IsMinimized)
            {
                change |= GameWindowChange.Restored;
            }
            if (!after.IsMinimized)
            {
                if (after.ClientBounds.X != before.ClientBounds.X || after.ClientBounds.Y != before.ClientBounds.Y)
                {
                    change |= GameWindowChange.Moved;
                }
                if (after.ClientBounds.Width != before.ClientBounds.Width
                    || after.ClientBounds.Height != before.ClientBounds.Height)
                {
                    change |= GameWindowChange.Resized;
                }
            }

            if (change != GameWindowChange.None)
            {
                SetAndRaise(change, before, after);
            }
            else if (after != before)
            {
                lock (_stateGate)
                {
                    _current = after;
                }
            }
        }
    }

    public void Dispose()
    {
        _disposed = true;
        Stop();
    }

    private void SafePoll()
    {
        if (!Monitor.TryEnter(_pollGate))
        {
            return; // the previous poll is still running
        }
        try
        {
            Poll();
        }
        catch (Exception ex)
        {
            PollFailed?.Invoke(this, ex);
        }
        finally
        {
            Monitor.Exit(_pollGate);
        }
    }

    private void SetAndRaise(GameWindowChange change, GameWindowInfo? previous, GameWindowInfo? current)
    {
        lock (_stateGate)
        {
            _current = current;
        }
        Changed?.Invoke(this, new GameWindowChangedEventArgs(change, previous, current));
    }
}
