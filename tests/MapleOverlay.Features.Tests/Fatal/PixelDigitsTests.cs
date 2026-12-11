using MapleOverlay.Features.Fatal;

namespace MapleOverlay.Features.Tests.Fatal;

public class PixelDigitsTests
{
    [Theory]
    [InlineData("7", 7)]
    [InlineData("24", 13)]
    [InlineData("30", 13)]
    public void Width_IncludesGlyphsSpacingAndOutline(string text, int width)
    {
        var image = PixelDigits.Render(text);
        Assert.Equal(width, image.Width);
        Assert.Equal(9, image.Height);
    }

    [Fact]
    public void NoDigits_IsEmpty()
    {
        Assert.Equal(0, PixelDigits.Render("").Width);
        Assert.Equal(0, PixelDigits.Render("x").Width);
    }

    [Fact]
    public void One_HasFillInCentreColumnAndOutlineAround()
    {
        var image = PixelDigits.Render("1");
        // Glyph "1" row 0 is 00100: fill at glyph x=2 -> image x=3, y=1.
        Assert.Equal(2, image[3, 1]);
        Assert.Equal(1, image[3, 0]); // outline above the top pixel
        Assert.Equal(1, image[2, 1]); // outline beside it
        Assert.Equal(0, image[6, 4]); // beyond the glyph's right side stays empty
    }

    [Fact]
    public void Zero_HasHollowCentre()
    {
        var image = PixelDigits.Render("0");
        Assert.Equal(2, image[1 + 1, 1]);      // top edge fill
        Assert.Equal(2, image[1, 1 + 3]);      // left edge fill at middle row
        Assert.NotEqual(2, image[1 + 2, 1 + 2]); // hollow interior
    }

    [Fact]
    public void FillAndOutlineCellsAreOnlyThoseValues()
    {
        var image = PixelDigits.Render("0123456789");
        Assert.All(image.Cells, c => Assert.InRange(c, (byte)0, (byte)2));
        Assert.Contains(image.Cells, c => c == 2);
        Assert.Contains(image.Cells, c => c == 1);
    }

    [Fact]
    public void ToBgra_MapsCellsToColours()
    {
        var bgra = new PixelImage(3, 1, [0, 1, 2]).ToBgra(0xFFFFD01E, 0xFF1A1208);
        Assert.Equal(new byte[] { 0, 0, 0, 0, 0x08, 0x12, 0x1A, 0xFF, 0x1E, 0xD0, 0xFF, 0xFF }, bgra);
    }
}
