using MapleOverlay.Core.Detection;

namespace MapleOverlay.Core.Tests.Detection;

public class ReadRateTests
{
    [Fact]
    public void The_default_is_15_and_counts_are_unchanged_at_it()
    {
        var rate = new ReadRate();

        Assert.Equal(15, rate.FramesPerSecond);
        for (var n = 1; n <= 30; n++)
        {
            Assert.Equal(n, rate.Frames(n));
            Assert.Equal(n, ReadRate.Scale(null, n));
        }
    }

    [Theory]
    [InlineData(8, 6, 3)]
    [InlineData(8, 5, 3)]
    [InlineData(8, 2, 1)]
    [InlineData(8, 1, 1)]   // never below one frame
    [InlineData(30, 6, 12)]
    [InlineData(30, 5, 10)]
    [InlineData(30, 3, 6)]
    [InlineData(22, 6, 9)]
    public void Counts_span_the_same_time_at_another_rate(double fps, int framesAt15, int expected) =>
        Assert.Equal(expected, new ReadRate(fps).Frames(framesAt15));

    [Fact]
    public void The_rate_can_change_while_in_use_and_stays_in_range()
    {
        var rate = new ReadRate();
        rate.FramesPerSecond = 30;
        Assert.Equal(12, rate.Frames(6));

        rate.FramesPerSecond = 100;
        Assert.Equal(ReadRate.Max, rate.FramesPerSecond);
        rate.FramesPerSecond = 0.2;
        Assert.Equal(ReadRate.MinEffective, rate.FramesPerSecond);
        rate.FramesPerSecond = double.NaN;
        Assert.Equal(ReadRate.Default, rate.FramesPerSecond);
    }

    [Theory]
    [InlineData(8, 8)]
    [InlineData(15, 15)]
    [InlineData(30, 30)]
    [InlineData(22.4, 22)]
    [InlineData(7, 15)]
    [InlineData(31, 15)]
    [InlineData(0, 15)]
    [InlineData(-5, 15)]
    [InlineData(double.NaN, 15)]
    [InlineData(double.PositiveInfinity, 15)]
    public void A_saved_value_outside_the_range_means_the_default(double saved, double expected) =>
        Assert.Equal(expected, ReadRate.Valid(saved));

    [Fact]
    public void A_missing_saved_value_means_the_default() => Assert.Equal(ReadRate.Default, ReadRate.Valid(null));
}
