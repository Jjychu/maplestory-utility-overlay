using System.IO;
using System.Diagnostics;
using MapleOverlay.App.Overlay;
using MapleOverlay.Calibration;
using CaptureOptions = MapleOverlay.Capture.CaptureOptions;
using CaptureService = MapleOverlay.Capture.CaptureService;
using GameCapture = MapleOverlay.Capture.GameCapture;
using MapleOverlay.Core.Detection;
using MapleOverlay.Core;
using MapleOverlay.Core.Events;
using MapleOverlay.Core.Settings;
using MapleOverlay.Core.Threading;

namespace MapleOverlay.App.Pipeline;

/// <summary>Runs T2's <see cref="CaptureService"/>: frames go to the <see cref="DetectionPipeline"/> on its thread.</summary>
internal sealed class CaptureServiceRunner : ICaptureRunner
{
    private static readonly long ReportEvery = Stopwatch.Frequency * 5;
    private readonly CaptureService _service;
    private long _lastReport;

    public CaptureServiceRunner(CaptureService service, DetectionPipeline pipeline)
    {
        _service = service ?? throw new ArgumentNullException(nameof(service));
        ArgumentNullException.ThrowIfNull(pipeline);
        _service.FrameCaptured += (_, frame) => pipeline.OnFrame(frame);
        _service.CaptureFailed += OnCaptureFailed;
    }

    public bool IsRunning => _service.IsRunning;

    public void Start() => _service.Start();

    public void Stop() => _service.Stop();

    /// <summary>A failing source (e.g. capture unsupported) would fail at every frame; log at most every 5 s.</summary>
    private void OnCaptureFailed(object? sender, Exception ex)
    {
        var now = Stopwatch.GetTimestamp();
        var last = Interlocked.Read(ref _lastReport);
        if (last != 0 && now - last < ReportEvery)
        {
            return;
        }
        Interlocked.Exchange(ref _lastReport, now);
        Trace.TraceError($"Capture failed: {ex}");
    }
}

/// <summary>
/// The live pipeline wired together: game window tracker and capture (T2) → detectors built from the saved
/// calibration → the event bus → modules. Screen-reading only. Create on the UI thread, then <see cref="Start"/>.
/// </summary>
internal sealed class LivePipeline : IDisposable
{
    private readonly GameCapture _capture;

    private LivePipeline(GameCapture capture, CaptureGameWindowTracker gameWindow, PipelineController controller)
    {
        _capture = capture;
        GameWindow = gameWindow;
        Controller = controller;
    }

    /// <summary>The game window as the overlay and alerts see it (UI-thread events).</summary>
    public IGameWindowTracker GameWindow { get; }

    public PipelineController Controller { get; }

    /// <summary>Every captured frame, on the capture thread; its pixels are only valid during the call.</summary>
    public event EventHandler<CapturedFrame> FrameCaptured
    {
        add => _capture.Service.FrameCaptured += value;
        remove => _capture.Service.FrameCaptured -= value;
    }

    /// <param name="clock">Also stamps frames, so event timestamps match what modules compare against.</param>
    /// <param name="calibrationSettings">The global <c>calibration</c> section (the player's UI size).</param>
    public static LivePipeline Create(
        IClock clock, IEventPublisher events, IUiDispatcher ui, CalibrationProfileStore profiles, ISettingsSection calibrationSettings,
        Func<QuickslotBarSetup?>? quickslotBar = null, Func<IReadOnlyList<QuickslotWatch>>? quickslotWatches = null,
        Func<CountdownIcons>? countdowns = null)
    {
        ArgumentNullException.ThrowIfNull(clock);
        ArgumentNullException.ThrowIfNull(events);
        ArgumentNullException.ThrowIfNull(ui);
        ArgumentNullException.ThrowIfNull(profiles);
        ArgumentNullException.ThrowIfNull(calibrationSettings);

        var capture = new GameCapture(new CaptureOptions(), clock);
        var gameWindow = new CaptureGameWindowTracker(capture.Tracker, ui);
        var log = QuickslotLog.FromEnvironment(
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "MapleOverlay"));
        var pipeline = new DetectionPipeline(events, log: log);
        capture.Tracker.PollFailed += (_, e) => System.Diagnostics.Trace.TraceWarning($"Looking for the game window failed: {e.Message}");
        var controller = new PipelineController(
            gameWindow,
            new CaptureServiceRunner(capture.Service, pipeline),
            new ProfileDetectorLoader(
                profiles, () => calibrationSettings.Get<Calibration.CalibrationSettings>().ValidUiScale, quickslotBar, quickslotWatches,
                size => calibrationSettings.Get<Calibration.CalibrationSettings>().UiScaleFor(size, profiles), countdowns),
            pipeline,
            // An uncalibrated UI size still has to be watched, or switching to the calibrated one goes unnoticed.
            size => UiLayout.UiScalesDiffer(size) && quickslotBar?.Invoke() is not null);
        return new LivePipeline(capture, gameWindow, controller) { _log = log };
    }

    /// <summary>Starts polling for the game window; capture starts once the game is visible and calibrated.</summary>
    public void Start()
    {
        Controller.Start();
        _capture.Tracker.Start();
    }

    public void Dispose()
    {
        Controller.Dispose();
        GameWindow.Dispose();
        _capture.Dispose();
        _log?.Dispose(); // after capture stops, so the last rows are written
    }

    private IDisposable? _log;
}
