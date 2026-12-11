using MapleOverlay.Features.Fatal;

namespace MapleOverlay.Features.Tests.Fatal;

public class PixelDigitsTests
{
    [Theory]
    [InlineData("7", 8)]
    [InlineData("24", 15)]
    [InlineData("30", 15)]
    public void Width_IncludesGlyphsSpacingAndOutline(string text, int width)
    {
        var image = PixelDigits.Render(text);
        Assert.Equal(width, image.Width);
        Assert.Equal(10, image.Height);
    }

    [Fact]
    public void NoDigits_IsEmpty()
    {
        Assert.Equal(0, PixelDigits.Render("").Width);
        Assert.Equal(0, PixelDigits.Render("x").Width);
    }

    [Fact]
    public void Glyphs_AreWellFormed()
    {
        // Every digit renders with fill and outline, strokes are chunky (some fill run of 2+ in every glyph row that has fill).
        for (var d = 0; d <= 9; d++)
        {
            var image = PixelDigits.Render(d.ToString());
            Assert.Equal(PixelDigits.WidthFor(1), image.Width);
            for (var y = 1; y <= PixelDigits.GlyphHeight; y++)
            {
                var run = 0;
                var longest = 0;
                for (var x = 0; x < image.Width; x++)
                {
                    run = image[x, y] >= 2 ? run + 1 : 0;
                    longest = Math.Max(longest, run);
                }
                Assert.True(longest == 0 || longest >= 2, $"digit {d} row {y} has a 1-cell stroke");
            }
        }
    }

    [Fact]
    public void TopRowsAreHighlighted_RestIsPlainFill()
    {
        var image = PixelDigits.Render("8");
        Assert.Equal(3, image[1 + 1, 1]);
        Assert.Equal(3, image[1 + 1, 1 + PixelDigits.HighlightRows - 1]);
        Assert.Equal(2, image[1, 1 + 4]); // left edge, lower half
        Assert.DoesNotContain(Enumerable.Range(1 + PixelDigits.HighlightRows, 6).SelectMany(y => Enumerable.Range(0, image.Width).Select(x => image[x, y])), c => c == 3);
    }

    [Fact]
    public void Zero_HasHollowCentreAndOutlineAround()
    {
        var image = PixelDigits.Render("0");
        Assert.Equal(1, image[0, 4]);            // outline left of the glyph
        Assert.Equal(1, image[3, 0]);            // outline above the top row
        Assert.Equal(2, image[1, 1 + 3]);        // left stroke fill
        Assert.NotEqual(2, image[1 + 2, 1 + 3]);  // hollow counter: outline, not fill
    }

    [Fact]
    public void TwoDigits_ShareOneOutlineColumnBetweenThem()
    {
        var image = PixelDigits.Render("11");
        var gap = 1 + PixelDigits.GlyphWidth;
        Assert.Equal(1, image[gap, 1 + 7]); // bottom bars of both "1"s meet at one outline cell
        Assert.All(Enumerable.Range(0, image.Height), y => Assert.NotEqual(2, image[gap, y]));
    }

    [Fact]
    public void CellsAreOnlyKnownValues()
    {
        var image = PixelDigits.Render("0123456789");
        Assert.All(image.Cells, c => Assert.InRange(c, (byte)0, (byte)3));
        Assert.Contains(image.Cells, c => c == 3);
        Assert.Contains(image.Cells, c => c == 2);
        Assert.Contains(image.Cells, c => c == 1);
    }

    [Fact]
    public void ToBgra_MapsCellsToColours()
    {
        var bgra = new PixelImage(4, 1, [0, 1, 2, 3]).ToBgra(0xFFFFD01E, 0xFF1A1208, 0xFFAABBCC);
        Assert.Equal(new byte[] { 0, 0, 0, 0, 0x08, 0x12, 0x1A, 0xFF, 0x1E, 0xD0, 0xFF, 0xFF, 0xCC, 0xBB, 0xAA, 0xFF }, bgra);
    }

    [Theory]
    [InlineData(20, 48, 20.0)]
    [InlineData(30, 48, 30.0)]
    [InlineData(70, 48, 70.0)]
    public void DigitSize_ScalesWithThePercentage(int percent, int iconHeight, double expectedPercent)
    {
        var (width, height) = FatalWidgetViewModel.DigitSize(15, 10, iconHeight, percent);
        Assert.Equal(Math.Round(expectedPercent / 100 * iconHeight), height, 0.51);
        Assert.Equal(15.0 / 10 * height, width, 1.0);
    }

    [Fact]
    public void DigitSize_NeverShrinksBelowTheBitmapAndGrowsWithPercent()
    {
        Assert.Equal((15d, 10d), FatalWidgetViewModel.DigitSize(15, 10, 24, 20));
        var small = FatalWidgetViewModel.DigitSize(15, 10, 100, 30).Height;
        var big = FatalWidgetViewModel.DigitSize(15, 10, 100, 60).Height;
        Assert.True(big > small);
    }
}
