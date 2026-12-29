using System.Windows;
using MapleOverlay.App.Alerts;
using MapleOverlay.Core.Alerts;
using Handle = MapleOverlay.App.Alerts.ScreenGlowTimeline.Handle;

namespace MapleOverlay.App.Tests.Alerts;

public class ScreenGlowTimelineTests
{
    private const double Width = 600;

    private static ScreenGlowOptions Layer(ScreenGlowMotion motion = ScreenGlowMotion.Steady) => new()
    {
        Pattern = ScreenGlowPattern.Rain, Motion = motion, Intensity = 0.5, Milliseconds = 4000,
        FadeInMilliseconds = 500, FadeMilliseconds = 1000, RampMilliseconds = 1500, LeadSeconds = 2,
    };

    private static ScreenGlowTimeline Shown(ScreenGlowOptions layer, bool hasLead = false)
    {
        var timeline = new ScreenGlowTimeline();
        timeline.Show([layer, null, null], hasLead);
        timeline.Measure(new Size(Width, double.PositiveInfinity));
        timeline.Arrange(new Rect(0, 0, Width, timeline.DesiredSize.Height));
        return timeline;
    }

    // Takes hold of a handle and moves it by so many seconds and so much strength.
    private static void Drag(ScreenGlowTimeline timeline, Handle handle, double seconds, double down = 0, bool release = true)
    {
        var from = timeline.PlaceOf(0, handle)!.Value;
        Assert.Equal((0, handle), timeline.HitTest(from));
        Assert.True(timeline.Press(from));
        timeline.DragTo(from + new Vector(timeline.XOf(seconds) - timeline.XOf(0), down));
        if (release)
        {
            timeline.Release();
        }
    }

    [Fact]
    public void Dragging_each_part_changes_its_own_setting()
    {
        StaThread.Run(() =>
        {
            var layer = Layer();
            var timeline = Shown(layer, hasLead: true);
            Drag(timeline, Handle.End, 1);
            Assert.Equal(5000, layer.Milliseconds);
            Drag(timeline, Handle.Start, -1);
            Assert.Equal(3, layer.LeadSeconds);
            Drag(timeline, Handle.FadeIn, 0.5);
            Assert.Equal(1000, layer.FadeInMilliseconds);
            Drag(timeline, Handle.FadeOut, -1);
            Assert.Equal(2000, layer.FadeMilliseconds);
            Drag(timeline, Handle.Strength, 0, down: -10);
            Assert.Equal(0.75, layer.Intensity, 3);
            Assert.Equal((5000, 3, 1000, 2000), (layer.Milliseconds, layer.LeadSeconds, layer.FadeInMilliseconds, layer.FadeMilliseconds));
        });
    }

    [Theory]
    [InlineData(ScreenGlowMotion.Ramp)]
    [InlineData(ScreenGlowMotion.RampDown)]
    public void The_ramp_diamond_sets_the_ramp_time(ScreenGlowMotion motion)
    {
        StaThread.Run(() =>
        {
            var layer = Layer(motion);
            Drag(Shown(layer), Handle.Ramp, 0.5);
            Assert.Equal(2000, layer.RampMilliseconds);
        });
    }

    [Theory]
    [InlineData(ScreenGlowMotion.Pulse)]
    [InlineData(ScreenGlowMotion.Heartbeat)]
    [InlineData(ScreenGlowMotion.Swell)]
    [InlineData(ScreenGlowMotion.Wander)]
    public void Pushing_a_cycle_together_makes_it_faster(ScreenGlowMotion motion)
    {
        StaThread.Run(() =>
        {
            var layer = Layer(motion);
            layer.Milliseconds = 6000;
            var timeline = Shown(layer);
            Drag(timeline, Handle.Cycle, -0.3);
            var faster = layer.MotionSpeed;
            Assert.True(faster > 100);
            Drag(timeline, Handle.Cycle, 1);
            Assert.True(layer.MotionSpeed < faster);
        });
    }

    [Fact]
    public void Stretching_the_marks_to_twice_as_far_halves_the_pattern_speed()
    {
        StaThread.Run(() =>
        {
            var layer = Layer();
            Drag(Shown(layer), Handle.Pace, 2);
            Assert.Equal(50, layer.PatternSpeed);
        });
    }

    [Fact]
    public void Nothing_is_written_before_the_button_is_let_go_and_a_plain_click_changes_nothing()
    {
        StaThread.Run(() =>
        {
            var layer = Layer();
            var before = layer.Signature();
            var timeline = Shown(layer);
            Drag(timeline, Handle.End, 1, release: false);
            Assert.Equal(before, layer.Signature());
            timeline.Release();
            Assert.Equal(5000, layer.Milliseconds);

            before = layer.Signature();
            foreach (var handle in new[] { Handle.End, Handle.FadeIn, Handle.FadeOut, Handle.Strength, Handle.Pace })
            {
                Drag(timeline, handle, 0);
            }
            Assert.Equal(before, layer.Signature());
        });
    }

    [Fact]
    public void A_drag_ends_when_its_layer_goes()
    {
        StaThread.Run(() =>
        {
            var layer = Layer();
            var timeline = Shown(layer);
            Drag(timeline, Handle.End, 1, release: false);
            timeline.Show([null, null, null], hasLead: false);
            timeline.Release();
            Assert.Equal(4000, layer.Milliseconds);
        });
    }

    [Fact]
    public void The_loop_mark_switches_looping()
    {
        StaThread.Run(() =>
        {
            var layer = Layer();
            layer.Pattern = ScreenGlowPattern.CinemaBars;
            Drag(Shown(layer), Handle.Loop, 0);
            Assert.True(layer.Repeat);
        });
    }

    [Fact]
    public void There_is_always_room_to_make_a_layer_longer()
    {
        StaThread.Run(() =>
        {
            var layer = Layer();
            foreach (var length in new[] { 200, 2000, 9000, 20000 })
            {
                layer.Milliseconds = length;
                Assert.True(Shown(layer).Axis.After > length / 1000.0);
            }
        });
    }

    [Fact]
    public void The_curve_rises_through_a_fade_in_and_falls_again()
    {
        StaThread.Run(() =>
        {
            var curve = ScreenGlowTimeline.Curve(Layer(), 0);
            Assert.Equal([(0, 0), (0.5, 0.5), (3, 0.5), (4, 0)], curve);
        });
    }

    [Fact]
    public void The_small_screen_switches_sides_and_sets_the_size()
    {
        StaThread.Run(() =>
        {
            var layer = new ScreenGlowOptions { Pattern = ScreenGlowPattern.Edges };
            var screen = new ScreenGlowPlacement();
            screen.Show(layer);
            screen.Press(new Point(80, 3));
            screen.Release();
            Assert.Equal((int)(ScreenSides.All & ~ScreenSides.Top), layer.Sides);

            screen.Press(new Point(3, 45));
            screen.DragTo(new Point(15, 45));
            Assert.Equal(100, layer.SizePercent);
            screen.Release();
            Assert.Equal(200, layer.SizePercent);
            Assert.Equal((int)(ScreenSides.All & ~ScreenSides.Top), layer.Sides);

            layer.Sides = (int)ScreenSides.Left;
            screen.Press(new Point(3, 45));
            screen.Release();
            Assert.Equal((int)ScreenSides.Left, layer.Sides);
        });
    }

    [Fact]
    public void The_small_screen_switches_corners_and_sets_the_bars()
    {
        StaThread.Run(() =>
        {
            var layer = new ScreenGlowOptions { Pattern = ScreenGlowPattern.CornerBlooms };
            var screen = new ScreenGlowPlacement();
            screen.Show(layer);
            screen.Press(new Point(150, 80));
            screen.Release();
            Assert.Equal((int)(ScreenCorners.All & ~ScreenCorners.BottomRight), layer.Corners);

            layer.Pattern = ScreenGlowPattern.CinemaBars;
            screen.Press(new Point(80, 85));
            screen.DragTo(new Point(80, 76));
            screen.Release();
            Assert.Equal(ScreenGlowLimits.DefaultBarPercent + 10, layer.BarPercent);
        });
    }
}
