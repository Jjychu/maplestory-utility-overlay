using MapleOverlay.Core.Alerts;

namespace MapleOverlay.Core.Tests.Alerts;

public class ScreenGlowOptionsTests
{
    [Fact]
    public void The_start_early_time_stops_at_30()
    {
        var glow = new ScreenGlowOptions { LeadSeconds = 40 };

        Assert.Equal(30, glow.LeadSeconds);
    }

    [Fact]
    public void The_pattern_list_has_every_pattern_once() =>
        Assert.Equal(Enum.GetValues<ScreenGlowPattern>(), ScreenGlowNames.Patterns.Order());

    [Fact]
    public void It_starts_at_the_shared_defaults()
    {
        var glow = new ScreenGlowOptions();

        Assert.Equal((ScreenGlowPattern.Edges, ScreenGlowMotion.Steady), (glow.Pattern, glow.Motion));
        Assert.Equal((ScreenGlowLimits.DefaultIntensity, ScreenGlowLimits.DefaultMilliseconds, ScreenGlowLimits.DefaultFadeMilliseconds), (glow.Intensity, glow.Milliseconds, glow.FadeMilliseconds));
        Assert.Equal((100, 3000), (glow.MotionSpeed, glow.RampMilliseconds));
    }

    [Fact]
    public void Values_are_clamped_to_their_ranges()
    {
        var glow = new ScreenGlowOptions
        {
            Intensity = 5, Milliseconds = 1, FadeMilliseconds = 99999, MotionSpeed = 1, RampMilliseconds = 999999,
            Pattern = (ScreenGlowPattern)99, Motion = (ScreenGlowMotion)99, GlowColor = "nope",
        };

        Assert.Equal(1, glow.Intensity);
        Assert.Equal(ScreenGlowLimits.MinMilliseconds, glow.Milliseconds);
        Assert.Equal(ScreenGlowLimits.MaxFadeMilliseconds, glow.FadeMilliseconds);
        Assert.Equal(ScreenGlowLimits.MinMotionSpeed, glow.MotionSpeed);
        Assert.Equal(ScreenGlowLimits.MaxRampMilliseconds, glow.RampMilliseconds);
        Assert.Equal((ScreenGlowPattern.Edges, ScreenGlowMotion.Steady), (glow.Pattern, glow.Motion));
        Assert.Equal(AlertColor.DefaultGlow.ToHex(), glow.GlowColor);
    }

    [Fact]
    public void Only_a_motion_with_cycles_has_them_counted_and_ramping_down_after_them_takes_the_ramp_time()
    {
        var glow = new ScreenGlowOptions { Motion = ScreenGlowMotion.Heartbeat, RampMilliseconds = 2000, Cycles = 2, After = ScreenGlowAfter.RampDown };
        var look = ScreenGlowLimits.LookOf(glow);
        Assert.Equal((2, ScreenGlowAfter.RampDown, 2000), (look.Cycles, look.After, look.RampMilliseconds));

        glow.After = ScreenGlowAfter.Steady;
        Assert.Null(ScreenGlowLimits.LookOf(glow).RampMilliseconds);

        (glow.Cycles, glow.After) = (0, ScreenGlowAfter.RampDown); // keeps repeating, so nothing follows
        Assert.Null(ScreenGlowLimits.LookOf(glow).RampMilliseconds);

        glow.Cycles = 999;
        Assert.Equal(ScreenGlowLimits.MaxCycles, glow.Cycles);
        (glow.Motion, glow.After) = (ScreenGlowMotion.Wander, ScreenGlowAfter.RampDown);
        look = ScreenGlowLimits.LookOf(glow);
        Assert.Equal(0, look.Cycles);
        Assert.Null(look.RampMilliseconds);
    }

    [Fact]
    public void The_look_carries_the_motion_speed_fade_and_ramp_only_for_ramp_up()
    {
        var glow = new ScreenGlowOptions { Pattern = ScreenGlowPattern.Aurora, Motion = ScreenGlowMotion.Pulse, FadeMilliseconds = 0, MotionSpeed = 150, RampMilliseconds = 2000 };

        var look = ScreenGlowLimits.LookOf(glow);
        Assert.Equal((ScreenGlowPattern.Aurora, ScreenGlowMotion.Pulse, true, 1.5), (look.Pattern, look.Motion, look.NoFade, look.Speed));
        Assert.Null(look.RampMilliseconds);

        glow.Motion = ScreenGlowMotion.Ramp;
        Assert.Equal(2000, ScreenGlowLimits.LookOf(glow).RampMilliseconds);

        glow.Motion = ScreenGlowMotion.RampDown;
        Assert.Equal(2000, ScreenGlowLimits.LookOf(glow).RampMilliseconds);
    }

    [Fact]
    public void Copy_and_same_as_follow_every_option()
    {
        var a = new ScreenGlowOptions { GlowColor = "#112233", Pattern = ScreenGlowPattern.Rain, Motion = ScreenGlowMotion.Wander, Intensity = 0.4, Milliseconds = 4000, FadeMilliseconds = 100, MotionSpeed = 200, RampMilliseconds = 1000 };
        var b = new ScreenGlowOptions();
        Assert.False(b.SameAs(a));

        b.CopyFrom(a);

        Assert.True(b.SameAs(a));
        Assert.Equal("#112233", b.GlowColor);
    }

    [Fact]
    public void Every_pattern_and_motion_has_a_name()
    {
        Assert.All(Enum.GetValues<ScreenGlowPattern>(), p => Assert.False(string.IsNullOrWhiteSpace(ScreenGlowNames.Pattern(p))));
        Assert.All(ScreenGlowNames.Motions, m => Assert.False(string.IsNullOrWhiteSpace(ScreenGlowNames.Motion(m))));
        Assert.Equal(Enum.GetValues<ScreenGlowPattern>().Length, Enum.GetValues<ScreenGlowPattern>().Select(ScreenGlowNames.Pattern).Distinct().Count());
    }
}
