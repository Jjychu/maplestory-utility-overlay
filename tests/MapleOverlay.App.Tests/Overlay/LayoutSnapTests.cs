using System.Windows;
using MapleOverlay.App.Overlay;

namespace MapleOverlay.App.Tests.Overlay;

public class LayoutSnapTests
{
    private static readonly Size Area = new(1000, 600);

    [Theory]
    [InlineData(447, 450)] // its middle on the middle
    [InlineData(455, 450)]
    [InlineData(497, 500)] // its left edge on the middle
    [InlineData(403, 400)] // its right edge on the middle
    public void Middle_and_edges_are_pulled_onto_the_middle_of_the_screen(double x, double expected)
    {
        var result = LayoutSnap.Snap(new Rect(x, 20, 100, 40), [], Area);

        Assert.Equal(new Point(expected, 20), result.TopLeft);
        Assert.Equal(new LayoutSnap.Guide(true, 500, 0, 600, Screen: true), Assert.Single(result.Guides));
    }

    [Fact]
    public void Out_of_reach_nothing_moves_and_no_line_shows()
    {
        var result = LayoutSnap.Snap(new Rect(300, 100, 100, 40), [new Rect(50, 400, 60, 60)], Area);

        Assert.Equal(new Point(300, 100), result.TopLeft);
        Assert.Empty(result.Guides);
    }

    [Theory]
    [InlineData(103, 100)] // left on left
    [InlineData(157, 160)] // left on right
    [InlineData(118, 120)] // right on right
    [InlineData(57, 60)] // right on left
    [InlineData(107, 110)] // middle on middle
    public void Edges_and_middles_are_pulled_onto_those_of_another_item(double x, double expected)
    {
        var result = LayoutSnap.Snap(new Rect(x, 100, 40, 40), [new Rect(100, 400, 60, 60)], Area);

        Assert.Equal(new Point(expected, 100), result.TopLeft);
        var guide = Assert.Single(result.Guides);
        Assert.Equal((true, 100d, 460d, false), (guide.Vertical, guide.From, guide.To, guide.Screen)); // spans both items
    }

    [Fact]
    public void Both_axes_snap_at_once_and_items_of_one_size_show_all_their_common_lines()
    {
        var result = LayoutSnap.Snap(new Rect(203, 98, 40, 40), [new Rect(200, 400, 40, 40), new Rect(600, 100, 40, 40)], Area);

        Assert.Equal(new Point(200, 100), result.TopLeft);
        Assert.Equal([200d, 220d, 240d], result.Guides.Where(g => g.Vertical).Select(g => g.At).Order());
        Assert.Equal([100d, 120d, 140d], result.Guides.Where(g => !g.Vertical).Select(g => g.At).Order());
    }

    [Fact]
    public void A_line_that_would_push_the_item_off_the_screen_is_passed_over()
    {
        var result = LayoutSnap.Snap(new Rect(0, 100, 40, 40), [new Rect(0, 400, 36, 60)], Area);

        Assert.Equal(0, result.TopLeft.X); // not -2 (middle on middle) or -4 (right on right)
    }

    [Fact]
    public void A_line_that_would_push_what_comes_along_off_the_screen_is_passed_over()
    {
        var room = new Rect(new Point(0, 0), new Point(548, 600)); // something 452 wide is to its right

        Assert.Equal(447, LayoutSnap.Snap(new Rect(447, 20, 100, 40), [], Area, room).TopLeft.X);
    }

    [Fact]
    public void The_middle_of_the_screen_wins_over_an_item_just_as_near()
    {
        var result = LayoutSnap.Snap(new Rect(452, 100, 100, 40), [new Rect(454, 400, 300, 60)], Area);

        Assert.Equal(450, result.TopLeft.X);
    }

    [Theory]
    [InlineData(1.45, 1.5)] // 5 units of a side of 100
    [InlineData(1.55, 1.5)]
    [InlineData(1.43, 1.43)] // 7 units: out of reach
    [InlineData(1.58, 1.6)] // the nearer of two
    public void A_size_is_pulled_onto_the_nearest_other_size_in_reach(double scale, double expected)
    {
        var (snapped, matches) = LayoutSnap.SnapScale(scale, [1.5, 1.6], side: 100, max: 10);

        Assert.Equal(expected, snapped);
        Assert.Equal(expected == scale ? 0 : 1, matches.Count);
    }

    [Fact]
    public void Every_item_of_that_size_is_named()
    {
        Assert.Equal([0, 2], LayoutSnap.SnapScale(1.52, [1.5, 3, 1.5], side: 100, max: 10).Matches);
    }

    [Theory]
    [InlineData(3.99, 4.01, 10)] // over 400 %
    [InlineData(0.5, 0.49, 10)] // under 50 %
    [InlineData(1.98, 2, 1.99)] // no room on screen
    public void A_size_that_cannot_be_reached_is_not_pulled_onto(double scale, double other, double max)
    {
        var (snapped, matches) = LayoutSnap.SnapScale(scale, [other], side: 100, max);

        Assert.Equal(scale, snapped);
        Assert.Empty(matches);
    }

    [Theory]
    [InlineData(4.03, 4)]
    [InlineData(0.48, 0.5)]
    public void The_limits_themselves_can_be_pulled_onto(double scale, double limit) =>
        Assert.Equal(limit, LayoutSnap.SnapScale(scale, [limit], side: 100, max: 10).Scale);
}
