using MapleOverlay.Features.Fatal;

namespace MapleOverlay.Features.Tests.Fatal;

public class PixelDigitsTests
{
    private const int S = PixelDigits.Supersample;

    [Theory]
    [InlineData("7", 7)]
    [InlineData("24", 13)]
    [InlineData("30", 13)]
    public void Width_IncludesGlyphsSpacingAndOutline_AtTheSupersampledResolution(string text, int gridWidth)
    {
        var image = PixelDigits.Render(text);
        Assert.Equal(gridWidth, PixelDigits.WidthFor(text.Length));
        Assert.Equal(gridWidth * S, image.Width);
        Assert.Equal(9 * S, image.Height);
    }

    [Fact]
    public void NoDigits_IsEmpty()
    {
        Assert.Equal(0, PixelDigits.Render("").Width);
        Assert.Equal(0, PixelDigits.Render("x").Width);
        Assert.Equal(0, PixelDigits.Render(null).Width);
    }

    [Fact]
    public void EveryDigitHasFillAndOutline_AndOutlineSurroundsFill()
    {
        for (var d = 0; d <= 9; d++)
        {
            var image = PixelDigits.Render(d.ToString());
            Assert.Contains(image.Cells, c => c == 2);
            Assert.Contains(image.Cells, c => c == 1);
            // Every fill pixel's 4 neighbours are fill or outline (never empty): the outline wraps the glyph.
            for (var y = 0; y < image.Height; y++)
            {
                for (var x = 0; x < image.Width; x++)
                {
                    if (image[x, y] != 2) { continue; }
                    foreach (var (dx, dy) in new[] { (1, 0), (-1, 0), (0, 1), (0, -1) })
                    {
                        Assert.NotEqual(0, image[x + dx, y + dy]);
                    }
                }
            }
        }
    }

    [Fact]
    public void ImageEdgeHoldsNoFill_SoOnlyOutlineCanTouchIt()
    {
        var image = PixelDigits.Render("0123456789");
        for (var x = 0; x < image.Width; x++)
        {
            Assert.NotEqual(2, image[x, 0]);
            Assert.NotEqual(2, image[x, image.Height - 1]);
        }
        for (var y = 0; y < image.Height; y++)
        {
            Assert.NotEqual(2, image[0, y]);
            Assert.NotEqual(2, image[image.Width - 1, y]);
        }
    }

    [Fact]
    public void Zero_HasHollowCentreAndOutlineAround()
    {
        var image = PixelDigits.Render("0");
        // Glyph cell (x, y) sits at image pixels (1 + x) * S, (1 + y) * S.
        Assert.Equal(2, image[(1 + 0) * S, (1 + 3) * S]);       // left stroke fill (middle row)
        Assert.Equal(1, image[0, (1 + 3) * S]);                 // outline reaches the image edge
        Assert.Equal(1, image[S - 1, (1 + 3) * S]);             // outline just left of the stroke
        Assert.Equal(2, image[(1 + 2) * S, (1 + 0) * S]);       // top stroke
        Assert.NotEqual(2, image[(1 + 2) * S, (1 + 1) * S]);    // hollow counter
    }

    [Fact]
    public void CornersAreSmoothedComparedWithTheBlockyGrid()
    {
        // Cell (0,0) of the "0" is empty with filled cells to its right and below (a diagonal step): the 2x pass fills
        // its inner sub-pixel and leaves the outer one, so the step is half a cell finer than the 5x7 grid.
        var image = PixelDigits.Render("0");
        Assert.Equal(2, image[(1 + 0) * S + 1, (1 + 0) * S + 1]);
        Assert.NotEqual(2, image[(1 + 0) * S, (1 + 0) * S]);
        // Finer steps than the 5x7 grid: some fill sub-pixels of a diagonal glyph differ within one glyph cell.
        var seven = PixelDigits.Render("7");
        var mixedCells = 0;
        for (var cy = 0; cy < PixelDigits.Height; cy++)
        {
            for (var cx = 0; cx < PixelDigits.WidthFor(1); cx++)
            {
                var vals = new HashSet<byte>();
                for (var dy = 0; dy < S; dy++)
                {
                    for (var dx = 0; dx < S; dx++) { vals.Add(seven[cx * S + dx, cy * S + dy]); }
                }
                if (vals.Count > 1) { mixedCells++; }
            }
        }
        Assert.True(mixedCells > 0, "no glyph cell was split by the smoothing");
    }

    [Fact]
    public void TwoDigits_AreSeparatedByEmptyOrOutlineOnly_NeverFill()
    {
        var image = PixelDigits.Render("11");
        var gap = (1 + PixelDigits.GlyphWidth) * S;
        for (var x = gap; x < gap + PixelDigits.Spacing * S; x++)
        {
            Assert.All(Enumerable.Range(0, image.Height), y => Assert.NotEqual(2, image[x, y]));
        }
    }

    [Fact]
    public void CellsAreOnlyKnownValues()
    {
        var image = PixelDigits.Render("0123456789");
        Assert.All(image.Cells, c => Assert.InRange(c, (byte)0, (byte)2));
    }

    [Fact]
    public void ToBgra_MapsCellsToColours()
    {
        var bgra = new PixelImage(3, 1, [0, 1, 2]).ToBgra(0xFFFFD01E, 0xFF1A1208);
        Assert.Equal(new byte[] { 0, 0, 0, 0, 0x08, 0x12, 0x1A, 0xFF, 0x1E, 0xD0, 0xFF, 0xFF }, bgra);
    }

    [Fact]
    public void Colours_AreTheFirstPixelLook()
    {
        Assert.Equal(0xFFFFD01Eu, PixelDigits.FillColor);
        Assert.Equal(0xFF1A1208u, PixelDigits.OutlineColor);
    }

    [Theory]
    [InlineData(20, 48, 20.0)]
    [InlineData(30, 48, 30.0)]
    [InlineData(70, 48, 70.0)]
    public void DigitSize_ScalesWithThePercentage(int percent, int iconHeight, double expectedPercent)
    {
        var (width, height) = FatalWidgetViewModel.DigitSize(13, 9, iconHeight, percent);
        Assert.Equal(Math.Round(expectedPercent / 100 * iconHeight), height, 0.51);
        Assert.Equal(13.0 / 9 * height, width, 1.0);
    }

    [Fact]
    public void DigitSize_NeverShrinksBelowTheGlyphGridAndGrowsWithPercent()
    {
        Assert.Equal((13d, 9d), FatalWidgetViewModel.DigitSize(13, 9, 24, 20));
        var small = FatalWidgetViewModel.DigitSize(13, 9, 100, 30).Height;
        var big = FatalWidgetViewModel.DigitSize(13, 9, 100, 60).Height;
        Assert.True(big > small);
    }

    [Fact]
    public void ViewModel_SizesTheDigitsFromTheGlyphGridNotTheSupersampledBitmap()
    {
        var vm = new FatalWidgetViewModel { Size = 100 };
        vm.Show(TimeSpan.FromSeconds(24));
        vm.DigitSizePercent = 30;
        Assert.Equal(30, vm.DigitsHeight, 1.0);
        Assert.Equal(13.0 / 9 * vm.DigitsHeight, vm.DigitsWidth, 1.0);
    }
}
