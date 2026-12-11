using MapleOverlay.TestSupport;

namespace MapleOverlay.Core.Tests;

public class ClockTests
{
    [Fact]
    public void System_clock_is_monotonic()
    {
        var clock = new SystemClock();
        var first = clock.Now;
        var second = clock.Now;

        Assert.True(first >= TimeSpan.Zero);
        Assert.True(second >= first);
    }

    [Fact]
    public void Fake_clock_moves_only_when_advanced()
    {
        var clock = new FakeClock();
        var utcStart = clock.UtcNow;

        Assert.Equal(TimeSpan.Zero, clock.Now);

        clock.AdvanceSeconds(30);

        Assert.Equal(TimeSpan.FromSeconds(30), clock.Now);
        Assert.Equal(utcStart.AddSeconds(30), clock.UtcNow);
    }

    [Fact]
    public void Fake_clock_cannot_go_backwards()
    {
        var clock = new FakeClock(TimeSpan.FromSeconds(5));

        Assert.Throws<ArgumentOutOfRangeException>(() => clock.Advance(TimeSpan.FromSeconds(-1)));
        Assert.Equal(TimeSpan.FromSeconds(5), clock.Now);
    }
}
