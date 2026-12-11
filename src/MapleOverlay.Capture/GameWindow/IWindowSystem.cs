namespace MapleOverlay.Capture;

/// <summary>
/// The few Win32 window queries the capture code needs, behind an interface so window finding and tracking
/// can be tested without real windows. All rectangles are physical screen pixels.
/// </summary>
public interface IWindowSystem
{
    /// <summary>Handles of all top-level windows.</summary>
    IReadOnlyList<nint> GetTopLevelWindows();

    /// <summary>True if the handle still names a window.</summary>
    bool IsWindow(nint handle);

    bool IsVisible(nint handle);

    bool IsMinimized(nint handle);

    /// <summary>The window class name, or an empty string if it can't be read.</summary>
    string GetClassName(nint handle);

    /// <summary>The owning process id, or 0 if unknown.</summary>
    int GetProcessId(nint handle);

    /// <summary>The owning process's executable name without ".exe", or null if it can't be read.</summary>
    string? GetProcessName(int processId);

    /// <summary>The client area in screen pixels, or null if it can't be read.</summary>
    PixelRect? GetClientBounds(nint handle);

    /// <summary>
    /// The visible window bounds (what Windows Graphics Capture captures: no invisible resize borders),
    /// or null if they can't be read.
    /// </summary>
    PixelRect? GetVisibleBounds(nint handle);
}
