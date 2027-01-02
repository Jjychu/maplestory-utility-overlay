using System.Diagnostics;
using MapleOverlay.Core.Detection;
using MapleOverlay.TestSupport;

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
        // A wide gap between the fast frame (no work) and the limit, so a busy machine can't push the fast one over.
        service.SlowFrameMilliseconds = 100;
        var slow = new List<SlowFrame>();
        service.SlowFrameDetected += (_, f) => slow.Add(f);
        var delay = 0;
        service.FrameCaptured += (_, _) =>
        {
            if (delay > 0)
            {
                Thread.Sleep(delay);
            }
        };

        service.CaptureOnce();
        delay = 150;
        service.CaptureOnce();

        var one = Assert.Single(slow);
        Assert.Equal(TimeSpan.FromSeconds(2), one.Timestamp);
        Assert.InRange(one.Deliver.TotalMilliseconds, 145, 5000);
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
        Assert.True(enough.Wait(HangLimit));
        service.Stop();

        Assert.False(service.IsRunning);
        Assert.NotNull(captureThreadId);
        Assert.NotEqual(Environment.CurrentManagedThreadId, captureThreadId);
        Assert.True(wasBackground);
        var afterStop = source.Calls;
        Thread.Sleep(100);
        Assert.Equal(afterStop, source.Calls);
    }

    // In the next two, sleeping moves the clock on by exactly that long, so a busy machine can't change when a frame is
    // due. Waiting for the capture thread only guards against a hang: it runs below normal priority and can be starved.

    [Fact]
    public void Frame_rate_limits_how_often_the_source_is_asked()
    {
        var clock = new FakeClock();
        var source = new EndlessFrameSource(() => clock.Now);
        using var enough = new ManualResetEventSlim();
        using var service = new CaptureService(source, 10, () => clock.Now, (wake, time) =>
        {
            if (source.Calls < 4)
            {
                clock.Advance(time);
                return;
            }
            enough.Set();
            wake.WaitOne(); // until Stop
        });

        service.Start();
        Assert.True(enough.Wait(HangLimit), $"only {source.Calls} frames");
        service.Stop();

        Assert.Equal([0, 100, 200, 300], source.Times.Select(t => t.TotalMilliseconds));
    }

    [Fact]
    public void Raising_the_frame_rate_while_running_takes_effect()
    {
        var clock = new FakeClock();
        var source = new EndlessFrameSource(() => clock.Now);
        using var asleep = new ManualResetEventSlim();
        using var enough = new ManualResetEventSlim();
        var sleeps = new List<TimeSpan>(); // only used on the capture thread until it has stopped
        using var service = new CaptureService(source, CaptureOptions.MinFramesPerSecond, () => clock.Now, (wake, time) =>
        {
            sleeps.Add(time);
            if (sleeps.Count == 1)
            {
                asleep.Set();
                wake.WaitOne(); // the new rate has to end this sleep: no time passes in it
                return;
            }
            if (source.Calls < 4)
            {
                clock.Advance(time);
                return;
            }
            enough.Set();
            wake.WaitOne(); // until Stop
        });

        service.Start();
        Assert.True(asleep.Wait(HangLimit), "no first frame");
        service.FramesPerSecond = CaptureOptions.MaxFramesPerSecond;
        Assert.True(enough.Wait(HangLimit), $"only {source.Calls} frames after raising the rate");
        service.Stop();

        Assert.Equal(TimeSpan.FromSeconds(1 / CaptureOptions.MinFramesPerSecond), sleeps[0]);
        // It applies to the frame already being waited for, and to those after it.
        var interval = TimeSpan.FromSeconds(1 / CaptureOptions.MaxFramesPerSecond);
        Assert.Equal([TimeSpan.Zero, interval, 2 * interval, 3 * interval], source.Times);
    }

    /// <summary>How long to wait for something that always comes, however busy the machine is.</summary>
    private static readonly TimeSpan HangLimit = TimeSpan.FromMinutes(1);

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

    [Fact]
    public void Time_asleep_until_a_fresh_frame_counts_as_neither_grab_nor_slow()
    {
        using var service = new CaptureService(new PacedSource { Wait = TimeSpan.FromMilliseconds(60) });
        var slow = 0;
        service.SlowFrameDetected += (_, _) => slow++;

        Assert.True(service.CaptureOnce());

        Assert.InRange(service.AverageGrabMilliseconds, 0, 40);
        Assert.Equal(0, slow);
    }

    [Fact]
    public void The_source_is_told_when_frames_take_longer_than_the_asked_rate()
    {
        var source = new PacedSource();
        using var service = new CaptureService(source, framesPerSecond: 60);
        service.FrameCaptured += (_, _) => Thread.Sleep(40);

        service.Start();
        Assert.True(WaitUntil(() => source.Calls >= 4, HangLimit));
        service.Stop();

        Assert.Equal([false, true, true, true], source.Behind.Take(4)); // the first frame is never late
    }

    [Fact]
    public void The_source_is_not_told_to_hurry_while_frames_are_on_time()
    {
        var source = new PacedSource();
        var clock = new FakeClock();
        using var enough = new ManualResetEventSlim();
        // Sleeping moves the clock on by exactly that long, so a busy machine can't make a frame late. After the
        // third frame the capture thread sleeps until Stop wakes it.
        using var service = new CaptureService(source, 2, () => clock.Now, (wake, time) =>
        {
            if (source.Calls < 3)
            {
                clock.Advance(time);
                return;
            }
            enough.Set();
            wake.WaitOne();
        });

        service.Start();
        // Only guards against a hang: the capture thread runs below normal priority and can be starved for a while.
        Assert.True(enough.Wait(HangLimit), $"only {source.Calls} frames");
        service.Stop();

        Assert.Equal([false, false, false], source.Behind);
        Assert.Equal(TimeSpan.FromSeconds(1), clock.Now); // two sleeps of one frame interval each
    }

    /// <summary>Has a frame every time, after sleeping <see cref="Wait"/>.</summary>
    private sealed class PacedSource : IPacedFrameSource
    {
        private readonly System.Collections.Concurrent.ConcurrentQueue<bool> _behind = new();

        public TimeSpan Wait { get; init; }

        public int Calls => _behind.Count;

        public IEnumerable<bool> Behind => _behind;

        public CapturedFrame? TryGetFrame() => TryGetFrame(behind: false, out _);

        public CapturedFrame? TryGetFrame(bool behind, out TimeSpan waited)
        {
            _behind.Enqueue(behind);
            var start = Stopwatch.GetTimestamp();
            Thread.Sleep(Wait);
            waited = Stopwatch.GetElapsedTime(start);
            return Frame(1);
        }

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

    /// <param name="now">What <see cref="Times"/> go by; they stay zero without it.</param>
    private sealed class EndlessFrameSource(Func<TimeSpan>? now = null) : IFrameSource
    {
        private readonly System.Collections.Concurrent.ConcurrentQueue<TimeSpan> _times = new();

        public int Calls => _times.Count;

        /// <summary>When each frame was asked for.</summary>
        public IEnumerable<TimeSpan> Times => _times;

        public CapturedFrame? TryGetFrame()
        {
            _times.Enqueue(now?.Invoke() ?? TimeSpan.Zero);
            return Frame(1);
        }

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
