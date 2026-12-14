using System.Windows.Input;
using MapleOverlay.App.QuickMenu;

namespace MapleOverlay.App.Tests.QuickMenu;

public class ArrowHoldTests
{
    [Fact]
    public void A_held_arrow_moves_after_a_delay_and_then_at_a_set_rate()
    {
        var hold = new ArrowHold();
        hold.Press(Key.Down, 1000);

        // A tick every 10 ms.
        var moves = Enumerable.Range(1, 31).Select(i => 1000L + (i * 10)).Where(t => hold.Due(t) == Key.Down).ToList();

        Assert.Equal([1160, 1210, 1260, 1310], moves);
    }

    [Fact]
    public void The_keyboards_repeats_move_a_held_arrow_if_the_timer_never_does()
    {
        var hold = new ArrowHold();
        hold.Press(Key.Down, 1000);

        // Windows' defaults: the first repeat after 500 ms, then about every 33 ms.
        var moves = Enumerable.Range(0, 6).Select(i => 1500L + (i * 33)).Where(t => hold.Repeat(Key.Down, t) == Key.Down);

        Assert.Equal([1500L, 1533, 1599, 1632], moves);
    }

    [Fact]
    public void The_keyboards_repeats_dont_speed_up_the_menus_own_pace()
    {
        var hold = new ArrowHold();
        hold.Press(Key.Down, 0);

        var moves = 0;
        for (var t = 10L; t <= 1000; t += 10)
        {
            moves += hold.Due(t) is null ? 0 : 1;
            moves += hold.Repeat(Key.Down, t + 3) is null ? 0 : 1;
        }

        Assert.Equal(17, moves); // at 160 ms, then every 50 ms
    }

    [Fact]
    public void Repeats_of_an_arrow_held_since_before_the_menu_opened_move_nothing()
    {
        var hold = new ArrowHold();
        Assert.Null(hold.Repeat(Key.Left, 5000));

        hold.Press(Key.Down, 5000);
        Assert.Null(hold.Repeat(Key.Left, 9000));
        hold.Release(Key.Down);
        Assert.Null(hold.Repeat(Key.Down, 9000));
    }

    [Fact]
    public void Nothing_moves_without_a_press_or_after_the_release()
    {
        var hold = new ArrowHold();
        Assert.Null(hold.Due(5000));

        hold.Press(Key.Down, 0);
        hold.Release(Key.Up);
        Assert.Equal(Key.Down, hold.Due(5000));
        Assert.Null(hold.Due(5001)); // no burst after a stall
        hold.Release(Key.Down);
        Assert.Null(hold.Due(9000));
    }
}
