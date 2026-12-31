using System.Diagnostics;
using MapleOverlay.Core.Detection;
using MapleOverlay.Core.Diagnostics;

namespace MapleOverlay.Capture;

/// <summary>One frame that took long: how long getting it took and how long everything that listens for frames took.</summary>
/// <param name="Timestamp">The frame's capture time (the clock used for events).</param>
/// <param name="Grab">Without the time spent asleep until a fresh frame arrived.</param>
public sealed record SlowFrame(TimeSpan Timestamp, TimeSpan Grab, TimeSpan Deliver);

/// <summary>
/// Pulls frames from an <see cref="IFrameSource"/> at a configurable rate on its own background thread and hands
/// each one to <see cref="FrameCaptured"/> subscribers (detectors) on that same thread.
/// </summary>
/// <remarks>
/// Subscribers run one after another on the capture thread and must not keep the frame (its buffer is reused);
/// a slow subscriber lowers the effective frame rate rather than queueing frames up. The service does not own
/// the source: dispose it after disposing the service.
/// </remarks>
public sealed class CaptureService : IDisposable
{
    private readonly IFrameSource _source;
    private readonly object _gate = new();
    private readonly AutoResetEvent _wake = new(false);
    private readonly Func<TimeSpan> _now;
    private readonly Action<WaitHandle, TimeSpan> _wait;
    private double _framesPerSecond;
    private Thread? _thread;
    private volatile bool _stopRequested;
    private long _framesDelivered;
    private long _grabTicks;
    private long _deliverTicks;
    private bool _disposed;

    public CaptureService(IFrameSource source, double framesPerSecond = CaptureOptions.DefaultFramesPerSecond)
        : this(source, framesPerSecond, FrameClock.PerformanceCounterNow, static (wake, time) => wake.WaitOne(time))
    {
    }

    /// <param name="now">The time the frame rate is kept by.</param>
    /// <param name="wait">Sleeps until the next frame is due, or less if the handle is set. Both are replaced in tests.</param>
    internal CaptureService(IFrameSource source, double framesPerSecond, Func<TimeSpan> now, Action<WaitHandle, TimeSpan> wait)
    {
        ArgumentNullException.ThrowIfNull(source);
        CaptureOptions.ValidateFramesPerSecond(framesPerSecond);
        _source = source;
        _framesPerSecond = framesPerSecond;
        _now = now;
        _wait = wait;
    }

    /// <summary>A new frame, raised on the capture thread.</summary>
    public event EventHandler<CapturedFrame>? FrameCaptured;

    /// <summary>The source or a subscriber threw. Raised on the capture thread; capturing carries on.</summary>
    public event EventHandler<Exception>? CaptureFailed;

    /// <summary>
    /// A frame took longer than <see cref="SlowFrameMilliseconds"/> to get and deliver. Raised on the capture thread,
    /// right after the frame's subscribers have run, so they can still read what they measured for this frame.
    /// </summary>
    public event EventHandler<SlowFrame>? SlowFrameDetected;

    /// <summary>How long a frame (grab and all subscribers) may take before <see cref="SlowFrameDetected"/> is raised.</summary>
    public double SlowFrameMilliseconds { get; set; } = 40;

    /// <summary>Target capture rate; changes take effect immediately, also while running.</summary>
    public double FramesPerSecond
    {
        get => Volatile.Read(ref _framesPerSecond);
        set
        {
            CaptureOptions.ValidateFramesPerSecond(value);
            Volatile.Write(ref _framesPerSecond, value);
            _wake.Set();
        }
    }

    public bool IsRunning
    {
        get
        {
            lock (_gate)
            {
                return _thread is not null;
            }
        }
    }

    /// <summary>How many frames have been handed to subscribers so far.</summary>
    public long FramesDelivered => Interlocked.Read(ref _framesDelivered);

    /// <summary>
    /// Moving average of the time spent getting a frame from the source (with the readback from the GPU, without the
    /// sleep until a fresh frame arrives), in milliseconds, over the frames that came through (for the debug view).
    /// </summary>
    public double AverageGrabMilliseconds => TimeSpan.FromTicks(Interlocked.Read(ref _grabTicks)).TotalMilliseconds;

    /// <summary>
    /// Moving average of the time every <see cref="FrameCaptured"/> subscriber together takes per frame, in
    /// milliseconds (for the debug view).
    /// </summary>
    public double AverageDeliverMilliseconds => TimeSpan.FromTicks(Interlocked.Read(ref _deliverTicks)).TotalMilliseconds;

    /// <summary>Starts the capture thread. Does nothing if already running.</summary>
    public void Start()
    {
        lock (_gate)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            if (_thread is not null)
            {
                return;
            }
            _stopRequested = false;
            _thread = new Thread(Run)
            {
                IsBackground = true,
                Name = "MapleOverlay capture",
                Priority = ThreadPriority.BelowNormal, // never compete with the game
            };
            _thread.Start();
        }
    }

    /// <summary>Stops the capture thread and waits for the current frame to finish.</summary>
    public void Stop()
    {
        Thread? thread;
        lock (_gate)
        {
            thread = _thread;
            _thread = null;
            _stopRequested = true;
        }
        if (thread is null)
        {
            return;
        }
        _wake.Set();
        if (thread != Thread.CurrentThread)
        {
            thread.Join();
        }
    }

    /// <summary>
    /// Grabs one frame now and delivers it on the calling thread. Returns true if a frame was delivered.
    /// Meant for tests and tools; don't call it while the service is running.
    /// </summary>
    public bool CaptureOnce() => CaptureOnce(behind: false);

    private bool CaptureOnce(bool behind)
    {
        var waited = TimeSpan.Zero;
        CapturedFrame? frame;
        var cpuStart = PerfProbe.ThreadCpuTicks();
        var grabStart = Stopwatch.GetTimestamp();
        try
        {
            frame = _source is IPacedFrameSource paced ? paced.TryGetFrame(behind, out waited) : _source.TryGetFrame();
        }
        catch (Exception ex)
        {
            CaptureFailed?.Invoke(this, ex);
            return false;
        }
        if (frame is null)
        {
            return false;
        }

        var deliverStart = Stopwatch.GetTimestamp();
        var grab = Stopwatch.GetElapsedTime(grabStart, deliverStart) - waited;
        PerfProbe.RecordWithCpu("capture.grab", grab.Ticks, cpuStart);
        Average(ref _grabTicks, grab.Ticks);
        if (FrameCaptured is { } handlers)
        {
            foreach (EventHandler<CapturedFrame> handler in handlers.GetInvocationList())
            {
                var handlerStart = PerfProbe.Start();
                try
                {
                    handler(this, frame);
                }
                catch (Exception ex)
                {
                    CaptureFailed?.Invoke(this, ex); // one bad consumer must not starve the others
                }
                if (handlerStart != 0)
                {
                    PerfProbe.Stop("capture.listener " + (handler.Target?.GetType().Name ?? handler.Method.Name), handlerStart);
                }
            }
        }
        var deliver = Stopwatch.GetElapsedTime(deliverStart);
        Average(ref _deliverTicks, deliver.Ticks);
        PerfProbe.Record("capture.deliver", deliver.Ticks);
        PerfProbe.RecordWithCpu("capture.frame", (grab + deliver).Ticks, cpuStart);
        Interlocked.Increment(ref _framesDelivered);
        if ((grab + deliver).TotalMilliseconds >= SlowFrameMilliseconds && SlowFrameDetected is { } slow)
        {
            try
            {
                slow(this, new SlowFrame(frame.Timestamp, grab, deliver));
            }
            catch (Exception ex)
            {
                CaptureFailed?.Invoke(this, ex);
            }
        }
        return true;
    }

    // Only this (the capture) thread writes, so a plain read-then-exchange is enough.
    private static void Average(ref long average, long ticks)
    {
        var previous = Interlocked.Read(ref average);
        Interlocked.Exchange(ref average, previous == 0 ? ticks : previous + (ticks - previous) / 8);
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }
        Stop();
        _disposed = true;
        _wake.Dispose();
    }

    private void Run()
    {
        PerfProbe.NameThread("capture");
        TimeSpan? lastStart = null;
        var behind = false; // the last frame ran past this one's time
        while (!_stopRequested)
        {
            if (lastStart is { } last)
            {
                // Recomputed on every pass, so a rate change applies to the frame already being waited for.
                // A frame that ran long just makes the next one due now; missed frames are not made up in a burst.
                var wait = last + TimeSpan.FromSeconds(1 / FramesPerSecond) - _now();
                if (wait > TimeSpan.Zero)
                {
                    behind = false;
                    _wait(_wake, wait);
                    continue;
                }
            }

            lastStart = _now(); // before any wait for a fresh frame, so that wait doesn't slow the rate
            try
            {
                CaptureOnce(behind);
            }
            catch (Exception ex)
            {
                // CaptureOnce already catches source and subscriber errors; this guards the error handlers themselves.
                Debug.WriteLine($"Capture loop error: {ex}");
            }
            behind = true; // unless the next pass finds time left to wait
        }

        try
        {
            (_source as ISuspendableFrameSource)?.Suspend(); // so the next frame isn't one from before the stop
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"Capture suspend error: {ex}");
        }
    }
}
