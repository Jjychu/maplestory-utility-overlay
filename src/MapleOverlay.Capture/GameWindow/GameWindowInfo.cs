namespace MapleOverlay.Capture;

/// <summary>Why a window was picked as the game window.</summary>
public enum GameWindowMatch
{
    /// <summary>Not recorded (e.g. a window handed in directly by a test).</summary>
    Unknown = 0,

    /// <summary>Its window class is one of <see cref="CaptureOptions.WindowClassNames"/>.</summary>
    Class,

    /// <summary>Only its process name is one of <see cref="CaptureOptions.ProcessNames"/>; the class didn't match.</summary>
    Process,
}

/// <summary>
/// A snapshot of the game window. All bounds are in physical screen pixels (per-monitor DPI aware),
/// so they line up with captured frames. The window title is deliberately not included: it can contain
/// player-specific text.
/// </summary>
/// <param name="Handle">The window handle (HWND).</param>
/// <param name="ProcessId">The id of the process that owns the window.</param>
/// <param name="ClientBounds">The client area (the game picture, no title bar or borders) in screen pixels.</param>
/// <param name="IsMinimized">True while the window is minimized; bounds are then meaningless.</param>
/// <param name="ClassName">The window class name, or empty if unknown.</param>
/// <param name="ProcessName">The owning process's executable name without ".exe", or null if unknown.</param>
/// <param name="MatchedBy">Whether the window was found by class name or by process name only.</param>
public readonly record struct GameWindowInfo(
    nint Handle,
    int ProcessId,
    PixelRect ClientBounds,
    bool IsMinimized,
    string ClassName = "",
    string? ProcessName = null,
    GameWindowMatch MatchedBy = GameWindowMatch.Unknown)
{
    /// <summary>
    /// A one-line description for logs: class, process, match reason, bounds and minimized state
    /// (never the window title).
    /// </summary>
    public string Describe() =>
        $"class={(string.IsNullOrEmpty(ClassName) ? "?" : ClassName)}, process={ProcessName ?? "?"}, " +
        $"matchedBy={MatchedBy.ToString().ToLowerInvariant()}, pid={ProcessId}, " +
        $"client={ClientBounds.Width}x{ClientBounds.Height} at ({ClientBounds.X},{ClientBounds.Y}), minimized={IsMinimized}";
}
