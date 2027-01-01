using System.Windows.Media.Animation;
using MapleOverlay.App.Alerts;
using MapleOverlay.Core.Alerts;
using MapleOverlay.TestSupport;

namespace MapleOverlay.App.Tests.Alerts;

public class ScreenBorderLookTests
{
    private static List<(TimeSpan At, double Value)> Frames(DoubleAnimationUsingKeyFrames a) =>
        a.KeyFrames.Cast<DoubleKeyFrame>().Select(k => (k.KeyTime.TimeSpan, k.Value)).ToList();

    [Fact]
    public void The_default_look_fades_in_holds_then_fades_out()
    {
        var frames = Frames(ScreenBorder.Animation(0.7, TimeSpan.FromSeconds(1)));

        Assert.Equal([0, 0.7, 0.7, 0], frames.Select(f => f.Value));
        Assert.Equal(TimeSpan.FromSeconds(1), frames[^1].At);
    }

    [Fact]
    public void A_held_glow_stays_at_full_strength_until_its_last_moments()
    {
        var frames = Frames(ScreenBorder.Animation(0.7, TimeSpan.FromSeconds(60), new ScreenGlowLook(Hold: true)));

        Assert.Equal(0.7, frames[^2].Value);
        Assert.True(frames[^2].At >= TimeSpan.FromSeconds(59));
        Assert.Equal(0, frames[^1].Value);
    }

    [Fact]
    public void A_pulse_breathes_between_the_peak_and_a_low_level()
    {
        var frames = Frames(ScreenBorder.Animation(1, TimeSpan.FromSeconds(60), new ScreenGlowLook(Motion: ScreenGlowMotion.Pulse, Hold: true)));

        var inside = frames.Where(f => f.At < TimeSpan.FromSeconds(50)).Skip(1).ToList();
        Assert.Contains(inside, f => f.Value == 1);
        Assert.Contains(inside, f => Math.Abs(f.Value - ScreenBorder.PulseLow) < 1e-9);
        Assert.Equal(frames.Select(f => f.At).Order(), frames.Select(f => f.At)); // frames in time order
    }

    [Theory]
    [InlineData(ScreenGlowPattern.CinemaBars, true)]
    [InlineData(ScreenGlowPattern.CornerBlooms, true)]
    [InlineData(ScreenGlowPattern.Rain, false)]
    public void Only_the_patterns_that_build_up_can_repeat_and_they_hold_by_default(ScreenGlowPattern pattern, bool canRepeat)
    {
        var choice = new ScreenGlowOptions { Pattern = pattern };
        Assert.False(ScreenGlowLimits.LookOf(choice).Repeat);

        choice.Repeat = true;
        Assert.Equal(canRepeat, ScreenGlowLimits.LookOf(choice).Repeat);
    }

    [Fact]
    public void Only_cinema_bars_carry_a_size_and_it_is_kept_in_range()
    {
        var choice = new ScreenGlowOptions { Pattern = ScreenGlowPattern.CinemaBars, BarPercent = 99 };
        Assert.Equal(ScreenGlowLimits.MaxBarPercent, ScreenGlowLimits.LookOf(choice).BarPercent);

        choice.Pattern = ScreenGlowPattern.Edges;
        Assert.Null(ScreenGlowLimits.LookOf(choice).BarPercent);
    }

    [Theory]
    [InlineData(ScreenGlowPattern.Edges, 4)]
    [InlineData(ScreenGlowPattern.Vignette, 1)]
    [InlineData(ScreenGlowPattern.Rain, 1)]
    public void Each_pattern_is_built(ScreenGlowPattern pattern, int pieces)
    {
        StaThread.Run(() => Assert.Equal(pieces, ScreenBorder.Build(new AlertColor(255, 0, 0), pattern).Children.Count));
    }

    [Fact]
    public void Without_a_fade_it_stays_at_strength_then_is_gone_at_once()
    {
        var length = TimeSpan.FromSeconds(2);
        var frames = Frames(ScreenBorder.Animation(0.8, length, new ScreenGlowLook(NoFade: true)));

        Assert.All(frames.Where(f => f.At > TimeSpan.FromMilliseconds(100) && f.At < length - TimeSpan.FromMilliseconds(1)), f => Assert.Equal(0.8, f.Value, 3));
        Assert.Equal(0, frames[^1].Value);
    }

    [Fact]
    public void Fade_is_on_by_default_in_a_look_and_a_skill()
    {
        Assert.False(new ScreenGlowLook().NoFade);
        Assert.True(new MapleOverlay.Features.SkillNotifier.WatchedSkill().BorderFade);
    }

    [Fact]
    public void A_swell_peaks_once_per_period_and_speed_changes_how_often()
    {
        var length = TimeSpan.FromMilliseconds(3200);
        int Peaks(double speed) => Frames(ScreenBorder.Animation(1, length, new ScreenGlowLook(Motion: ScreenGlowMotion.Swell, NoFade: true, Speed: speed)))
            .Count(f => f.Value >= 0.99 && f.At < length);

        Assert.Equal(2, Peaks(1));
        Assert.Equal(4, Peaks(2));
        Assert.Equal(1, Peaks(0.5));
    }

    [Fact]
    public void A_swell_rises_slowly_then_drops_fast()
    {
        Assert.True(ScreenBorder.SwellLevel(0.4) < 0.5);
        Assert.Equal(1, ScreenBorder.SwellLevel(ScreenBorder.SwellPeak), 6);
        Assert.True(ScreenBorder.SwellLevel(0.97) < ScreenBorder.SwellLevel(0.9));
        Assert.True(ScreenBorder.SwellLevel(0.99) < 0.25);
        Assert.Equal(ScreenBorder.SwellLevel(0.25), ScreenBorder.SwellLevel(1.25), 9);
    }

    [Fact]
    public void A_speed_that_is_not_set_means_normal_speed_and_is_kept_in_range()
    {
        Assert.Equal(1, ScreenBorder.MotionSpeed(default(ScreenGlowLook).Speed));
        Assert.Equal(1, ScreenBorder.MotionSpeed(new ScreenGlowLook().Speed));
        Assert.Equal(3, ScreenBorder.MotionSpeed(10));
        Assert.Equal(0.25, ScreenBorder.MotionSpeed(0.01));
    }

    [Fact]
    public void A_faster_pulse_breathes_more_often()
    {
        int Peaks(double speed) => Frames(ScreenBorder.Animation(1, TimeSpan.FromSeconds(4), new ScreenGlowLook(Motion: ScreenGlowMotion.Pulse, NoFade: true, Speed: speed)))
            .Count(f => f.Value >= 0.99);

        Assert.True(Peaks(2) > Peaks(1));
    }

    [Fact]
    public void A_wander_differs_with_its_seed_and_stays_between_its_limits()
    {
        var length = TimeSpan.FromSeconds(10);
        List<(TimeSpan At, double Value)> Run(int seed) => Frames(ScreenBorder.Animation(1, length,
            new ScreenGlowLook(Motion: ScreenGlowMotion.Wander, NoFade: true), new Random(seed)));

        var a = Run(1);
        Assert.Equal(a, Run(1));
        Assert.NotEqual(a.Select(f => f.Value), Run(2).Select(f => f.Value));
        Assert.All(a.Where(f => f.At > TimeSpan.Zero && f.At < length), f => Assert.InRange(f.Value, 0.1, 1));
    }

    [Fact]
    public void A_faster_wander_changes_more_quickly()
    {
        double Travel(double speed) => Frames(ScreenBorder.Animation(1, TimeSpan.FromSeconds(10),
            new ScreenGlowLook(Motion: ScreenGlowMotion.Wander, NoFade: true, Speed: speed), new Random(4)))
            .Zip(Frames(ScreenBorder.Animation(1, TimeSpan.FromSeconds(10),
            new ScreenGlowLook(Motion: ScreenGlowMotion.Wander, NoFade: true, Speed: speed), new Random(4))).Skip(1), (x, y) => Math.Abs(x.Value - y.Value)).Sum();

        Assert.True(Travel(2) > Travel(1));
    }

    [Fact]
    public void A_ramp_gets_stronger_until_the_end_of_its_hold()
    {
        var frames = Frames(ScreenBorder.Animation(1, TimeSpan.FromSeconds(10), new ScreenGlowLook(Motion: ScreenGlowMotion.Ramp, Hold: true)));
        var rising = frames.Where(f => f.At > TimeSpan.Zero && f.At < TimeSpan.FromSeconds(10)).Select(f => f.Value).ToList();

        Assert.Equal(rising.Order(), rising);
        Assert.True(rising[0] < 0.3 && rising[^1] > 0.9);
    }

    [Fact]
    public void A_ramp_reaches_full_strength_in_the_time_chosen_and_then_holds()
    {
        var frames = Frames(ScreenBorder.Animation(
            1, TimeSpan.FromSeconds(20), new ScreenGlowLook(Motion: ScreenGlowMotion.Ramp, Hold: true, RampMilliseconds: 3000)));

        var full = frames.First(f => f.Value >= 0.99).At;
        Assert.InRange(full.TotalSeconds, 3, 3.5);
        Assert.All(frames.Where(f => f.At >= full && f.At < TimeSpan.FromSeconds(19)), f => Assert.True(f.Value >= 0.99));
    }

    [Fact]
    public void A_ramp_down_starts_at_full_strength_drops_in_the_time_chosen_and_then_holds_faint()
    {
        var frames = Frames(ScreenBorder.Animation(
            1, TimeSpan.FromSeconds(20), new ScreenGlowLook(Motion: ScreenGlowMotion.RampDown, Hold: true, RampMilliseconds: 3000)));
        var held = frames.Where(f => f.At > TimeSpan.Zero && f.At < TimeSpan.FromSeconds(19)).ToList();

        Assert.Equal(held.Select(f => f.Value).OrderDescending(), held.Select(f => f.Value));
        Assert.True(held[0].Value >= 0.99);
        var faint = held.First(f => f.Value <= ScreenBorder.RampLow + 0.001).At;
        Assert.InRange(faint.TotalSeconds, 3, 3.5);
        Assert.Equal(0, frames[^1].Value);
    }

    [Fact]
    public void A_heartbeat_beats_twice_per_period_then_rests()
    {
        var frames = Frames(ScreenBorder.Animation(1, TimeSpan.FromSeconds(1.3), new ScreenGlowLook(Motion: ScreenGlowMotion.Heartbeat, Hold: true)));

        var peaks = frames.Where(f => f.Value >= 0.79).Select(f => f.At).ToList();
        Assert.Equal(2, peaks.Count);
        Assert.True(peaks[0] < peaks[1]);
        Assert.True(frames.Where(f => f.At > TimeSpan.FromMilliseconds(700) && f.At < TimeSpan.FromSeconds(1.25)).All(f => f.Value <= 0.2));
    }

    [Theory]
    [InlineData(ScreenGlowMotion.Pulse)]
    [InlineData(ScreenGlowMotion.Heartbeat)]
    [InlineData(ScreenGlowMotion.Swell)]
    public void A_motion_played_once_dips_at_the_start_then_holds_at_full_strength(ScreenGlowMotion motion)
    {
        var frames = Frames(ScreenBorder.Animation(1, TimeSpan.FromSeconds(10), new ScreenGlowLook(Motion: motion, FadeMilliseconds: 500, Cycles: 1, After: ScreenGlowAfter.Steady)));

        Assert.Equal(frames.Select(f => f.At).Order(), frames.Select(f => f.At));
        Assert.Contains(frames, f => f.At > TimeSpan.Zero && f.At < TimeSpan.FromSeconds(2) && f.Value < 0.3);
        var later = frames.Where(f => f.At >= TimeSpan.FromSeconds(2) && f.At <= TimeSpan.FromSeconds(9.5)).ToList();
        Assert.NotEmpty(later);
        Assert.All(later, f => Assert.Equal(1, f.Value, 6));
        Assert.Equal(1, frames.Last(f => f.At < TimeSpan.FromSeconds(2)).Value, 6);
        Assert.Equal((TimeSpan.FromSeconds(10), 0), frames[^1]);
    }

    [Fact]
    public void A_heartbeat_played_once_beats_twice_then_ramps_down_in_the_time_chosen()
    {
        var frames = Frames(ScreenBorder.Animation(
            1, TimeSpan.FromSeconds(10), new ScreenGlowLook(Motion: ScreenGlowMotion.Heartbeat, FadeMilliseconds: 500, RampMilliseconds: 3000, Cycles: 1, After: ScreenGlowAfter.RampDown)));

        var settled = frames.Last(f => f.Value >= 0.99).At;
        Assert.InRange(settled.TotalSeconds, 0.6, 1.3);
        Assert.Equal(2, frames.Count(f => f.At < settled && f.Value >= 0.79));
        var faint = frames.First(f => f.At > settled);
        Assert.Equal(settled + TimeSpan.FromSeconds(3), faint.At);
        Assert.Equal(ScreenBorder.RampLow, faint.Value, 6);
        Assert.Equal(ScreenBorder.RampLow, frames.Single(f => f.At == TimeSpan.FromSeconds(9.5)).Value, 6);
    }

    [Theory]
    [InlineData(ScreenGlowMotion.Pulse, 1)]
    [InlineData(ScreenGlowMotion.Heartbeat, 2)]
    [InlineData(ScreenGlowMotion.Swell, 1)]
    public void A_motion_plays_as_many_times_as_asked_before_it_settles(ScreenGlowMotion motion, int peaksPerCycle)
    {
        var frames = Frames(ScreenBorder.Animation(1, TimeSpan.FromSeconds(20), new ScreenGlowLook(Motion: motion, FadeMilliseconds: 500, Cycles: 3)));

        Assert.Equal(frames.Select(f => f.At).Order(), frames.Select(f => f.At));
        var peaks = Enumerable.Range(1, frames.Count - 2).Count(i => frames[i].Value >= 0.79 && frames[i].Value > frames[i - 1].Value && frames[i].Value > frames[i + 1].Value);
        Assert.Equal(3 * peaksPerCycle, peaks);
        Assert.Equal(1, frames.Single(f => f.At == TimeSpan.FromSeconds(19.5)).Value, 6);
    }

    [Theory]
    [InlineData(ScreenGlowMotion.Pulse, 0)]
    [InlineData(ScreenGlowMotion.Heartbeat, 500)]
    [InlineData(ScreenGlowMotion.Swell, 0)]
    public void A_glow_too_short_for_the_whole_cycle_still_ends_on_time(ScreenGlowMotion motion, int fade)
    {
        foreach (var after in new[] { ScreenGlowAfter.Steady, ScreenGlowAfter.RampDown })
        {
            var length = TimeSpan.FromMilliseconds(200);
            var frames = Frames(ScreenBorder.Animation(1, length, new ScreenGlowLook(Motion: motion, FadeMilliseconds: fade, NoFade: fade == 0, RampMilliseconds: 3000, Speed: 0.25, Cycles: 2, After: after)));

            Assert.Equal(frames.Select(f => f.At).Order(), frames.Select(f => f.At));
            Assert.All(frames, f => Assert.InRange(f.Value, 0, 1));
            Assert.Equal((length, 0), frames[^1]);
        }
    }

    [Fact]
    public void Rain_and_the_sweep_lay_themselves_out_once_the_size_is_known()
    {
        StaThread.Run(() =>
        {
            var rain = ScreenBorder.Build(new AlertColor(255, 0, 0), ScreenGlowPattern.Rain);
            var canvas = rain.Children.OfType<System.Windows.Controls.Canvas>().Single();
            Assert.Empty(canvas.Children);

            rain.Measure(new System.Windows.Size(800, 600));
            rain.Arrange(new System.Windows.Rect(0, 0, 800, 600));
            rain.UpdateLayout();

            Assert.NotEmpty(canvas.Children);
        });
    }
}
