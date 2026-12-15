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

    [Fact]
    public void Lead_times_fire_once_when_remaining_crosses_them()
    {
        var tracker = new FatalTracker();
        tracker.OnTrigger(S(0));
        tracker.OnBuffGone(S(1));
        int[] leads = [10, 5];

        Assert.Empty(tracker.Update(S(0), leads).LeadsReached); // baseline
        Assert.Empty(tracker.Update(S(19.9), leads).LeadsReached);
        Assert.Equal(new[] { 10 }, tracker.Update(S(20), leads).LeadsReached);
        Assert.Empty(tracker.Update(S(21), leads).LeadsReached);
        Assert.Equal(new[] { 5 }, tracker.Update(S(25.5), leads).LeadsReached);
        Assert.Empty(tracker.Update(S(26), leads).LeadsReached);
    }

    [Fact]
    public void A_long_gap_reports_every_lead_it_skipped_and_the_zero()
    {
        var tracker = new FatalTracker();
        tracker.OnTrigger(S(0));
        tracker.OnBuffGone(S(1));
        int[] leads = [3, 20, 10];
        tracker.Update(S(0), leads);

        var result = tracker.Update(S(30), leads);

        Assert.True(result.ReachedZero);
        Assert.Equal(new[] { 20, 10, 3 }, result.LeadsReached);
        Assert.True(result.AnyAlert);
    }

    [Fact]
    public void Leads_ahead_of_the_first_look_or_added_late_never_fire()
    {
        var tracker = new FatalTracker();
        tracker.OnTrigger(S(0));
        tracker.OnBuffGone(S(1));

        Assert.Empty(tracker.Update(S(20), [25]).LeadsReached); // first look at the cycle: 10 s left
        Assert.Empty(tracker.Update(S(21), [25]).LeadsReached);
        Assert.Empty(tracker.Update(S(29), [25]).LeadsReached);
    }

    [Fact]
    public void A_new_trigger_or_a_rolled_cycle_starts_the_leads_again()
    {
        var tracker = new FatalTracker();
        tracker.OnTrigger(S(0));
        tracker.Update(S(0), [5]);
        Assert.Equal(new[] { 5 }, tracker.Update(S(26), [5]).LeadsReached);

        tracker.OnTrigger(S(27));
        tracker.Update(S(27), [5]);
        Assert.Equal(new[] { 5 }, tracker.Update(S(52), [5]).LeadsReached);

        // Buff still showing at zero: the tracker rolls into the next cycle by itself.
        Assert.True(tracker.Update(S(57), [5]).ReachedZero);
        Assert.Equal(new[] { 5 }, tracker.Update(S(82), [5]).LeadsReached);
    }

    [Fact]
    public void No_leads_while_idle_and_none_after_going_idle()
    {
        var tracker = new FatalTracker();
        Assert.False(tracker.Update(S(5), [5]).AnyAlert);

        tracker.OnTrigger(S(0));
        tracker.OnBuffGone(S(1));
        tracker.Update(S(0), [5]);
        tracker.Update(S(30 + FatalTracker.MissedTriggerGrace.TotalSeconds), [5]);
        Assert.False(tracker.IsActive);
        Assert.False(tracker.Update(S(100), [5]).AnyAlert);
    }

    [Fact]
    public void Losing_sight_of_the_buff_finishes_the_countdown_and_starts_no_more()
    {
        var tracker = new FatalTracker();
        tracker.OnTrigger(TimeSpan.Zero);
        tracker.OnSightLost();

        Assert.True(tracker.Update(TimeSpan.FromSeconds(30)));
        tracker.Update(TimeSpan.FromSeconds(36));

        Assert.Null(tracker.Remaining(TimeSpan.FromSeconds(36)));
    }
}
