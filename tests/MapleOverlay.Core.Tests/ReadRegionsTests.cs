using MapleOverlay.Core;
using MapleOverlay.Core.Detection;

namespace MapleOverlay.Core.Tests;

public class ReadRegionsTests
{
    private const int W = 1000;
    private const int H = 500;

    private static IReadOnlyList<ClientRect>? Union(int margin, params IReadOnlyList<ClientRect>?[] lists) =>
        ReadRegions.Union(lists, W, H, margin);

    [Fact]
    public void A_rectangle_is_grown_by_the_margin()
    {
        var result = Union(3, [new ClientRect(100, 100, 40, 20)]);

        Assert.Equal([new ClientRect(97, 97, 46, 26)], result);
    }

    [Fact]
    public void Rectangles_are_clamped_to_the_client_area()
    {
        var result = Union(5, [new ClientRect(0, 0, 10, 10), new ClientRect(990, 490, 10, 10)]);

        Assert.Equal([new ClientRect(0, 0, 15, 15), new ClientRect(985, 485, 15, 15)], result);
    }

    [Fact]
    public void A_rectangle_outside_the_client_area_is_dropped()
    {
        var result = Union(2, [new ClientRect(2000, 2000, 10, 10), new ClientRect(10, 10, 10, 10)]);

        Assert.Equal([new ClientRect(8, 8, 14, 14)], result);
    }

    [Fact]
    public void Overlapping_rectangles_become_their_bounding_box()
    {
        var result = Union(0, [new ClientRect(10, 10, 30, 30), new ClientRect(30, 20, 30, 30)]);

        Assert.Equal([new ClientRect(10, 10, 50, 40)], result);
    }

    [Fact]
    public void Touching_rectangles_merge_and_far_apart_ones_do_not()
    {
        var result = Union(0, [new ClientRect(0, 0, 10, 10), new ClientRect(10, 0, 10, 10), new ClientRect(100, 100, 10, 10)]);

        Assert.Equal([new ClientRect(0, 0, 20, 10), new ClientRect(100, 100, 10, 10)], result);
    }

    [Fact]
    public void A_chain_of_overlaps_merges_into_one()
    {
        var result = Union(0, [new ClientRect(0, 0, 20, 10), new ClientRect(40, 0, 20, 10), new ClientRect(15, 0, 30, 10)]);

        Assert.Equal([new ClientRect(0, 0, 60, 10)], result);
    }

    [Fact]
    public void Several_detectors_are_merged_together_in_a_stable_order()
    {
        var first = Union(0, [new ClientRect(500, 400, 10, 10)], [new ClientRect(100, 20, 10, 10)]);
        var second = Union(0, [new ClientRect(100, 20, 10, 10)], [new ClientRect(500, 400, 10, 10)]);

        Assert.Equal([new ClientRect(100, 20, 10, 10), new ClientRect(500, 400, 10, 10)], first);
        Assert.Equal(first, second);
    }

    [Fact]
    public void A_detector_that_reads_anywhere_makes_it_the_whole_frame()
    {
        Assert.Null(Union(2, [new ClientRect(1, 1, 10, 10)], null));
    }

    [Fact]
    public void Rectangles_over_half_the_client_area_give_the_whole_frame()
    {
        Assert.Null(Union(0, [new ClientRect(0, 0, 800, 400)]));
        Assert.NotNull(Union(0, [new ClientRect(0, 0, 700, 350)]));
    }

    [Fact]
    public void No_rectangles_at_all_is_an_empty_list_not_the_whole_frame()
    {
        Assert.Empty(Union(2, [])!);
        Assert.Empty(Union(2)!);
    }

    [Fact]
    public void Pack_stacks_the_rectangles_one_under_the_other()
    {
        var layout = ReadRegions.Pack([new ClientRect(10, 10, 100, 20), new ClientRect(300, 400, 40, 30)]);

        Assert.Equal(100, layout.Width);
        Assert.Equal(50, layout.Height);
        Assert.Equal(
            [new ReadSlice(new ClientRect(10, 10, 100, 20), 0), new ReadSlice(new ClientRect(300, 400, 40, 30), 20)],
            layout.Slices);
    }

    [Fact]
    public void Covers_needs_one_region_to_hold_the_whole_rectangle()
    {
        IReadOnlyList<ClientRect> regions = [new ClientRect(0, 0, 50, 50), new ClientRect(50, 0, 50, 50)];

        Assert.True(ReadRegions.Covers(regions, new ClientRect(10, 10, 30, 30)));
        Assert.False(ReadRegions.Covers(regions, new ClientRect(40, 10, 20, 20))); // spans two
    }

    [Fact]
    public void A_frame_read_whole_is_valid_for_anything_and_a_cropped_one_only_for_its_own_list()
    {
        IReadOnlyList<ClientRect> mine = [new ClientRect(0, 0, 4, 4)];
        IReadOnlyList<ClientRect> other = [new ClientRect(0, 0, 4, 4)];
        var pixels = new byte[4 * 4 * 4];

        var whole = new CapturedFrame(4, 4, 16, pixels, TimeSpan.Zero);
        var cropped = new CapturedFrame(4, 4, 16, pixels, TimeSpan.Zero, mine);

        Assert.True(whole.IsReadFor(mine));
        Assert.True(whole.IsReadFor(null));
        Assert.True(cropped.IsReadFor(mine));
        Assert.False(cropped.IsReadFor(other)); // equal contents, but not the list the source was given
        Assert.False(cropped.IsReadFor(null));
    }
}
