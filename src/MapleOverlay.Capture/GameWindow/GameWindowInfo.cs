namespace MapleOverlay.Capture;

/// <summary>
/// A snapshot of the game window. All bounds are in physical screen pixels (per-monitor DPI aware),
/// so they line up with captured frames.
/// </summary>
/// <param name="Handle">The window handle (HWND).</param>
/// <param name="ProcessId">The id of the process that owns the window.</param>
/// <param name="ClientBounds">The client area (the game picture, no title bar or borders) in screen pixels.</param>
/// <param name="IsMinimized">True while the window is minimized; bounds are then meaningless.</param>
public readonly record struct GameWindowInfo(nint Handle, int ProcessId, PixelRect ClientBounds, bool IsMinimized);
