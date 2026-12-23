using MapleOverlay.App.Overlay;
using MapleOverlay.Calibration;

namespace MapleOverlay.App.Pipeline;

/// <summary>What the detection pipeline is doing right now.</summary>
internal enum PipelineStatus
{
    /// <summary>The player turned detection off in the tray.</summary>
    Stopped,

    /// <summary>The game window isn't there (not started yet, or closed).</summary>
    WaitingForGame,

    /// <summary>The game is minimized, so capture is paused.</summary>
    Minimized,

    /// <summary>The game is on screen but there is no usable calibration for its size.</summary>
    NoCalibration,

    /// <summary>Capturing and detecting.</summary>
    Running,
}

/// <summary>Starts and stops frame capture (the real one wraps T2's capture service; a fake in tests).</summary>
internal interface ICaptureRunner
{
    bool IsRunning { get; }

    void Start();

    void Stop();
}

/// <summary>
/// Decides when capture and detection run: only while detection is switched on, the game window is visible
/// and there is a calibration for its current client size. Loads the detectors again when the client size
/// changes, when the game comes back after being lost (a restart) and when a profile is saved. Pauses (stops the
/// capture thread) while the game is minimized or missing and resumes when it returns. Whenever running detection
/// stops or its detectors are rebuilt it publishes <c>DetectionPaused</c>. UI thread only.
/// </summary>
internal sealed class PipelineController : IDisposable
{
    private readonly IGameWindowTracker _tracker;
    private readonly ICaptureRunner _capture;
    private readonly IDetectorLoader _loader;
    private readonly Func<PixelSize, bool>? _needsFrames;
    private PixelSize? _loadedSize;
    private bool _started;

    /// <param name="needsFrames">
    /// Whether frames are wanted at a client size even with nothing to detect there (to notice a UI size switch).
    /// </param>
    public PipelineController(
        IGameWindowTracker tracker, ICaptureRunner capture, IDetectorLoader loader, DetectionPipeline pipeline,
        Func<PixelSize, bool>? needsFrames = null)
    {
        _tracker = tracker ?? throw new ArgumentNullException(nameof(tracker));
        _capture = capture ?? throw new ArgumentNullException(nameof(capture));
        _loader = loader ?? throw new ArgumentNullException(nameof(loader));
        _needsFrames = needsFrames;
        Pipeline = pipeline ?? throw new ArgumentNullException(nameof(pipeline));
        Loaded = DetectorLoad.None("Not loaded yet");
    }

    public DetectionPipeline Pipeline { get; }

    /// <summary>The player's start/stop switch (tray). On at launch.</summary>
    public bool IsEnabled { get; private set; } = true;

    public PipelineStatus Status { get; private set; } = PipelineStatus.WaitingForGame;

    /// <summary>The detectors and regions for the game's current client size.</summary>
    public DetectorLoad Loaded { get; private set; }

    /// <summary>The client size the detectors were built for.</summary>
    public PixelSize? LoadedSize => _loadedSize;

    /// <summary>Begins following the game window.</summary>
    public void Start()
    {
        if (_started)
        {
            return;
        }
        _started = true;
        _tracker.Changed += OnGameWindowChanged;
        Apply();
    }

    /// <summary>The start/stop switch was flipped (tray, quick menu or the Home page).</summary>
    public event EventHandler? EnabledChanged;

    /// <summary>Tray start/stop.</summary>
    public void SetEnabled(bool enabled)
    {
        if (IsEnabled == enabled)
        {
            return;
        }
        IsEnabled = enabled;
        Apply();
        EnabledChanged?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Builds the detectors again from the saved profile (call after the wizard saves one).</summary>
    public void Reload()
    {
        _loadedSize = null;
        Apply();
    }

    public void Dispose()
    {
        if (_started)
        {
            _tracker.Changed -= OnGameWindowChanged;
            _started = false;
        }
        _capture.Stop();
    }

    /// <summary>A one-line description for the tray and the debug view.</summary>
    public string StatusText => Status switch
    {
        PipelineStatus.Stopped => "Stopped",
        PipelineStatus.WaitingForGame => "Waiting for the game",
        PipelineStatus.Minimized => "Paused: game minimized",
        PipelineStatus.NoCalibration => "No calibration: detection off",
        _ => "Running",
    };

    private void OnGameWindowChanged(object? sender, GameWindowState state) => Apply();

    private void Apply()
    {
        var wasRunning = Status == PipelineStatus.Running;
        DetectorLoad? reloaded = null; // new detectors, not yet handed to the pipeline
        var state = _tracker.State;
        if (state.Status == GameWindowStatus.NotFound)
        {
            _loadedSize = null; // a restarted game gets fresh detectors
        }

        if (state.CanOverlay)
        {
            var size = new PixelSize(state.ClientBounds.Width, state.ClientBounds.Height);
            if (_loadedSize != size)
            {
                Loaded = reloaded = _loader.Load(size);
                _loadedSize = size;
            }
        }

        var run = false;
        if (!IsEnabled)
        {
            Status = PipelineStatus.Stopped;
        }
        else if (state.Status == GameWindowStatus.NotFound)
        {
            Status = PipelineStatus.WaitingForGame;
        }
        else if (state.Status == GameWindowStatus.Minimized)
        {
            Status = PipelineStatus.Minimized;
        }
        else if (Loaded.Detectors.Count == 0)
        {
            Status = PipelineStatus.NoCalibration;
            run = _loadedSize is { } at && _needsFrames?.Invoke(at) == true;
        }
        else
        {
            Status = PipelineStatus.Running;
            run = true;
        }

        if (!run)
        {
            _capture.Stop(); // waits for the frame in flight, so nothing comes after the pause below
        }

        // Detection stopped, or started over with new detectors that know nothing of the old ones' state. The pause
        // goes out with the swap: the capture thread may be running, and nothing the new detectors publish may come
        // before it, or anything of the old ones after it.
        if (wasRunning && (!run || reloaded is not null))
        {
            Pipeline.Restart(reloaded?.Detectors, _loadedSize, resumes: run);
        }
        else if (reloaded is not null)
        {
            Pipeline.SetDetectors(reloaded.Detectors, _loadedSize);
        }

        if (run)
        {
            _capture.Start();
        }
    }
}
