using MapleOverlay.Features.Fatal;

namespace MapleOverlay.Features.Tests.Fatal;

public class FatalTrackerTests
{
    private static TimeSpan S(double seconds) => TimeSpan.FromSeconds(seconds);

    [Fact]
    public void Is_idle_until_the_first_trigger()
    {
        var tracker = new FatalTracker();

        Assert.False(tracker.IsActive);
        Assert.Null(tracker.Remaining(S(5)));
        Assert.False(tracker.Update(S(100)));
    }

    [Fact]
    public void Counts_down_30_seconds_from_the_trigger_start()
    {
        var tracker = new FatalTracker();

        tracker.OnTrigger(S(10));

        Assert.Equal(S(40), tracker.NextTrigger);
        Assert.Equal(S(30), tracker.Remaining(S(10)));
        Assert.Equal(S(18), tracker.Remaining(S(22)));
        Assert.Equal(TimeSpan.Zero, tracker.Remaining(S(40)));
        Assert.Equal(TimeSpan.Zero, tracker.Remaining(S(42)));
    }

    [Fact]
    public void A_new_trigger_resets_the_countdown()
    {
        var tracker = new FatalTracker();
        tracker.OnTrigger(S(0));
        tracker.OnBuffGone(S(8));

        tracker.OnTrigger(S(30));

        Assert.Equal(S(30), tracker.LastTriggerStart);
        Assert.Equal(S(25), tracker.Remaining(S(35)));
    }

    [Fact]
    public void Reports_zero_once_per_cycle()
    {
        var tracker = new FatalTracker();
        tracker.OnTrigger(S(0));
        tracker.OnBuffGone(S(8));

        Assert.False(tracker.Update(S(29.9)));
        Assert.True(tracker.Update(S(30)));
        Assert.False(tracker.Update(S(30.1)));
        Assert.False(tracker.Update(S(31)));

        tracker.OnTrigger(S(31));
        Assert.False(tracker.Update(S(60.9)));
        Assert.True(tracker.Update(S(61)));
    }

    [Fact]
    public void Goes_idle_when_the_buff_does_not_come_back_after_the_grace_period()
    {
        var tracker = new FatalTracker();
        tracker.OnTrigger(S(0));
        tracker.OnBuffGone(S(8));

        tracker.Update(S(30));
        tracker.Update(S(30) + FatalTracker.MissedTriggerGrace - S(0.1));
        Assert.True(tracker.IsActive);

        tracker.Update(S(30) + FatalTracker.MissedTriggerGrace);
        Assert.False(tracker.IsActive);
        Assert.Null(tracker.Remaining(S(36)));
    }

    [Fact]
    public void Keeps_cycling_while_the_buff_is_still_showing()
    {
        var tracker = new FatalTracker();
        tracker.OnTrigger(S(0));

        Assert.True(tracker.Update(S(30.5)));

        Assert.True(tracker.IsActive);
        Assert.Equal(S(30), tracker.LastTriggerStart);
        Assert.Equal(S(29.5), tracker.Remaining(S(30.5)));

        // Long gap (e.g. updates paused): rolls to the current cycle, reports zero once.
        Assert.True(tracker.Update(S(95)));
        Assert.Equal(S(90), tracker.LastTriggerStart);
        Assert.False(tracker.Update(S(96)));
    }

    [Fact]
    public void Ignores_a_stale_disappearance_from_before_the_current_trigger()
    {
        var tracker = new FatalTracker();
        tracker.OnTrigger(S(30));

        tracker.OnBuffGone(S(29));

        Assert.True(tracker.IsBuffShowing);
    }

    [Fact]
    public void Remaining_is_capped_at_the_interval_for_triggers_stamped_after_now()
    {
        var tracker = new FatalTracker();
        tracker.OnTrigger(S(10));

        Assert.Equal(FatalTracker.TriggerInterval, tracker.Remaining(S(9.5)));
    }

    [Fact]
    public void Reset_goes_idle()
    {
        var tracker = new FatalTracker();
        tracker.OnTrigger(S(0));

        tracker.Reset();

        Assert.False(tracker.IsActive);
        Assert.False(tracker.IsBuffShowing);
    }
}
