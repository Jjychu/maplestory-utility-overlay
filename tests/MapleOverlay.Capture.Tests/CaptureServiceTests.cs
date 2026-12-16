using System.Diagnostics;
using MapleOverlay.Core.Detection;

namespace MapleOverlay.Capture.Tests;

public class CaptureServiceTests
{
    [Fact]
    public void CaptureOnce_delivers_the_source_frame_to_every_subscriber()
    {
        var source = new QueueFrameSource(Frame(1));
        using var service = new CaptureService(source);
        var seen = new List<string>();
        service.FrameCaptured += (_, f) => seen.Add($"a{f.Timestamp.TotalSeconds}");
        service.FrameCaptured += (_, f) => seen.Add($"b{f.Timestamp.TotalSeconds}");

        Assert.True(service.CaptureOnce());

        Assert.Equal(["a1", "b1"], seen);
        Assert.Equal(1, service.FramesDelivered);
    }

    [Fact]
    public void A_frame_over_the_limit_is_reported_with_where_the_time_went()
    {
        using var service = new CaptureService(new QueueFrameSource(Frame(1), Frame(2)));
        service.SlowFrameMilliseconds = 40;
        var slow = new List<SlowFrame>();
        service.SlowFrameDetected += (_, f) => slow.Add(f);
        var delay = 5;
        service.FrameCaptured += (_, _) => Thread.Sleep(delay);

        service.CaptureOnce();
        delay = 60;
        service.CaptureOnce();

        var one = Assert.Single(slow);
        Assert.Equal(TimeSpan.FromSeconds(2), one.Timestamp);
        Assert.InRange(one.Deliver.TotalMilliseconds, 55, 5000);
        Assert.True(one.Grab < one.Deliver);
    }

    [Fact]
    public void The_time_subscribers_take_is_measured_apart_from_the_grab()
    {
        using var service = new CaptureService(new QueueFrameSource(Frame(1), Frame(2)));
        service.FrameCaptured += (_, _) => Thread.Sleep(30);
        Assert.Equal(0, service.AverageDeliverMilliseconds);

        service.CaptureOnce();
        service.CaptureOnce();

        Assert.InRange(service.AverageDeliverMilliseconds, 25, 1000);
        Assert.InRange(service.AverageGrabMilliseconds, 0, service.AverageDeliverMilliseconds);
    }

    [Fact]
    public void No_frame_means_no_delivery()
    {
        using var service = new CaptureService(new QueueFrameSource());
        var delivered = 0;
        service.FrameCaptured += (_, _) => delivered++;

        Assert.False(service.CaptureOnce());

        Assert.Equal(0, delivered);
        Assert.Equal(0, service.FramesDelivered);
    }

    [Fact]
    public void A_throwing_subscriber_is_reported_and_does_not_stop_the_others()
    {
        using var service = new CaptureService(new QueueFrameSource(Frame(1)));
        var errors = new List<Exception>();
        var secondRan = false;
        service.CaptureFailed += (_, ex) => errors.Add(ex);
        service.FrameCaptured += (_, _) => throw new InvalidOperationException("boom");
        service.FrameCaptured += (_, _) => secondRan = true;

        service.CaptureOnce();

        Assert.True(secondRan);
        Assert.IsType<InvalidOperationException>(Assert.Single(errors));
    }

    [Fact]
    public void A_throwing_source_is_reported()
    {
        using var service = new CaptureService(new ThrowingFrameSource());
        Exception? error = null;
        service.CaptureFailed += (_, ex) => error = ex;

        Assert.False(service.CaptureOnce());

        Assert.IsType<TimeoutException>(error);
    }

    [Fact]
    public void Running_service_delivers_frames_on_its_own_background_thread_until_stopped()
    {
        var source = new EndlessFrameSource();
        using var service = new CaptureService(source, framesPerSecond: 60);
        using var enough = new CountdownEvent(3);
        int? captureThreadId = null;
        var wasBackground = false;
        service.FrameCaptured += (_, _) =>
        {
            captureThreadId = Environment.CurrentManagedThreadId;
            wasBackground = Thread.CurrentThread.IsBackground;
            if (!enough.IsSet)
            {
                enough.Signal();
            }
        };

        service.Start();
        Assert.True(service.IsRunning);
        Assert.True(enough.Wait(TimeSpan.FromSeconds(5)));
        service.Stop();

        Assert.False(service.IsRunning);
        Assert.NotNull(captureThreadId);
        Assert.NotEqual(Environment.CurrentManagedThreadId, captureThreadId);
        Assert.True(wasBackground);
        var afterStop = source.Calls;
        Thread.Sleep(100);
        Assert.Equal(afterStop, source.Calls);
    }

    [Fact]
    public void Frame_rate_limits_how_often_the_source_is_asked()
    {
        const double framesPerSecond = 10;
        var source = new EndlessFrameSource();
        using var service = new CaptureService(source, framesPerSecond: framesPerSecond);
        var clock = Stopwatch.StartNew();

        service.Start();
        // Lower bound: the service really runs (waits for a condition, not a fixed sleep).
        Assert.True(WaitUntil(() => source.Calls >= 3, TimeSpan.FromSeconds(10)), $"only {source.Calls} frames");
        service.Stop();
        var elapsed = clock.Elapsed.TotalSeconds;

        // Upper bound, scaled to the real elapsed time so a slow or busy machine can't break it: frames are at
        // least 1/fps apart and the first one is immediate, so a run of `elapsed` seconds holds at most
        // elapsed * fps + 1 frames. An unthrottled loop would exceed this by orders of magnitude.
        Assert.True(
            source.Calls <= elapsed * framesPerSecond + 1,
            $"{source.Calls} frames in {elapsed:F3} s at {framesPerSecond} fps");
    }

    [Fact]
    public void Raising_the_frame_rate_while_running_takes_effect()
    {
        var source = new EndlessFrameSource();
        using var service = new CaptureService(source, framesPerSecond: CaptureOptions.MinFramesPerSecond);
        service.Start();
        // First frame is immediate; at the minimum rate the next one is due 2 s after it.
        Assert.True(WaitUntil(() => source.Calls >= 1, TimeSpan.FromSeconds(10)), "no first frame");

        service.FramesPerSecond = CaptureOptions.MaxFramesPerSecond;

        // At 60 fps five more frames take about 80 ms. The old schedule would not deliver the second one
        // until 2 s after the first, so reaching 6 frames within 1.5 s proves the new rate was applied.
        var reached = WaitUntil(() => source.Calls >= 6, TimeSpan.FromSeconds(1.5));
        service.Stop();

        Assert.True(reached, $"only {source.Calls} frames 1.5 s after raising the rate to 60 fps");
    }

    /// <summary>Polls until the condition holds or the timeout passes. Returns whether it held.</summary>
    private static bool WaitUntil(Func<bool> condition, TimeSpan timeout)
    {
        var clock = Stopwatch.StartNew();
        while (!condition())
        {
            if (clock.Elapsed > timeout)
            {
                return false;
            }
            Thread.Sleep(1);
        }
        return true;
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    [InlineData(1000)]
    [InlineData(double.NaN)]
    public void Rejects_out_of_range_frame_rates(double fps)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new CaptureService(new QueueFrameSource(), fps));
        using var service = new CaptureService(new QueueFrameSource());
        Assert.Throws<ArgumentOutOfRangeException>(() => service.FramesPerSecond = fps);
    }

    [Fact]
    public void Start_and_stop_are_idempotent_and_dispose_stops()
    {
        var service = new CaptureService(new EndlessFrameSource());
        service.Start();
        service.Start();
        service.Stop();
        service.Stop();
        service.Start();

        service.Dispose();

        Assert.False(service.IsRunning);
        Assert.Throws<ObjectDisposedException>(service.Start);
    }

    private static CapturedFrame Frame(double seconds) =>
        new(1, 1, 4, new byte[4], TimeSpan.FromSeconds(seconds));

    [Fact]
    public void Stopping_lets_the_source_go_until_the_next_start()
    {
        var source = new SuspendableSource();
        using var service = new CaptureService(source, 60);

        service.Start();
        service.Stop();

        Assert.Equal(1, source.Suspended);
    }

    private sealed class SuspendableSource : ISuspendableFrameSource
    {
        public int Suspended { get; private set; }

        public CapturedFrame? TryGetFrame() => null;

        public void Suspend() => Suspended++;

        public void Dispose()
        {
        }
    }

    private sealed class QueueFrameSource(params CapturedFrame[] frames) : IFrameSource
    {
        private readonly Queue<CapturedFrame> _frames = new(frames);

        public CapturedFrame? TryGetFrame() => _frames.TryDequeue(out var f) ? f : null;

        public void Dispose()
        {
        }
    }

    private sealed class EndlessFrameSource : IFrameSource
    {
        private int _calls;

        public int Calls => Volatile.Read(ref _calls);

        public CapturedFrame? TryGetFrame() => Frame(Interlocked.Increment(ref _calls));

        public void Dispose()
        {
        }
    }

    private sealed class ThrowingFrameSource : IFrameSource
    {
        public CapturedFrame? TryGetFrame() => throw new TimeoutException();

        public void Dispose()
        {
        }
    }
}
