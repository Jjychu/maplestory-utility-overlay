using System.Windows.Threading;

namespace MapleOverlay.App.Overlay;

/// <summary>Reads which process owns the foreground window (read-only).</summary>
internal interface IForegroundWindowReader
{
    /// <summary>The foreground window's process id, or null when there is no foreground window.</summary>
    int? GetForegroundProcessId();
}

/// <summary>The real reader: <c>GetForegroundWindow</c> + <c>GetWindowThreadProcessId</c>.</summary>
internal sealed class Win32ForegroundWindowReader : IForegroundWindowReader
{
    public int? GetForegroundProcessId() => NativeMethods.GetForegroundProcessId();
}

/// <summary>The decision of whether the overlay shows, free of Win32 and WPF so it can be unit-tested.</summary>
internal static class OverlayVisibility
{
    /// <summary>
    /// Shows only when the game can be overlaid and: the setting is off, or the layout is being edited, or the
    /// foreground window belongs to the game or to this app (settings, wizard, message boxes). An unknown game
    /// process id (0) can't be compared, so the overlay shows.
    /// </summary>
    public static bool ShouldShow(
        GameWindowState game, int? foregroundProcessId, int ownProcessId, bool hideWhenGameNotFocused, bool editingLayout)
    {
        ArgumentNullException.ThrowIfNull(game);
        if (!game.CanOverlay)
        {
            return false;
        }
        if (!hideWhenGameNotFocused || editingLayout || game.ProcessId == 0)
        {
            return true;
        }
        return foregroundProcessId is { } pid && (pid == game.ProcessId || pid == ownProcessId);
    }
}

/// <summary>
/// Wraps the game window tracker for the overlay and the debug view: reports the game's state while the overlay
/// should show, and <see cref="GameWindowState.NotFound"/> (hidden) otherwise. Focus is polled on the UI thread
/// (every 250 ms, matching the window tracker) because focus changes don't change the game window's state.
/// Alerts, calibration and capture use the unwrapped tracker and ignore focus.
/// </summary>
internal sealed class FocusGatedGameWindowTracker : IGameWindowTracker
{
    private readonly IGameWindowTracker _inner;
    private readonly IForegroundWindowReader _foreground;
    private readonly int _ownProcessId;
    private readonly Func<bool> _hideWhenNotFocused;
    private readonly Func<bool> _isEditingLayout;
    private readonly DispatcherTimer? _timer;
    private GameWindowState _state;

    /// <param name="startTimer">True in the app; tests pass false and call <see cref="Reevaluate"/> themselves.</param>
    public FocusGatedGameWindowTracker(
        IGameWindowTracker inner,
        IForegroundWindowReader foreground,
        int ownProcessId,
        Func<bool> hideWhenNotFocused,
        Func<bool> isEditingLayout,
        bool startTimer = true)
    {
        _inner = inner ?? throw new ArgumentNullException(nameof(inner));
        _foreground = foreground ?? throw new ArgumentNullException(nameof(foreground));
        _ownProcessId = ownProcessId;
        _hideWhenNotFocused = hideWhenNotFocused ?? throw new ArgumentNullException(nameof(hideWhenNotFocused));
        _isEditingLayout = isEditingLayout ?? throw new ArgumentNullException(nameof(isEditingLayout));
        _state = Compute();
        _inner.Changed += OnInnerChanged;
        if (startTimer)
        {
            _timer = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromMilliseconds(250) };
            _timer.Tick += (_, _) => Reevaluate();
            _timer.Start();
        }
    }

    public GameWindowState State => _state;

    public event EventHandler<GameWindowState>? Changed;

    /// <summary>Recomputes visibility now (focus changed, setting changed or edit-layout toggled).</summary>
    public void Reevaluate()
    {
        var next = Compute();
        if (next == _state)
        {
            return;
        }
        _state = next;
        Changed?.Invoke(this, next);
    }

    public void Dispose()
    {
        _timer?.Stop();
        _inner.Changed -= OnInnerChanged;
        Changed = null;
    }

    private void OnInnerChanged(object? sender, GameWindowState e) => Reevaluate();

    private GameWindowState Compute()
    {
        var game = _inner.State;
        var show = OverlayVisibility.ShouldShow(
            game, _foreground.GetForegroundProcessId(), _ownProcessId, _hideWhenNotFocused(), _isEditingLayout());
        return show ? game : GameWindowState.NotFound;
    }
}
