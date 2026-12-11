using MapleOverlay.App.Overlay;
using MapleOverlay.Core.Threading;
using CaptureGameWindowInfo = MapleOverlay.Capture.GameWindowInfo;
using CaptureGameWindowTrackerContract = MapleOverlay.Capture.IGameWindowTracker;
using GameWindowChangedEventArgs = MapleOverlay.Capture.GameWindowChangedEventArgs;

namespace MapleOverlay.App.Pipeline;

/// <summary>
/// Adapts T2's game window tracker (Capture; polls every 250 ms, reports on a background thread) to the App's
/// small <see cref="IGameWindowTracker"/>: found/lost/minimized/restored/moved/resized become a
/// <see cref="GameWindowState"/>, and <see cref="Changed"/> is raised on the UI thread. Because the tracker polls,
/// the overlay trails a moving or resizing game window by up to one poll interval (250 ms).
/// </summary>
internal sealed class CaptureGameWindowTracker : IGameWindowTracker
{
    private readonly CaptureGameWindowTrackerContract _inner;
    private readonly IUiDispatcher _ui;
    private volatile bool _disposed;

    public CaptureGameWindowTracker(CaptureGameWindowTrackerContract inner, IUiDispatcher ui)
    {
        _inner = inner ?? throw new ArgumentNullException(nameof(inner));
        _ui = ui ?? throw new ArgumentNullException(nameof(ui));
        State = ToState(inner.Current);
        _inner.Changed += OnInnerChanged;
    }

    /// <summary>The latest state delivered to the UI thread (read and written there).</summary>
    public GameWindowState State { get; private set; }

    public event EventHandler<GameWindowState>? Changed;

    /// <summary>Not found = no window; minimized keeps the last bounds but can't be overlaid; otherwise visible.</summary>
    internal static GameWindowState ToState(CaptureGameWindowInfo? window)
    {
        if (window is not { } info)
        {
            return GameWindowState.NotFound;
        }
        var bounds = new PixelRect(info.ClientBounds.X, info.ClientBounds.Y, info.ClientBounds.Width, info.ClientBounds.Height);
        return new GameWindowState(info.IsMinimized ? GameWindowStatus.Minimized : GameWindowStatus.Visible, bounds, info.ProcessId);
    }

    public void Dispose()
    {
        _disposed = true;
        _inner.Changed -= OnInnerChanged;
        Changed = null;
    }

    private void OnInnerChanged(object? sender, GameWindowChangedEventArgs e)
    {
        var state = ToState(e.Current);
        _ui.Post(() => Apply(state));
    }

    private void Apply(GameWindowState state)
    {
        if (_disposed || state == State)
        {
            return;
        }
        State = state;
        Changed?.Invoke(this, state);
    }
}
