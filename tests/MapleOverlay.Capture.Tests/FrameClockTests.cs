using System.Diagnostics;
using MapleOverlay.TestSupport;

namespace MapleOverlay.Capture.Tests;

public class FrameClockTests
{
    private readonly FakeClock _clock = new();
    private TimeSpan _counter = TimeSpan.FromDays(3); // the performance counter starts elsewhere than the app's clock
    private readonly FrameClock _frames;

    public FrameClockTests()
    {
        _frames = new FrameClock(_clock, () => _counter);
        Pass(10_000);
    }

    [Fact]
    public void A_frame_is_stamped_with_when_it_was_captured_on_the_apps_clock()
    {
        var capturedAt = _counter;
        var expected = _clock.Now;
        Pass(20);

        Assert.Equal(expected, _frames.Stamp(capturedAt));
    }

    [Fact]
    public void A_capture_time_ahead_of_now_gives_now()
    {
        // Windows stamps a frame with when it is due on screen, a few ms after it hands it over.
        Assert.Equal(_clock.Now, _frames.Stamp(_counter + TimeSpan.FromMilliseconds(4)));
        Assert.Equal(TimeSpan.Zero, _frames.AgeOf(_counter + TimeSpan.FromMilliseconds(4)));
    }

    [Fact]
    public void Stamps_never_go_backwards()
    {
        var first = _frames.Stamp(_counter);
        Pass(5);

        Assert.Equal(first, _frames.Stamp(_counter - TimeSpan.FromMilliseconds(30)));

        Pass(5);
        Assert.Equal(_clock.Now, _frames.Stamp(_counter));
    }

    [Fact]
    public void A_very_old_capture_time_is_stamped_now_but_is_still_old()
    {
        // Still old for the reader, so a frame from before the game was minimized isn't taken for a fresh one.
        var capturedAt = _counter - TimeSpan.FromMinutes(1);

        Assert.Equal(_clock.Now, _frames.Stamp(capturedAt));
        Assert.Equal(TimeSpan.FromMinutes(1), _frames.AgeOf(capturedAt));
    }

    [Fact]
    public void The_performance_counter_is_the_stopwatchs_in_100_ns_units()
    {
        var before = Stopwatch.GetTimestamp();
        var now = FrameClock.PerformanceCounterNow();
        var after = Stopwatch.GetTimestamp();

        var tick = (double)TimeSpan.TicksPerSecond / Stopwatch.Frequency;
        Assert.InRange(now.Ticks, Math.Floor(before * tick) - 1, Math.Ceiling(after * tick) + 1);
    }

    private void Pass(double ms)
    {
        _clock.Advance(TimeSpan.FromMilliseconds(ms));
        _counter += TimeSpan.FromMilliseconds(ms);
    }
}
