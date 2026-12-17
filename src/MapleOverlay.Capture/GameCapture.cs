using MapleOverlay.Core;

namespace MapleOverlay.Capture;

/// <summary>
/// The live capture pipeline in one object: a <see cref="GameWindowTracker"/> that follows the game window, a
/// <see cref="WindowsGraphicsCaptureSource"/> that captures it, and a <see cref="CaptureService"/> that pulls frames
/// at <see cref="CaptureOptions.FramesPerSecond"/>. Subscribe to <see cref="Service"/>'s
/// <see cref="CaptureService.FrameCaptured"/> and to <see cref="Tracker"/>'s changes, then call <see cref="Start"/>.
/// </summary>
public sealed class GameCapture : IDisposable
{
    private readonly WindowsGraphicsCaptureSource _source;

    /// <param name="gameArea">
    /// The saved game area (expanded UI), read on every poll and frame; null (the default) captures the whole client area.
    /// </param>
    public GameCapture(CaptureOptions options, IClock clock, Func<GameArea?>? gameArea = null)
    {
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(clock);
        options.Validate();

        var windows = new Win32WindowSystem();
        Tracker = new GameWindowTracker(new GameWindowFinder(windows, options), options.WindowPollInterval, gameArea);
        _source = new WindowsGraphicsCaptureSource(Tracker, windows, clock, gameArea);
        Service = new CaptureService(_source, options.FramesPerSecond);
    }

    public GameWindowTracker Tracker { get; }

    /// <summary>
    /// Reads only these client-area rectangles of every frame from now on (null: the whole client area). See
    /// <see cref="IRegionFrameSource.SetRegions"/>.
    /// </summary>
    public void SetRegions(IReadOnlyList<MapleOverlay.Core.ClientRect>? regions) => _source.SetRegions(regions);

    public CaptureService Service { get; }

    public void Start()
    {
        Tracker.Start();
        Service.Start();
    }

    public void Stop()
    {
        Service.Stop();
        Tracker.Stop();
    }

    public void Dispose()
    {
        Service.Dispose();
        Tracker.Dispose();
        _source.Dispose();
    }
}
