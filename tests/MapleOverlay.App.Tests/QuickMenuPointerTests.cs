using System.Windows;
using MapleOverlay.App.QuickMenu;

namespace MapleOverlay.App.Tests;

public class QuickMenuPointerTests
{
    [Fact]
    public void A_pointer_left_where_it_was_is_ignored_until_it_moves()
    {
        var pointer = new PointerRest();
        pointer.Rest(new Point(100, 100));

        Assert.False(pointer.Moved(new Point(100, 100))); // rows redrawn under it
        Assert.False(pointer.Moved(new Point(100, 100)));
        Assert.True(pointer.Moved(new Point(101, 100)));
        Assert.True(pointer.Moved(new Point(101, 100))); // counts from then on, until the next key
    }

    [Fact]
    public void A_pointer_that_was_never_rested_counts()
    {
        Assert.True(new PointerRest().Moved(new Point(5, 5)));
    }
}
