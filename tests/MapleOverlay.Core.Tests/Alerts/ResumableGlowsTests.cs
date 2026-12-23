using MapleOverlay.Core;
using MapleOverlay.Core.Alerts;
using MapleOverlay.TestSupport;

namespace MapleOverlay.Core.Tests.Alerts;

public class ResumableGlowsTests
{
    private static readonly ClientRect Cell = new(10, 20, 32, 32);
    private static readonly AlertColor Gold = AlertColor.DefaultGlow;

    private readonly FakeAlertServices _alerts = new();
    private readonly ResumableGlows _glows;

    public ResumableGlowsTests() =>
        _glows = new ResumableGlows(() => _alerts.Flash, () => TimeSpan.FromSeconds(2));

    private static TimeSpan S(double seconds) => TimeSpan.FromSeconds(seconds);

    [Fact]
    public void A_glow_without_a_length_or_tuning_lasts_the_default_and_one_with_tuning_its_own()
    {
        _glows.Flash(S(0), Cell, Gold, null, "a");
        _glows.Flash(S(0), Cell, Gold, null, "b", tuning: new GlowTuning(5000, 1, 50));

        _glows.Pause(S(1));
        _glows.Resume(S(10));

        Assert.Equal([null, null, S(1), S(4)], _alerts.GlowLengths);
    }

    [Fact]
    public void Layered_glows_come_back_layered_in_the_same_order()
    {
        _glows.Flash(S(0), Cell, Gold, null, "a", S(10));
        _glows.Flash(S(1), Cell, Gold, null, "a", S(4), join: ResumableGlows.Join.Layer);

        _glows.Pause(S(2));
        _glows.Resume(S(20));

        Assert.Equal(["a", "a"], _alerts.LayeredGlows);
        Assert.Equal([S(10), S(4), S(8), S(3)], _alerts.GlowLengths);
        Assert.Equal(["a"], _alerts.CancelledGlows);
    }

    [Fact]
    public void Each_screen_glow_layer_comes_back_with_its_own_time_left()
    {
        var second = new ScreenGlowSecond(Gold, 0.5, S(10), new ScreenGlowLook(ScreenGlowPattern.Rain));
        _glows.FlashBorder(S(0), Gold, 0.5, S(3), new ScreenGlowLook(ScreenGlowPattern.Edges, Second: second));

        _glows.Pause(S(5)); // the first layer has run out
        _glows.Resume(S(20));

        Assert.Equal(S(5), _alerts.Borders[^1].Length);
        Assert.Equal(ScreenGlowPattern.Rain, _alerts.BorderLooks[^1].Pattern);
    }

    [Fact]
    public void A_kept_glow_leaves_the_one_going_as_it_is()
    {
        _glows.Flash(S(0), Cell, Gold, null, "a", S(10));
        _glows.Flash(S(1), Cell, Gold, null, "a", S(30), join: ResumableGlows.Join.Keep);

        _glows.Pause(S(2));
        _glows.Resume(S(5));

        Assert.Equal(["a"], _alerts.KeptGlows); // the service is still asked
        Assert.Equal(S(8), _alerts.GlowLengths[^1]);
    }

    [Fact]
    public void A_glow_started_while_paused_waits_with_its_whole_length_and_one_cancelled_is_forgotten()
    {
        _glows.Pause(S(0));
        _glows.Flash(S(3), Cell, Gold, null, "a", S(6));
        _glows.Flash(S(3), Cell, Gold, null, "b", S(6));
        _glows.Cancel("b");
        Assert.Empty(_alerts.Glows);
        Assert.Empty(_alerts.CancelledGlows);

        _glows.Resume(S(9));

        Assert.Equal(["a"], _alerts.GlowSkillIds);
        Assert.Equal([S(6)], _alerts.GlowLengths);
    }

    [Fact]
    public void Screen_glows_pause_and_come_back_layered_with_their_look()
    {
        var look = new ScreenGlowLook(ScreenGlowPattern.Rain, Hold: true, KeepIfShowing: true);
        _glows.FlashBorder(S(0), Gold, 0.5, S(10), look with { KeepIfShowing = false });
        _glows.FlashBorder(S(1), Gold, 0.7, S(5), look with { KeepIfShowing = false, Layer = true });

        _glows.Pause(S(3));
        Assert.Equal(1, _alerts.CancelledBorders);
        _glows.Resume(S(13));

        Assert.Equal([S(7), S(3)], _alerts.Borders.Skip(2).Select(b => b.Length));
        Assert.Equal([false, true], _alerts.BorderLooks.Skip(2).Select(l => l.Layer));
        Assert.All(_alerts.BorderLooks.Skip(2), l => Assert.True(l.Hold));
        Assert.All(_alerts.BorderLooks.Skip(2), l => Assert.Equal(ScreenGlowPattern.Rain, l.Pattern));
    }

    [Fact]
    public void Glows_that_ended_before_the_pause_are_not_cancelled_or_brought_back()
    {
        _glows.Flash(S(0), Cell, Gold, null, "a", S(1));
        _glows.FlashBorder(S(0), Gold, 0.5, S(1), default);

        _glows.Pause(S(5));
        _glows.Resume(S(6));

        Assert.Empty(_alerts.CancelledGlows);
        Assert.Equal(0, _alerts.CancelledBorders);
        Assert.Single(_alerts.Glows);
        Assert.Single(_alerts.Borders);
    }

    [Fact]
    public void Clear_forgets_the_paused_glows_and_ends_the_pause()
    {
        _glows.Flash(S(0), Cell, Gold, null, "a", S(10));
        _glows.Pause(S(1));

        _glows.Clear();
        _glows.Resume(S(2));

        Assert.False(_glows.IsPaused);
        Assert.Single(_alerts.Glows);
    }
}
