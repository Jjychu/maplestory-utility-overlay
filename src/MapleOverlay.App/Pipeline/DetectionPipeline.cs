using System.Diagnostics;
using MapleOverlay.Calibration;
using MapleOverlay.Core;
using MapleOverlay.Core.Detection;
using MapleOverlay.Core.Diagnostics;
using MapleOverlay.Core.Events;
using MapleOverlay.Vision.Quickslot;

namespace MapleOverlay.App.Pipeline;

/// <summary>
/// Hands each captured frame to the active detectors, one after another, on the capture thread. A frame's buffer
/// is reused by the next frame, so every detector must finish inside <see cref="OnFrame"/> (they all do: they
/// only read the pixels and publish events). A throwing detector is reported and doesn't stop the others.
/// The detector list is swapped as a whole, so it can change (new profile, new client size) while frames flow.
/// <see cref="Restart"/> swaps it between two frames, so that <c>DetectionPaused</c> falls between the old detectors'
/// events and the new ones'.
/// </summary>
internal sealed class DetectionPipeline(IEventPublisher events, Action<string, Exception>? onError = null, QuickslotLog? log = null)
{
    private readonly IEventPublisher _events = events ?? throw new ArgumentNullException(nameof(events));
    private readonly Action<string, Exception> _onError = onError ?? DefaultOnError;
    private readonly HashSet<string> _failing = [];
    private readonly object _planGate = new();
    // Held while a frame runs through the detectors. Taken before _planGate where both are.
    private readonly object _frameGate = new();
    private Plan _plan = new([], null);
    private volatile bool _regionsMoved;
    private PixelSize? _client;
    private Func<PixelSize, IReadOnlyList<ClientRect>>? _extraRegions;
    private long _frames;
    private long _frameIndex;
    private long _averageTicks;
    private long _lastFrameTicks;
    private string? _slowestId;
    private double _slowestMilliseconds;
    private double _lastMilliseconds;
    private readonly Dictionary<string, long> _detectorAverageTicks = [];

    /// <summary>
    /// How many captured frames pass between two checks of a detector (1: every frame), asked at each frame. A detector set
    /// to check less often sees every n-th frame; detectors that share a group get the same n and run on the same frames.
    /// </summary>
    public Func<string, int>? CheckEvery { get; set; }

    /// <summary>The detectors and the client-area rectangles to read for them, swapped together.</summary>
    private sealed record Plan(IDetector[] Detectors, IReadOnlyList<ClientRect>? Regions);

    /// <summary>The detectors that will see the next frame.</summary>
    public IReadOnlyList<IDetector> Detectors => Volatile.Read(ref _plan).Detectors;

    /// <summary>
    /// What capture has to read back for the current detectors (and <see cref="ExtraRegions"/>), or null for the whole
    /// client area. Set by <see cref="SetDetectors"/>; the source is told through <see cref="RegionsChanged"/>.
    /// </summary>
    public IReadOnlyList<ClientRect>? Regions => Volatile.Read(ref _plan).Regions;

    /// <summary>
    /// Called (on the thread that changed the detectors) with the rectangles capture should read from now on, null
    /// for the whole client area. Frames read for an older list are skipped until the first one read for this list.
    /// </summary>
    public Action<IReadOnlyList<ClientRect>?>? RegionsChanged { get; set; }

    /// <summary>
    /// Areas that other frame consumers need besides the detectors (the UI-size watcher), for a client size. Call
    /// <see cref="RefreshRegions"/> when the answer changes without the detectors changing.
    /// </summary>
    public Func<PixelSize, IReadOnlyList<ClientRect>>? ExtraRegions
    {
        get => _extraRegions;
        set => _extraRegions = value;
    }

    /// <summary>Frames processed since the app started (frames with no detectors are not counted).</summary>
    public long FramesProcessed => Interlocked.Read(ref _frames);

    /// <summary>Moving average of the time detectors take per frame, in milliseconds (for the debug view).</summary>
    public double AverageMilliseconds => TimeSpan.FromTicks(Interlocked.Read(ref _averageTicks)).TotalMilliseconds;

    /// <summary>What the detectors took on the last frame they saw, in milliseconds. Read on the capture thread.</summary>
    public double LastMilliseconds => _lastMilliseconds;

    /// <summary>The detector that took longest on the last frame and how long (ms). Read on the capture thread.</summary>
    public (string? Id, double Milliseconds) SlowestDetector => (_slowestId, _slowestMilliseconds);

    /// <summary>
    /// Moving average of each current detector's time per frame, in milliseconds, in the order they run (for the
    /// debug view). A detector that hasn't seen a frame yet is left out. Safe to read from any thread.
    /// </summary>
    public IReadOnlyList<(string Id, double Milliseconds)> DetectorAverages
    {
        get
        {
            var detectors = Detectors;
            var result = new List<(string, double)>(detectors.Count);
            lock (_detectorAverageTicks)
            {
                foreach (var detector in detectors)
                {
                    if (_detectorAverageTicks.TryGetValue(detector.Id, out var ticks))
                    {
                        result.Add((detector.Id, TimeSpan.FromTicks(ticks).TotalMilliseconds));
                    }
                }
            }
            return result;
        }
    }

    /// <param name="detectors">The detectors for the next frames.</param>
    /// <param name="client">
    /// The client size they were built for. With it, capture reads back only the rectangles they declare
    /// (<see cref="IDetector.RegionsOfInterest"/>); without it, the whole client area.
    /// </param>
    public void SetDetectors(IEnumerable<IDetector> detectors, PixelSize? client = null)
    {
        ArgumentNullException.ThrowIfNull(detectors);
        lock (_planGate)
        {
            _client = client;
            Apply([.. detectors]);
        }
    }

    /// <summary>Works out the rectangles again (the extra areas changed) and tells capture if they differ.</summary>
    public void RefreshRegions()
    {
        lock (_planGate)
        {
            Apply(Volatile.Read(ref _plan).Detectors);
        }
    }

    // Called with _planGate held. The plan is published before the source hears of it: a frame read for the old
    // rectangles that is still in flight is skipped by OnFrame instead of being read as if it held the new ones.
    private void Apply(IDetector[] detectors)
    {
        var current = Volatile.Read(ref _plan);
        if (!ReferenceEquals(detectors, current.Detectors))
        {
            // Before the rectangles are asked for, so a change can't fall between the two.
            Follow(current.Detectors, detectors);
        }
        var regions = _client is { } size ? Union(detectors, size) : null;
        if (regions is not null && current.Regions is not null && regions.SequenceEqual(current.Regions))
        {
            regions = current.Regions; // the same rectangles: keep the list capture already holds
        }
        Volatile.Write(ref _plan, new Plan(detectors, regions));
        if (!ReferenceEquals(regions, current.Regions))
        {
            RegionsChanged?.Invoke(regions);
        }
    }

    // Swapped detectors are let go of, so they can't keep this pipeline busy or be kept alive by it.
    private void Follow(IDetector[] old, IDetector[] detectors)
    {
        foreach (var moving in old.OfType<IMovingRegions>())
        {
            moving.RegionsChanged -= OnDetectorRegionsChanged;
        }
        foreach (var moving in detectors.OfType<IMovingRegions>())
        {
            moving.RegionsChanged += OnDetectorRegionsChanged;
        }
    }

    // Raised from inside a detector's Process, where the detector may hold a lock of its own that its RegionsOfInterest
    // needs too. Taking _planGate here could then wait for a UI thread that holds it and waits for the detector, so this
    // only leaves a note; Detect acts on it once the frame's detectors are done.
    private void OnDetectorRegionsChanged(object? sender, EventArgs e) => _regionsMoved = true;

    private IReadOnlyList<ClientRect>? Union(IDetector[] detectors, PixelSize size)
    {
        var lists = new List<IReadOnlyList<ClientRect>?>(detectors.Length + 1);
        foreach (var detector in detectors)
        {
            try
            {
                lists.Add(detector.RegionsOfInterest);
            }
            catch (Exception ex)
            {
                _onError(detector.Id, ex);
                lists.Add(null); // can't say what it reads: capture everything
            }
        }
        if (_extraRegions?.Invoke(size) is { Count: > 0 } extra)
        {
            lists.Add(extra);
        }
        return ReadRegions.Union(lists, size.Width, size.Height);
    }

    /// <summary>
    /// Tells the modules that detection paused or started over (<see cref="DetectionPaused"/>, stamped with the last
    /// frame's time), so nothing keeps waiting for an event the old detectors can no longer send.
    /// </summary>
    public void ReportPaused(bool resumes = false) =>
        _events.Publish(new DetectionPaused(TimeSpan.FromTicks(Interlocked.Read(ref _lastFrameTicks)), resumes));

    /// <summary>
    /// Reports the pause and swaps the detectors as one step between two frames. It waits for the frame being detected,
    /// so everything the old detectors publish comes before <c>DetectionPaused</c>, and no frame reaches the new ones
    /// until the pause is published. Events are delivered in the order published.
    /// </summary>
    /// <param name="detectors">The new detectors, or null to keep the current ones.</param>
    /// <param name="client">As in <see cref="SetDetectors"/>.</param>
    /// <param name="resumes">Whether detection carries on after this.</param>
    public void Restart(IEnumerable<IDetector>? detectors, PixelSize? client, bool resumes)
    {
        lock (_frameGate)
        {
            ReportPaused(resumes);
            if (detectors is not null)
            {
                SetDetectors(detectors, client);
            }
        }
    }

    /// <summary>Runs every detector on <paramref name="frame"/>. Called on the capture thread.</summary>
    public void OnFrame(CapturedFrame frame)
    {
        ArgumentNullException.ThrowIfNull(frame);
        lock (_frameGate)
        {
            Detect(frame);
        }
    }

    // Called with _frameGate held.
    private void Detect(CapturedFrame frame)
    {
        var plan = Volatile.Read(ref _plan);
        var detectors = plan.Detectors;
        if (detectors.Length == 0 || !frame.IsReadFor(plan.Regions))
        {
            return; // nothing to run, or a frame read for the rectangles before these detectors
        }

        Interlocked.Exchange(ref _lastFrameTicks, frame.Timestamp.Ticks);
        var start = Stopwatch.GetTimestamp();
        string? slowestId = null;
        var slowest = TimeSpan.Zero;
        var index = _frameIndex++;
        foreach (var detector in detectors)
        {
            if (CheckEvery?.Invoke(detector.Id) is > 1 and var every && index % every != 0)
            {
                continue;
            }
            var detectorStart = Stopwatch.GetTimestamp();
            var detectorCpu = PerfProbe.ThreadCpuTicks();
            try
            {
                detector.Process(frame, _events);
                if (log is not null && detector is QuickslotReadyFlashDetector quickslot)
                {
                    log.Record(frame.Timestamp, quickslot.LastCells, quickslot.Covered);
                }
                lock (_failing)
                {
                    _failing.Remove(detector.Id);
                }
            }
            catch (Exception ex)
            {
                bool first;
                lock (_failing)
                {
                    first = _failing.Add(detector.Id); // report a repeating failure once, not at every frame
                }
                if (first)
                {
                    _onError(detector.Id, ex);
                }
            }
            var took = Stopwatch.GetElapsedTime(detectorStart);
            if (PerfProbe.Enabled)
            {
                PerfProbe.RecordWithCpu("detector " + detector.Id, took.Ticks, detectorCpu);
            }
            lock (_detectorAverageTicks)
            {
                _detectorAverageTicks[detector.Id] = _detectorAverageTicks.TryGetValue(detector.Id, out var average)
                    ? average + (took.Ticks - average) / 8
                    : took.Ticks;
            }
            if (took > slowest)
            {
                slowest = took;
                slowestId = detector.Id;
            }
        }

        if (_regionsMoved)
        {
            _regionsMoved = false; // first: a change after this is another one
            RefreshRegions();
        }

        _slowestId = slowestId;
        _slowestMilliseconds = slowest.TotalMilliseconds;
        var elapsed = Stopwatch.GetElapsedTime(start).Ticks;
        _lastMilliseconds = TimeSpan.FromTicks(elapsed).TotalMilliseconds;
        PerfProbe.Record("detectors.all", elapsed);
        var previous = Interlocked.Read(ref _averageTicks);
        Interlocked.Exchange(ref _averageTicks, previous == 0 ? elapsed : previous + (elapsed - previous) / 8);
        Interlocked.Increment(ref _frames);
    }

    private static void DefaultOnError(string detectorId, Exception ex) =>
        Trace.TraceError($"Detector '{detectorId}' failed: {ex}");
}
