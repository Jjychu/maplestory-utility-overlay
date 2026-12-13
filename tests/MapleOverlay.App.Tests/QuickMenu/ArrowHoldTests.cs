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
