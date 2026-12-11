namespace MapleOverlay.Capture;

/// <summary>Finds the game's main window among the top-level windows.</summary>
public sealed class GameWindowFinder
{
    private readonly IWindowSystem _windows;
    private readonly HashSet<string> _classNames;
    private readonly HashSet<string> _processNames;

    public GameWindowFinder(IWindowSystem windows, CaptureOptions options)
    {
        ArgumentNullException.ThrowIfNull(windows);
        ArgumentNullException.ThrowIfNull(options);
        _windows = windows;
        _classNames = new HashSet<string>(options.WindowClassNames, StringComparer.Ordinal);
        _processNames = new HashSet<string>(
            options.ProcessNames.Select(StripExe), StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>
    /// Returns the best visible match: windows whose class matches beat windows that only match by process
    /// name (e.g. a launcher or splash window); ties go to the larger client area. Null if none.
    /// </summary>
    public GameWindowInfo? Find()
    {
        GameWindowInfo? best = null;
        var bestScore = (ClassMatch: false, Area: -1L);
        var processNames = new Dictionary<int, string?>();

        foreach (var handle in _windows.GetTopLevelWindows())
        {
            if (!_windows.IsVisible(handle))
            {
                continue;
            }

            var className = _windows.GetClassName(handle);
            var classMatch = _classNames.Contains(className);
            var processId = _windows.GetProcessId(handle);
            if (!classMatch && (_processNames.Count == 0 || processId == 0))
            {
                continue;
            }

            // Read for class matches too, so logs can show which process owns the window.
            string? processName = null;
            if (processId != 0 && !processNames.TryGetValue(processId, out processName))
            {
                processName = _windows.GetProcessName(processId);
                processNames[processId] = processName;
            }
            if (!classMatch && (processName is null || !_processNames.Contains(processName)))
            {
                continue;
            }

            var minimized = _windows.IsMinimized(handle);
            var bounds = _windows.GetClientBounds(handle) ?? default;
            if (!minimized && bounds.IsEmpty)
            {
                continue; // a hidden helper window, not the game picture
            }

            var score = (classMatch, minimized ? 0L : (long)bounds.Width * bounds.Height);
            if (best is null || Compare(score, bestScore) > 0)
            {
                best = new GameWindowInfo(
                    handle, processId, bounds, minimized, className, processName,
                    classMatch ? GameWindowMatch.Class : GameWindowMatch.Process);
                bestScore = score;
            }
        }

        return best;
    }

    /// <summary>
    /// Reads the current position and state of a known window, or null if it no longer exists. Class name,
    /// process name and match reason are carried over from <paramref name="known"/>.
    /// </summary>
    public GameWindowInfo? Refresh(GameWindowInfo known)
    {
        var handle = known.Handle;
        if (!_windows.IsWindow(handle) || !_windows.IsVisible(handle))
        {
            return null;
        }
        var minimized = _windows.IsMinimized(handle);
        var bounds = _windows.GetClientBounds(handle);
        if (bounds is null)
        {
            return null;
        }
        return known with
        {
            ProcessId = _windows.GetProcessId(handle),
            ClientBounds = bounds.Value,
            IsMinimized = minimized,
        };
    }

    private static int Compare((bool ClassMatch, long Area) a, (bool ClassMatch, long Area) b) =>
        a.ClassMatch != b.ClassMatch ? (a.ClassMatch ? 1 : -1) : a.Area.CompareTo(b.Area);

    private static string StripExe(string name) =>
        name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ? name[..^4] : name;
}
