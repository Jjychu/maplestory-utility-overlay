using System.IO;
using System.Diagnostics;
using MapleOverlay.App.Overlay;
using MapleOverlay.App.Settings;
using MapleOverlay.Calibration;
using CaptureOptions = MapleOverlay.Capture.CaptureOptions;
using CaptureService = MapleOverlay.Capture.CaptureService;
using GameCapture = MapleOverlay.Capture.GameCapture;
using SlowFrame = MapleOverlay.Capture.SlowFrame;
using MapleOverlay.Core.Detection;
using MapleOverlay.Core;
using MapleOverlay.Core.Events;
using MapleOverlay.Core.Settings;
using MapleOverlay.Core.Threading;
using MapleOverlay.Vision.BossBar;
using MapleOverlay.Vision.Quickslot;

namespace MapleOverlay.App.Pipeline;

/// <summary>Runs T2's <see cref="CaptureService"/>: frames go to the <see cref="DetectionPipeline"/> on its thread.</summary>
internal sealed class CaptureServiceRunner : ICaptureRunner
{
    private static readonly long ReportEvery = Stopwatch.Frequency * 5;
    private readonly CaptureService _service;
    private readonly DetectionPipeline _pipeline;
    private long _lastReport;
    private long _lastSlowReport;
    private int _slowSkipped;

    public CaptureServiceRunner(CaptureService service, DetectionPipeline pipeline)
    {
        _service = service ?? throw new ArgumentNullException(nameof(service));
        ArgumentNullException.ThrowIfNull(pipeline);
        _pipeline = pipeline;
        _service.FrameCaptured += (_, frame) => pipeline.OnFrame(frame);
        _service.CaptureFailed += OnCaptureFailed;
        _service.SlowFrameDetected += OnSlowFrame;
    }

    /// <summary>
    /// A frame took longer than <see cref="CaptureService.SlowFrameMilliseconds"/>: say where the time went, at most once a
    /// second (the rest are counted into the next line), so a stall shows up in <c>log.txt</c> without filling it.
    /// </summary>
    private void OnSlowFrame(object? sender, SlowFrame frame)
    {
        var now = Stopwatch.GetTimestamp();
        if (_lastSlowReport != 0 && now - _lastSlowReport < Stopwatch.Frequency)
        {
            _slowSkipped++;
            return;
        }
        _lastSlowReport = now;
        var skipped = _slowSkipped;
        _slowSkipped = 0;
        Trace.TraceInformation(DescribeSlowFrame(frame, _pipeline, skipped));
    }

    /// <summary>The log line for a slow frame; the pipeline's numbers are those of that same frame.</summary>
    internal static string DescribeSlowFrame(SlowFrame frame, DetectionPipeline pipeline, int alsoSlow)
    {
        var inv = System.Globalization.CultureInfo.InvariantCulture;
        var detectors = pipeline.LastMilliseconds;
        var others = Math.Max(0, frame.Deliver.TotalMilliseconds - detectors);
        var slowest = pipeline.SlowestDetector is { Id: { } id } d ? string.Create(inv, $" (slowest {id} {d.Milliseconds:0.0} ms)") : "";
        var more = alsoSlow > 0 ? string.Create(inv, $"; {alsoSlow} more slow frames since the last line") : "";
        return string.Create(inv,
            $"Slow frame: {(frame.Grab + frame.Deliver).TotalMilliseconds:0} ms = grab {frame.Grab.TotalMilliseconds:0.0}, detectors {detectors:0.0}{slowest}, other listeners {others:0.0}{more}");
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

    private LivePipeline(
        GameCapture capture, CaptureGameWindowTracker gameWindow, PipelineController controller, BossFightTracker bossFight,
        QuickslotBarTracker quickslotBar)
    {
        BossFight = bossFight;
        QuickslotBar = quickslotBar;
        _capture = capture;
        GameWindow = gameWindow;
        Controller = controller;
    }

    /// <summary>The game window as the overlay and alerts see it (UI-thread events).</summary>
    public IGameWindowTracker GameWindow { get; }

    public PipelineController Controller { get; }

    /// <summary>Whether a boss fight is on, kept across rebuilt detectors (read on any thread).</summary>
    public BossFightTracker BossFight { get; }

    /// <summary>Whether the quickslot bar is showing, kept across rebuilt detectors (read on any thread).</summary>
    public QuickslotBarTracker QuickslotBar { get; }

    /// <summary>How often the screen is read and each group of detectors checks.</summary>
    public DetectionRates Rates { get; private init; } = new();

    /// <summary>
    /// Applies the saved rates while running: the next frame is due at the new interval, the detectors follow at once.
    /// </summary>
    public void SetRates(ReadRateSettings settings)
    {
        Rates.Update(settings);
        _capture.Service.FramesPerSecond = Rates.Capture.FramesPerSecond;
    }

    /// <summary>The capture service, for its timings (the debug view).</summary>
    public CaptureService Capture => _capture.Service;

    /// <summary>Every captured frame, on the capture thread; its pixels are only valid during the call.</summary>
    public event EventHandler<CapturedFrame> FrameCaptured
    {
        add => _capture.Service.FrameCaptured += value;
        remove => _capture.Service.FrameCaptured -= value;
    }

    /// <param name="clock">Also stamps frames, so event timestamps match what modules compare against.</param>
    /// <param name="calibrationSettings">The global <c>calibration</c> section (the player's UI size).</param>
    /// <param name="weakMatch">Called on the capture thread with an icon id when a scaled icon is recognised only barely.</param>
    public static LivePipeline Create(
        IClock clock, IEventPublisher events, IUiDispatcher ui, CalibrationProfileStore profiles, ISettingsSection calibrationSettings,
        Func<QuickslotBarSetup?>? quickslotBar = null, Func<IReadOnlyList<QuickslotWatch>>? quickslotWatches = null,
        Func<CountdownIcons>? countdowns = null, Func<GameArea?>? gameArea = null, Action<string>? weakMatch = null, DetectionRates? rates = null,
        Func<IReadOnlyList<ChargeWatch>>? charges = null, Func<string, bool>? ownsChargeIcon = null,
        Func<bool>? fightReadings = null, Func<string?>? character = null)
    {
        ArgumentNullException.ThrowIfNull(clock);
        ArgumentNullException.ThrowIfNull(events);
        ArgumentNullException.ThrowIfNull(ui);
        ArgumentNullException.ThrowIfNull(profiles);
        ArgumentNullException.ThrowIfNull(calibrationSettings);

        rates ??= new DetectionRates();
        var capture = new GameCapture(new CaptureOptions { FramesPerSecond = rates.Capture.FramesPerSecond }, clock, gameArea);
        var gameWindow = new CaptureGameWindowTracker(capture.Tracker, ui);
        var log = QuickslotLog.FromEnvironment(
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "MapleOverlay"));
        var pipeline = new DetectionPipeline(events, log: log) { RegionsChanged = capture.SetRegions, CheckEvery = rates.EveryFor };
        capture.Tracker.PollFailed += (_, e) => System.Diagnostics.Trace.TraceWarning($"Looking for the game window failed: {e.Message}");
        var bossFight = new BossFightTracker();
        var quickslotBarState = new QuickslotBarTracker();
        var controller = new PipelineController(
            gameWindow,
            new CaptureServiceRunner(capture.Service, pipeline),
            new ProfileDetectorLoader(
                profiles, () => calibrationSettings.Get<Calibration.CalibrationSettings>().ValidUiScale, quickslotBar, quickslotWatches,
                size => calibrationSettings.Get<Calibration.CalibrationSettings>().UiScaleFor(size, profiles), countdowns, bossFight, weakMatch,
                quickslotBarState, rates, charges, ownsChargeIcon, fightReadings, character: character),
            pipeline,
            // An uncalibrated UI size still has to be watched, or switching to the calibrated one goes unnoticed.
            size => UiLayout.UiScalesDiffer(size) && quickslotBar?.Invoke() is not null);
        return new LivePipeline(capture, gameWindow, controller, bossFight, quickslotBarState) 
        {
            _log = log, Rates = rates, _unseen = new UnseenFight(bossFight, clock, events),
        };
    }

    /// <summary>Starts polling for the game window; capture starts once the game is visible and calibrated.</summary>
    public void Start()
    {
        _unseenTimer = new System.Windows.Threading.DispatcherTimer(
            UnseenFight.Every, System.Windows.Threading.DispatcherPriority.Background, (_, _) => _unseen?.Check(Controller.Status),
            System.Windows.Threading.Dispatcher.CurrentDispatcher);
        Controller.Start();
        _capture.Tracker.Start();
    }

    public void Dispose()
    {
        _unseenTimer?.Stop();
        Controller.Dispose();
        GameWindow.Dispose();
        _capture.Dispose();
        _log?.Dispose(); // after capture stops, so the last rows are written
    }

    private IDisposable? _log;
    private UnseenFight? _unseen;
    private System.Windows.Threading.DispatcherTimer? _unseenTimer;
}
