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

/// <summary>
/// Whether the game counts as focused for alerts: it is visible and the foreground window belongs to the game or to
/// this app (settings, wizard, message boxes). Unlike the overlay's visibility it ignores the "Hide overlay when the
/// game isn't focused" setting and edit-layout mode.
/// </summary>
internal interface IGameFocus
{
    bool IsGameFocused { get; }

    /// <summary>Raised on the UI thread when <see cref="IsGameFocused"/> changes, with the new value.</summary>
    event EventHandler<bool>? GameFocusChanged;
}

/// <summary>The decision of whether the overlay shows, free of Win32 and WPF so it can be unit-tested.</summary>
internal static class OverlayVisibility
{
    /// <summary>
    /// Shows only when the game can be overlaid and: the setting is off, or the layout is being edited, or the
    /// foreground window belongs to the game or to this app (the tracker then leaves out the settings window). An unknown
    /// game process id (0) can't be compared, so the overlay shows.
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

    /// <summary>
    /// Whether the game counts as focused for alerts (<see cref="IGameFocus"/>): the overlay rule with the hide
    /// setting on and edit-layout off, so the player's overlay choices never change it.
    /// </summary>
    public static bool IsGameFocused(GameWindowState game, int? foregroundProcessId, int ownProcessId) =>
        ShouldShow(game, foregroundProcessId, ownProcessId, hideWhenGameNotFocused: true, editingLayout: false);
}

/// <summary>
/// Wraps the game window tracker for the overlay and the debug view: reports the game's state while the overlay
/// should show, and <see cref="GameWindowState.NotFound"/> (hidden) otherwise. The settings window in front hides it,
/// as another program would (except while <see cref="KeepShown"/> holds them up for a test); this app's other windows (dialogs, calibration, quick menu) leave it as it was, so a
/// dialog opened from settings doesn't bring the widgets back over other programs. Focus is polled on the UI thread
/// (every 250 ms, matching the window tracker) because focus changes don't change the game window's state.
/// Alerts, calibration and capture use the unwrapped tracker. It is also the <see cref="IGameFocus"/> the glow alert
/// uses to stop glows when the game loses focus (whatever the hide setting).
/// </summary>
internal sealed class FocusGatedGameWindowTracker : IGameWindowTracker, IGameFocus
{
    private readonly IGameWindowTracker _inner;
    private readonly IForegroundWindowReader _foreground;
    private readonly int _ownProcessId;
    private readonly Func<bool> _hideWhenNotFocused;
    private readonly Func<bool> _isEditingLayout;
    private readonly Func<bool> _isSettingsInFront;
    private readonly DispatcherTimer? _timer;
    private GameWindowState _state;
    private int _holds;

    /// <param name="startTimer">True in the app; tests pass false and call <see cref="Reevaluate"/> themselves.</param>
    public FocusGatedGameWindowTracker(
        IGameWindowTracker inner,
        IForegroundWindowReader foreground,
        int ownProcessId,
        Func<bool> hideWhenNotFocused,
        Func<bool> isEditingLayout,
        Func<bool> isSettingsInFront,
        bool startTimer = true)
    {
        _inner = inner ?? throw new ArgumentNullException(nameof(inner));
        _foreground = foreground ?? throw new ArgumentNullException(nameof(foreground));
        _ownProcessId = ownProcessId;
        _hideWhenNotFocused = hideWhenNotFocused ?? throw new ArgumentNullException(nameof(hideWhenNotFocused));
        _isEditingLayout = isEditingLayout ?? throw new ArgumentNullException(nameof(isEditingLayout));
        _isSettingsInFront = isSettingsInFront ?? throw new ArgumentNullException(nameof(isSettingsInFront));
        _state = GameWindowState.NotFound;
        (_state, IsGameFocused) = Compute();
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

    /// <inheritdoc />
    public bool IsGameFocused { get; private set; }

    /// <inheritdoc />
    public event EventHandler<bool>? GameFocusChanged;

    /// <summary>Recomputes visibility and focus now (focus changed, setting changed or edit-layout toggled).</summary>
    public void Reevaluate()
    {
        var (next, focused) = Compute();
        if (next != _state)
        {
            _state = next;
            Changed?.Invoke(this, next);
        }
        if (focused != IsGameFocused)
        {
            IsGameFocused = focused;
            GameFocusChanged?.Invoke(this, focused);
        }
    }

    /// <summary>
    /// Until disposed, the settings window in front no longer hides the overlay. Another program in front still does.
    /// </summary>
    public IDisposable KeepShown()
    {
        _holds++;
        Reevaluate();
        return new Hold(this);
    }

    private sealed class Hold(FocusGatedGameWindowTracker owner) : IDisposable
    {
        private bool _released;

        public void Dispose()
        {
            if (!_released)
            {
                _released = true;
                owner._holds--;
                owner.Reevaluate();
            }
        }
    }

    public void Dispose()
    {
        _timer?.Stop();
        _inner.Changed -= OnInnerChanged;
        Changed = null;
        GameFocusChanged = null;
    }

    private void OnInnerChanged(object? sender, GameWindowState e) => Reevaluate();

    private (GameWindowState State, bool Focused) Compute()
    {
        var game = _inner.State;
        var foreground = _foreground.GetForegroundProcessId();
        var hide = _hideWhenNotFocused();
        var editing = _isEditingLayout();
        var show = OverlayVisibility.ShouldShow(game, foreground, _ownProcessId, hide, editing);
        if (show && hide && !editing && game.ProcessId != 0 && foreground == _ownProcessId)
        {
            show = _holds > 0 || (!_isSettingsInFront() && _state.CanOverlay);
        }
        return (show ? game : GameWindowState.NotFound, OverlayVisibility.IsGameFocused(game, foreground, _ownProcessId));
    }
}
