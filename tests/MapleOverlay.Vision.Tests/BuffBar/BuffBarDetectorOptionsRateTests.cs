using MapleOverlay.Core.Detection;
using MapleOverlay.Vision.BuffBar;

namespace MapleOverlay.Vision.Tests.BuffBar;

public class BuffBarDetectorOptionsRateTests
{
    [Fact]
    public void Without_a_rate_or_at_15_the_counts_are_as_set()
    {
        foreach (var options in new[] { new BuffBarDetectorOptions { FramesToDisappear = 3, AbsentSearchEveryFrames = 6 },
                     new BuffBarDetectorOptions { FramesToDisappear = 3, AbsentSearchEveryFrames = 6, Rate = new ReadRate(15) } })
        {
            Assert.Equal(3, options.FramesToDisappearNow);
            Assert.Equal(6, options.AbsentSearchEveryFramesFor("x"));
        }
    }

    [Fact]
    public void The_search_gap_and_the_disappear_grace_follow_a_rate_changed_while_running()
    {
        var rate = new ReadRate(15);
        var options = new BuffBarDetectorOptions
        {
            FramesToDisappear = 3,
            AbsentSearchEveryFrames = 6,
            AbsentSearchEveryFramesById = new Dictionary<string, int> { ["fatal"] = 2 },
            Rate = rate,
        };

        rate.FramesPerSecond = 30;
        Assert.Equal(6, options.FramesToDisappearNow);
        Assert.Equal(12, options.AbsentSearchEveryFramesFor("other"));
        Assert.Equal(4, options.AbsentSearchEveryFramesFor("fatal"));

        rate.FramesPerSecond = 8;
        Assert.Equal(2, options.FramesToDisappearNow);
        Assert.Equal(3, options.AbsentSearchEveryFramesFor("other"));
        Assert.Equal(1, options.AbsentSearchEveryFramesFor("fatal"));
    }
}
