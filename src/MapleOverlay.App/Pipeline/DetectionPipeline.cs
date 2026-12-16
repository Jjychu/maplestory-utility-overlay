using System.Diagnostics;
using MapleOverlay.Core.Detection;
using MapleOverlay.Core.Events;
using MapleOverlay.Vision.Quickslot;

namespace MapleOverlay.App.Pipeline;

/// <summary>
/// Hands each captured frame to the active detectors, one after another, on the capture thread. A frame's buffer
/// is reused by the next frame, so every detector must finish inside <see cref="OnFrame"/> (they all do: they
/// only read the pixels and publish events). A throwing detector is reported and doesn't stop the others.
/// The detector list is swapped as a whole, so it can change (new profile, new client size) while frames flow.
/// </summary>
internal sealed class DetectionPipeline(IEventPublisher events, Action<string, Exception>? onError = null, QuickslotLog? log = null)
{
    private readonly IEventPublisher _events = events ?? throw new ArgumentNullException(nameof(events));
    private readonly Action<string, Exception> _onError = onError ?? DefaultOnError;
    private readonly HashSet<string> _failing = [];
    private IDetector[] _detectors = [];
    private long _frames;
    private long _averageTicks;
    private long _lastFrameTicks;
    private string? _slowestId;
    private double _slowestMilliseconds;
    private double _lastMilliseconds;

    /// <summary>The detectors that will see the next frame.</summary>
    public IReadOnlyList<IDetector> Detectors => Volatile.Read(ref _detectors);

    /// <summary>Frames processed since the app started (frames with no detectors are not counted).</summary>
    public long FramesProcessed => Interlocked.Read(ref _frames);

    /// <summary>Moving average of the time detectors take per frame, in milliseconds (for the debug view).</summary>
    public double AverageMilliseconds => TimeSpan.FromTicks(Interlocked.Read(ref _averageTicks)).TotalMilliseconds;

    /// <summary>What the detectors took on the last frame they saw, in milliseconds. Read on the capture thread.</summary>
    public double LastMilliseconds => _lastMilliseconds;

    /// <summary>The detector that took longest on the last frame and how long (ms). Read on the capture thread.</summary>
    public (string? Id, double Milliseconds) SlowestDetector => (_slowestId, _slowestMilliseconds);

    public void SetDetectors(IEnumerable<IDetector> detectors)
    {
        ArgumentNullException.ThrowIfNull(detectors);
        Volatile.Write(ref _detectors, [.. detectors]);
    }

    /// <summary>
    /// Tells the modules that detection paused or started over (<see cref="DetectionPaused"/>, stamped with the last
    /// frame's time), so nothing keeps waiting for an event the old detectors can no longer send.
    /// </summary>
    public void ReportPaused(bool resumes = false) =>
        _events.Publish(new DetectionPaused(TimeSpan.FromTicks(Interlocked.Read(ref _lastFrameTicks)), resumes));

    /// <summary>Runs every detector on <paramref name="frame"/>. Called on the capture thread.</summary>
    public void OnFrame(CapturedFrame frame)
    {
        ArgumentNullException.ThrowIfNull(frame);
        var detectors = Volatile.Read(ref _detectors);
        if (detectors.Length == 0)
        {
            return;
        }

        Interlocked.Exchange(ref _lastFrameTicks, frame.Timestamp.Ticks);
        var start = Stopwatch.GetTimestamp();
        string? slowestId = null;
        var slowest = TimeSpan.Zero;
        foreach (var detector in detectors)
        {
            var detectorStart = Stopwatch.GetTimestamp();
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
            if (took > slowest)
            {
                slowest = took;
                slowestId = detector.Id;
            }
        }

        _slowestId = slowestId;
        _slowestMilliseconds = slowest.TotalMilliseconds;
        var elapsed = Stopwatch.GetElapsedTime(start).Ticks;
        _lastMilliseconds = TimeSpan.FromTicks(elapsed).TotalMilliseconds;
        var previous = Interlocked.Read(ref _averageTicks);
        Interlocked.Exchange(ref _averageTicks, previous == 0 ? elapsed : previous + (elapsed - previous) / 8);
        Interlocked.Increment(ref _frames);
    }

    private static void DefaultOnError(string detectorId, Exception ex) =>
        Trace.TraceError($"Detector '{detectorId}' failed: {ex}");
}
