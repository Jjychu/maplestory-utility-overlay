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
    [InlineData("46_1080p-default_boss-bar_battle-analysis.png", "default", QuickslotAlignment.Left, 15)]
    [InlineData("47_1920x1200-default_boss-bar_battle-analysis.png", "default", QuickslotAlignment.Left, 15)]
    [InlineData("48_1440p-default_boss-bar_battle-analysis.png", "default", QuickslotAlignment.Left, 15)]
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

    // The UI-size watcher looks only at the part of the screen a bar can be in, taken from every frame in its place.
    [Theory]
    [InlineData("01_720p_quickslot-white-flash-R_no-boss-bar.png")]
    [InlineData("08_1440p_no-boss-bar_cooldowns_buff-timers.png")]
    [InlineData("14_1440p_quickslots-at-rest_favorites-no-fatal.png")]
    [InlineData("16_720p_layout_quickslots-right_15col.png")]
    [InlineData("17_720p_layout_quickslots-left_8col.png")]
    [InlineData("18_1024x768-default_layout_quickslots-right_15col.png")]
    [InlineData("19_1024x768-default_layout_quickslots-left_8col.png")]
    [InlineData("20_1080p-default_layout_quickslots-right_15col.png")]
    [InlineData("21_1080p-default-filtered_layout_quickslots-right_15col.png")]
    [InlineData("22_1080p-default_layout_quickslots-left_8col.png")]
    [InlineData("23_1080p-ideal_layout_quickslots-right_15col.png")]
    [InlineData("24_1080p-ideal_layout_quickslots-left_8col.png")]
    [InlineData("25_1920x1200-default_layout_quickslots-right_15col.png")]
    [InlineData("26_1440p-default_layout_quickslots-right_15col.png")]
    [InlineData("27_1440p-default-filtered_layout_quickslots-right_15col.png")]
    [InlineData("28_1440p-default_layout_quickslots-left_8col.png")]
    public void ASearchAreaCropGivesTheSameAnswerAsTheWholeScreenshot(string file)
    {
        var image = TemplateImage.LoadPng(RepoFiles.Screenshot(file));
        var area = UiLayout.QuickslotSearchArea(image.Size);
        Assert.NotNull(area);

        foreach (var preferred in new[] { "default", "ideal" })
        {
            var whole = QuickslotDetection.Detect(image, preferred);
            var cropped = QuickslotDetection.Detect(image.Crop(area.Value), area.Value, image.Size, preferred);

            Assert.Equal(whole, cropped);
        }
    }

    [Theory]
    [InlineData(1280, 720)]
    [InlineData(1920, 1080)]
    [InlineData(2560, 1440)]
    [InlineData(3840, 2160)]
    public void TheSearchAreaIsASmallStripAtTheBottom(int width, int height)
    {
        var client = new PixelSize(width, height);

        var area = UiLayout.QuickslotSearchArea(client)!.Value;

        Assert.True(area.FitsInside(client));
        Assert.True(area.Height < client.Height / 5, $"Strip {area} is too tall.");
        Assert.True(area.Bottom > client.Height - client.Height / 20, $"Strip {area} is not at the bottom.");
        Assert.True((long)area.Width * area.Height < (long)client.Width * client.Height / 8, $"Strip {area} is too big.");
    }

    [Fact]
    public void TheSearchAreaHoldsEveryBarTheRulesAllow()
    {
        var client = new PixelSize(2560, 1440);
        var area = UiLayout.QuickslotSearchArea(client)!.Value;

        foreach (var ui in new[] { UiLayout.DefaultUi, UiLayout.IdealUi })
        {
            foreach (var alignment in new[] { QuickslotAlignment.Right, QuickslotAlignment.Left })
            {
                for (var columns = 1; columns <= UiLayout.MaxQuickslotColumns; columns++)
                {
                    if (UiLayout.Quickslots(client, ui, new QuickslotBarSetup(alignment, columns)) is { } grid)
                    {
                        Assert.True(
                            grid.Bounds.X >= area.X && grid.Bounds.Y >= area.Y
                            && grid.Bounds.Right <= area.Right && grid.Bounds.Bottom <= area.Bottom,
                            $"{ui} {alignment} {columns} columns {grid.Bounds} is outside {area}.");
                    }
                }
            }
        }
    }

    [Fact]
    public void ASizeNoBarFitsHasNoSearchArea() =>
        Assert.Null(UiLayout.QuickslotSearchArea(new PixelSize(60, 60)));
}
