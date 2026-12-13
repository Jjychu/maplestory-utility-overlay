namespace MapleOverlay.Calibration.Tests;

public class QuickslotDetectionTests
{
    [Theory]
    [InlineData("01_720p_quickslot-white-flash-R_no-boss-bar.png", "default", QuickslotAlignment.Left, 15)]
    [InlineData("08_1440p_no-boss-bar_cooldowns_buff-timers.png", "ideal", QuickslotAlignment.Left, 15)]
    [InlineData("10_720p_quickslots-at-rest_favorites-no-fatal.png", "default", QuickslotAlignment.Left, 15)]
    [InlineData("14_1440p_quickslots-at-rest_favorites-no-fatal.png", "ideal", QuickslotAlignment.Left, 15)]
    [InlineData("16_720p_layout_quickslots-right_15col.png", "default", QuickslotAlignment.Right, 15)]
    [InlineData("17_720p_layout_quickslots-left_8col.png", "default", QuickslotAlignment.Left, 8)]
    [InlineData("18_1024x768-default_layout_quickslots-right_15col.png", "default", QuickslotAlignment.Right, 15)]
    [InlineData("19_1024x768-default_layout_quickslots-left_8col.png", "default", QuickslotAlignment.Left, 8)]
    [InlineData("20_1080p-default_layout_quickslots-right_15col.png", "default", QuickslotAlignment.Right, 15)]
    [InlineData("21_1080p-default-filtered_layout_quickslots-right_15col.png", "default-filtered", QuickslotAlignment.Right, 15)]
    [InlineData("22_1080p-default_layout_quickslots-left_8col.png", "default", QuickslotAlignment.Left, 8)]
    [InlineData("23_1080p-ideal_layout_quickslots-right_15col.png", "ideal", QuickslotAlignment.Right, 15)]
    [InlineData("24_1080p-ideal_layout_quickslots-left_8col.png", "ideal", QuickslotAlignment.Left, 8)]
    [InlineData("25_1920x1200-default_layout_quickslots-right_15col.png", "default", QuickslotAlignment.Right, 15)]
    [InlineData("26_1440p-default_layout_quickslots-right_15col.png", "default", QuickslotAlignment.Right, 15)]
    [InlineData("27_1440p-default-filtered_layout_quickslots-right_15col.png", "default-filtered", QuickslotAlignment.Right, 15)]
    [InlineData("28_1440p-default_layout_quickslots-left_8col.png", "default", QuickslotAlignment.Left, 8)]
    public void FindsTheBarOnTheScreenshot(string file, string uiScale, QuickslotAlignment alignment, int columns)
    {
        var image = TemplateImage.LoadPng(RepoFiles.Screenshot(file));

        var found = QuickslotDetection.Detect(image, "default");

        Assert.NotNull(found);
        Assert.Equal(new QuickslotBarSetup(alignment, columns), found.Value.Bar);
        Assert.Equal(UiLayout.Scale(image.Size, uiScale), UiLayout.Scale(image.Size, found.Value.UiScale));
    }

    [Fact]
    public void FindsNothingOnABlankPicture() =>
        Assert.Null(QuickslotDetection.Detect(new TemplateImage(1280, 720, new byte[1280 * 720 * 4]), "default"));

    [Fact]
    public void ADrawnBoxGivesTheGridItWasDrawnAround()
    {
        var computed = UiLayout.Quickslots(new PixelSize(1920, 1080), "default", new(QuickslotAlignment.Right, 15))!;

        var drawn = QuickslotGrid.FromBounds(computed.Bounds)!;

        Assert.Equal(15, drawn.Columns);
        Assert.InRange(drawn.Cell(1, 14).X, computed.Cell(1, 14).X - 1, computed.Cell(1, 14).X + 1);
    }
}
