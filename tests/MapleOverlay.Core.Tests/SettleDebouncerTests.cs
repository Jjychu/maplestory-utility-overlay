using MapleOverlay.TestSupport;

namespace MapleOverlay.Core.Tests;

public class SettleDebouncerTests
{
    private readonly FakeClock _clock = new();
    private readonly SettleDebouncer<int> _debouncer;

    public SettleDebouncerTests() => _debouncer = new SettleDebouncer<int>(_clock, TimeSpan.FromSeconds(1));

    [Fact]
    public void Nothing_is_settled_before_anything_is_seen()
    {
        _clock.AdvanceSeconds(5);

        Assert.Null(_debouncer.TryTakeSettled());
        Assert.False(_debouncer.IsPending);
    }

    [Fact]
    public void A_value_settles_after_the_quiet_period_and_is_given_once()
    {
        _debouncer.Observe(1280);
        _clock.AdvanceSeconds(0.9);
        Assert.Null(_debouncer.TryTakeSettled());
        Assert.True(_debouncer.IsPending);

        _clock.AdvanceSeconds(0.1);
        Assert.Equal(1280, _debouncer.TryTakeSettled());
        Assert.Null(_debouncer.TryTakeSettled());
        Assert.False(_debouncer.IsPending);
    }

    [Fact]
    public void A_value_that_keeps_changing_never_settles_until_it_stops()
    {
        for (var width = 1300; width < 1400; width += 10)
        {
            _debouncer.Observe(width); // the window is being dragged
            _clock.AdvanceSeconds(0.5);
            Assert.Null(_debouncer.TryTakeSettled());
        }

        _clock.AdvanceSeconds(0.5);
        Assert.Equal(1390, _debouncer.TryTakeSettled());
    }

    [Fact]
    public void Seeing_the_same_value_again_does_not_restart_the_wait()
    {
        _debouncer.Observe(7);
        _clock.AdvanceSeconds(0.6);
        _debouncer.Observe(7);
        _clock.AdvanceSeconds(0.4);

        Assert.Equal(7, _debouncer.TryTakeSettled());
    }

    [Fact]
    public void A_settled_value_seen_again_is_not_given_twice_but_a_new_one_is()
    {
        _debouncer.Observe(1);
        _clock.AdvanceSeconds(1);
        Assert.Equal(1, _debouncer.TryTakeSettled());

        _debouncer.Observe(1);
        Assert.Null(_debouncer.TryTakeSettled());

        _debouncer.Observe(2);
        _clock.AdvanceSeconds(1);
        Assert.Equal(2, _debouncer.TryTakeSettled());
    }

    [Fact]
    public void Reset_lets_the_same_value_settle_again()
    {
        _debouncer.Observe(1);
        _clock.AdvanceSeconds(1);
        _debouncer.TryTakeSettled();

        _debouncer.Reset();
        _debouncer.Observe(1);
        _clock.AdvanceSeconds(1);

        Assert.Equal(1, _debouncer.TryTakeSettled());
    }
}
