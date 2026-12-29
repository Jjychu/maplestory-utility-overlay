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

            var layer = new ScreenGlowOptions { Milliseconds = 3000 };
            timeline.Show(layer, ScreenGlowTimeline.Axis.Of([layer, null, null], hasLead: false), hasLead: false);
            timeline.Play(0);
            Assert.True(timeline.HasAnimatedProperties);
        });
    }

    [Fact]
    public void A_lane_spans_the_earliest_start_and_the_longest_stay()
    {
        ScreenGlowOptions[] layers = [new() { LeadSeconds = 3, Milliseconds = 1000 }, new() { LeadSeconds = 1, Milliseconds = 4000 }];
        Assert.Equal(new ScreenGlowTimeline.Axis(3, 4), ScreenGlowTimeline.Axis.Of(layers, hasLead: true));
        Assert.Equal(new ScreenGlowTimeline.Axis(0, 4), ScreenGlowTimeline.Axis.Of(layers, hasLead: false));
    }
}
