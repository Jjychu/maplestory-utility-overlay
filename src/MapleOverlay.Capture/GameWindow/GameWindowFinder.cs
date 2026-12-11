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

            var classMatch = _classNames.Contains(_windows.GetClassName(handle));
            var processId = _windows.GetProcessId(handle);
            if (!classMatch)
            {
                if (_processNames.Count == 0 || processId == 0)
                {
                    continue;
                }
                if (!processNames.TryGetValue(processId, out var processName))
                {
                    processName = _windows.GetProcessName(processId);
                    processNames[processId] = processName;
                }
                if (processName is null || !_processNames.Contains(processName))
                {
                    continue;
                }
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
                best = new GameWindowInfo(handle, processId, bounds, minimized);
                bestScore = score;
            }
        }

        return best;
    }

    /// <summary>Reads the current state of a known window, or null if it no longer exists.</summary>
    public GameWindowInfo? Refresh(nint handle)
    {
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
        return new GameWindowInfo(handle, _windows.GetProcessId(handle), bounds.Value, minimized);
    }

    private static int Compare((bool ClassMatch, long Area) a, (bool ClassMatch, long Area) b) =>
        a.ClassMatch != b.ClassMatch ? (a.ClassMatch ? 1 : -1) : a.Area.CompareTo(b.Area);

    private static string StripExe(string name) =>
        name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ? name[..^4] : name;
}
