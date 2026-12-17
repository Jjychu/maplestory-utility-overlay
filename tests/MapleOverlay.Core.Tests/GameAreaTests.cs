namespace MapleOverlay.Core.Tests;

public class GameAreaTests
{
    [Fact]
    public void With_no_saved_area_the_whole_window_is_the_game()
    {
        Assert.Equal(new ClientRect(0, 0, 1628, 720), GameArea.Effective(null, 1628, 720));
    }

    [Fact]
    public void A_saved_area_inside_the_window_is_the_game()
    {
        var area = new GameArea(102, 1280, 720);

        Assert.Equal(new ClientRect(102, 0, 1280, 720), GameArea.Effective(area, 1896, 1032));
    }

    [Theory]
    [InlineData(1200, 800)] // the window shrank below the scene
    [InlineData(1380, 720)] // too narrow with the left edge at 102
    public void A_saved_area_that_no_longer_fits_falls_back_to_the_whole_window(int width, int height)
    {
        Assert.Equal(new ClientRect(0, 0, width, height), GameArea.Effective(new GameArea(102, 1280, 720), width, height));
    }

    [Fact]
    public void A_window_that_is_exactly_a_game_size_ignores_a_saved_area()
    {
        Assert.Equal(new ClientRect(0, 0, 1920, 1080), GameArea.Effective(new GameArea(0, 1280, 720), 1920, 1080));
    }

    [Fact]
    public void Snap_picks_the_closest_listed_resolution_and_keeps_the_left_edge()
    {
        var snapped = GameArea.Snap(96, 1900, 1070, 2348, 1216);

        Assert.Equal(new GameArea(96, 1920, 1080), snapped);
    }

    [Fact]
    public void Snap_ignores_resolutions_bigger_than_the_window()
    {
        var snapped = GameArea.Snap(0, 1900, 1070, 1604, 768);

        Assert.Equal(1366, snapped?.Width); // 1920x1080 doesn't fit; the closest that fits wins
        Assert.Equal(768, snapped?.Height);
    }

    [Fact]
    public void Snap_pulls_the_left_edge_back_inside_the_window()
    {
        Assert.Equal(new GameArea(324, 1280, 720), GameArea.Snap(900, 1280, 720, 1604, 768));
    }

    [Fact]
    public void Snap_is_null_when_nothing_fits()
    {
        Assert.Null(GameArea.Snap(0, 800, 600, 800, 600));
    }

    [Fact]
    public void Moving_stops_at_both_edges_of_the_window()
    {
        var area = new GameArea(10, 1280, 720);

        Assert.Equal(0, area.MovedBy(-50, 1604).Left);
        Assert.Equal(15, area.MovedBy(5, 1604).Left);
        Assert.Equal(324, area.MovedBy(1000, 1604).Left);
    }

    [Fact]
    public void Stepping_goes_through_the_sizes_in_order_and_skips_ones_that_do_not_fit()
    {
        var area = new GameArea(0, 1280, 720);

        var up = area.SteppedBy(1, 1604, 1216);
        Assert.Equal((1366, 768), (up.Width, up.Height));
        Assert.Equal((1920, 1080), (area.SteppedBy(1, 2348, 1216).SteppedBy(1, 2348, 1216) is var two ? (two.Width, two.Height) : default));
        Assert.Equal((1024, 768), (area.SteppedBy(-1, 1604, 1216).Width, area.SteppedBy(-1, 1604, 1216).Height));
    }

    [Fact]
    public void Stepping_past_the_ends_changes_nothing()
    {
        var smallest = new GameArea(0, 1024, 768);
        var biggestThatFits = new GameArea(0, 1366, 768);

        Assert.Equal(smallest, smallest.SteppedBy(-1, 2000, 1200));
        Assert.Equal(biggestThatFits, biggestThatFits.SteppedBy(1, 1604, 768));
    }

    [Fact]
    public void Stepping_keeps_the_scene_inside_the_window()
    {
        var area = new GameArea(300, 1280, 720);

        var bigger = area.SteppedBy(1, 1700, 1100);

        Assert.True(bigger.FitsIn(1700, 1100));
    }
}
