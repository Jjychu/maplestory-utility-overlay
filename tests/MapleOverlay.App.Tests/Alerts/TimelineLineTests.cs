using MapleOverlay.App.Alerts;
using MapleOverlay.Core.Alerts;

namespace MapleOverlay.App.Tests.Alerts;

public class TimelineLineTests
{
    [Fact]
    public void A_shown_layer_runs_the_line_and_an_empty_timeline_does_not()
    {
        StaThread.Run(() =>
        {
            var timeline = new ScreenGlowTimeline();
            timeline.Play(0);
            Assert.False(timeline.HasAnimatedProperties);

            timeline.Show([new ScreenGlowOptions { Milliseconds = 3000 }, null, null], hasLead: false);
            timeline.Play(0);
            Assert.True(timeline.HasAnimatedProperties);
        });
    }
}
