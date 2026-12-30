using MapleOverlay.Capture.Video;

namespace MapleOverlay.Capture.Tests.Video;

public class FramePaceTests
{
    [Theory]
    [InlineData(60, 150)]
    [InlineData(30, 150)]
    [InlineData(59.94, 150)]
    [InlineData(24, 150)]
    [InlineData(10, 100)] // fewer than asked for: all of them
    public void Takes_as_many_a_second_as_asked_for(double fps, int expected)
    {
        var pace = new FramePace(15);

        var taken = Enumerable.Range(0, (int)(fps * 10)).Count(i => pace.Takes(TimeSpan.FromSeconds(Math.Round(i / fps, 3))));

        Assert.InRange(taken, expected - 3, expected + 3);
    }

    [Fact]
    public void Goes_on_after_a_jump_either_way()
    {
        var pace = new FramePace(15);
        Assert.True(pace.Takes(TimeSpan.FromSeconds(50)));
        Assert.True(pace.Takes(TimeSpan.FromSeconds(5)));
        Assert.True(pace.Takes(TimeSpan.FromSeconds(90)));
        Assert.False(pace.Takes(TimeSpan.FromSeconds(90.01)));
    }
}
