namespace MapleOverlay.Calibration.Tests;

public class UiLayoutTests
{
    [Theory]
    [InlineData(1024, 768, "default", 1.0)]
    [InlineData(1280, 720, "default", 1.0)]
    [InlineData(1920, 1080, "default", 1.40625)]
    [InlineData(1920, 1080, "default-filtered", 1.40625)]
    [InlineData(1920, 1200, "default", 1.5625)]
    [InlineData(2560, 1440, "default", 1.875)]
    [InlineData(1280, 720, "ideal", 1.0)]
    [InlineData(1920, 1080, "ideal", 1.0)]
    [InlineData(2560, 1440, "ideal", 2.0)]
    public void ScaleFollowsTheUiSize(int width, int height, string uiScale, double expected) =>
        Assert.Equal(expected, UiLayout.Scale(new PixelSize(width, height), uiScale));

    [Fact]
    public void RightAlignedBarEndsAtTheRightEdge()
    {
        var grid = UiLayout.Quickslots(new PixelSize(1280, 720), "default", new(QuickslotAlignment.Right, 15))!;

        Assert.Equal(new PixelRect(755, 640, 32, 32), grid.Cell(0, 0));
        Assert.Equal(new PixelRect(1245, 675, 32, 32), grid.Cell(1, 14));
    }

    [Fact]
    public void LeftAlignedBarSitsFurtherLeftOn720p()
    {
        var bar = new QuickslotBarSetup(QuickslotAlignment.Left, 15);

        Assert.Equal(709, UiLayout.Quickslots(new PixelSize(1280, 720), "default", bar)!.Cell(0, 0).X);
        Assert.Equal(1420, UiLayout.Quickslots(new PixelSize(2560, 1440), "ideal", bar)!.Cell(0, 0).X);
        Assert.Equal(1072, UiLayout.Quickslots(new PixelSize(1920, 1080), "ideal", bar)!.Cell(0, 0).X);
    }

    [Fact]
    public void ShorteningARightAlignedBarMovesItsStart()
    {
        var size = new PixelSize(1280, 720);

        var full = UiLayout.Quickslots(size, "default", new(QuickslotAlignment.Right, 15))!;
        var shorter = UiLayout.Quickslots(size, "default", new(QuickslotAlignment.Right, 8))!;

        Assert.Equal(full.Cell(0, 7), shorter.Cell(0, 0));
    }

    [Theory]
    [InlineData(1280, 720, "huge", QuickslotAlignment.Right, 15)]
    [InlineData(1280, 720, "default", QuickslotAlignment.Right, 0)]
    [InlineData(1280, 720, "default", QuickslotAlignment.Right, 17)]
    [InlineData(1024, 768, "default", QuickslotAlignment.Left, 15)] // would run off the right edge
    [InlineData(200, 60, "default", QuickslotAlignment.Right, 15)]
    public void NoGridWhereTheRulesDoNotApply(int width, int height, string uiScale, QuickslotAlignment alignment, int columns) =>
        Assert.Null(UiLayout.Quickslots(new PixelSize(width, height), uiScale, new(alignment, columns)));

    [Theory]
    [InlineData(QuickslotAlignment.Right)]
    [InlineData(QuickslotAlignment.Left)]
    public void A_sixteen_column_bar_fits_at_720p(QuickslotAlignment alignment)
    {
        var grid = UiLayout.Quickslots(new PixelSize(1280, 720), UiLayout.DefaultUi, new QuickslotBarSetup(alignment, 16));

        Assert.NotNull(grid);
        Assert.Equal(16, QuickslotGrid.FromBounds(grid.Bounds)?.Columns);
    }
}
