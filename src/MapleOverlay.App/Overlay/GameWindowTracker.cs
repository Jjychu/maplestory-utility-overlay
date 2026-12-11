namespace MapleOverlay.App.Overlay;

/// <summary>A point in physical screen pixels.</summary>
internal readonly record struct PixelPoint(int X, int Y);

/// <summary>A rectangle in physical screen pixels (not WPF device-independent units).</summary>
internal readonly record struct PixelRect(int X, int Y, int Width, int Height)
{
    public bool IsEmpty => Width <= 0 || Height <= 0;
}

/// <summary>Whether the game window can be overlaid right now.</summary>
internal enum GameWindowStatus
{
    /// <summary>No game window was found, or it was closed.</summary>
    NotFound,

    /// <summary>The game window exists but is minimized.</summary>
    Minimized,

    /// <summary>The game window is on screen; <see cref="GameWindowState.ClientBounds"/> is valid.</summary>
    Visible,
}

/// <summary>
/// The game window's status and its client area (the game picture, without borders or title bar).
/// <see cref="ProcessId"/> is the game's process id, or 0 when unknown (stubs, not found).
/// </summary>
internal sealed record GameWindowState(GameWindowStatus Status, PixelRect ClientBounds, int ProcessId = 0)
{
    public static GameWindowState NotFound { get; } = new(GameWindowStatus.NotFound, default);

    /// <summary>True when the overlay should be shown over <see cref="ClientBounds"/>.</summary>
    public bool CanOverlay => Status == GameWindowStatus.Visible && !ClientBounds.IsEmpty;
}

/// <summary>
/// Follows the game window. The App's own small contract so the overlay doesn't depend on Capture;
/// `Pipeline/CaptureGameWindowTracker` adapts the capture service's tracker to it. <see cref="Changed"/> is raised on the UI thread
/// whenever the window moves, resizes, is minimized/restored, appears or is lost.
/// </summary>
internal interface IGameWindowTracker : IDisposable
{
    GameWindowState State { get; }

    event EventHandler<GameWindowState>? Changed;
}

/// <summary>
/// Test double (the app uses `CaptureGameWindowTracker` since T9): reports a fixed rectangle (by default the primary
/// monitor) as the game's client area. <see cref="Update"/> lets tests and debugging drive it.
/// </summary>
internal sealed class StubGameWindowTracker(GameWindowState initial) : IGameWindowTracker
{
    public GameWindowState State { get; private set; } = initial ?? throw new ArgumentNullException(nameof(initial));

    public event EventHandler<GameWindowState>? Changed;

    /// <summary>The primary monitor's bounds in physical pixels (the app is per-monitor DPI aware).</summary>
    public static StubGameWindowTracker PrimaryMonitor()
    {
        var bounds = System.Windows.Forms.Screen.PrimaryScreen?.Bounds ?? new System.Drawing.Rectangle(0, 0, 1280, 720);
        return new StubGameWindowTracker(new GameWindowState(
            GameWindowStatus.Visible, new PixelRect(bounds.X, bounds.Y, bounds.Width, bounds.Height)));
    }

    public void Update(GameWindowState state)
    {
        ArgumentNullException.ThrowIfNull(state);
        if (state == State)
        {
            return;
        }
        State = state;
        Changed?.Invoke(this, state);
    }

    public void Dispose() => Changed = null;
}
