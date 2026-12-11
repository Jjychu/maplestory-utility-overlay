namespace MapleOverlay.Capture.Tests;

/// <summary>An in-memory desktop of fake windows.</summary>
internal sealed class FakeWindowSystem : IWindowSystem
{
    private readonly List<FakeWindow> _windows = [];

    public Dictionary<int, string> ProcessNames { get; } = [];

    public FakeWindow Add(nint handle, string className, int processId, PixelRect client, bool visible = true)
    {
        var window = new FakeWindow
        {
            Handle = handle,
            ClassName = className,
            ProcessId = processId,
            Client = client,
            Visible = visible,
        };
        _windows.Add(window);
        return window;
    }

    public void Remove(nint handle) => _windows.RemoveAll(w => w.Handle == handle);

    public FakeWindow Get(nint handle) => _windows.Single(w => w.Handle == handle);

    public IReadOnlyList<nint> GetTopLevelWindows() => _windows.Select(w => w.Handle).ToList();

    public bool IsWindow(nint handle) => _windows.Any(w => w.Handle == handle);

    public bool IsVisible(nint handle) => Find(handle)?.Visible ?? false;

    public bool IsMinimized(nint handle) => Find(handle)?.Minimized ?? false;

    public string GetClassName(nint handle) => Find(handle)?.ClassName ?? string.Empty;

    public int GetProcessId(nint handle) => Find(handle)?.ProcessId ?? 0;

    public string? GetProcessName(int processId) => ProcessNames.GetValueOrDefault(processId);

    public PixelRect? GetClientBounds(nint handle) =>
        Find(handle) is { } w ? (w.Minimized ? new PixelRect(-32000, -32000, 0, 0) : w.Client) : null;

    public PixelRect? GetVisibleBounds(nint handle) =>
        Find(handle) is { } w ? new PixelRect(w.Client.X - 8, w.Client.Y - 31, w.Client.Width + 16, w.Client.Height + 39) : null;

    private FakeWindow? Find(nint handle) => _windows.FirstOrDefault(w => w.Handle == handle);

    internal sealed class FakeWindow
    {
        public nint Handle { get; init; }

        public string ClassName { get; set; } = string.Empty;

        public int ProcessId { get; set; }

        public PixelRect Client { get; set; }

        public bool Visible { get; set; } = true;

        public bool Minimized { get; set; }
    }
}
