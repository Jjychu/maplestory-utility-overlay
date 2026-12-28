using MapleOverlay.Core;
using MapleOverlay.Features.Common;
using MapleOverlay.Features.Fatal;

namespace MapleOverlay.Features.Tests.Fatal;

public class IconTrimmerTests
{
    private static TemplateImageData Solid(int w, int h, byte b, byte g, byte r)
    {
        var bgra = new byte[w * h * 4];
        for (var i = 0; i < w * h; i++)
        {
            bgra[i * 4] = b; bgra[i * 4 + 1] = g; bgra[i * 4 + 2] = r; bgra[i * 4 + 3] = 255;
        }
        return new TemplateImageData(w, h, bgra);
    }

    [Theory]
    [InlineData(26, 26)]
    [InlineData(40, 40)]
    [InlineData(48, 36)]
    public void Mask_NeverChangesTheSize(int w, int h)
    {
        var result = IconTrimmer.Mask(Solid(w, h, 90, 40, 60));
        Assert.Equal(w, result.Width);
        Assert.Equal(h, result.Height);
    }

    [Fact]
    public void Mask_DoesNotCropADarkEdgeOrADarkImage()
    {
        // Used as given: all-dark rows and columns stay (no automatic trimming any more).
        var data = Solid(30, 30, 0, 0, 0);
        var result = IconTrimmer.Mask(data);
        Assert.Equal(30, result.Width);
        Assert.Equal(30, result.Height);
        Assert.Equal(255, result.Bgra.Span[(15 * 30 + 15) * 4 + 3]);
    }

    [Fact]
    public void Mask_FadesTheCornersToTransparent_AndKeepsTheCentreAndEdgeMiddles()
    {
        var n = 40;
        var px = IconTrimmer.Mask(Solid(n, n, 40, 190, 230)).Bgra.ToArray();
        Assert.True(px[3] < 40, $"corner alpha {px[3]}");
        Assert.True(px[((n - 1) * n + n - 1) * 4 + 3] < 40);
        Assert.Equal(255, px[((n / 2) * n + n / 2) * 4 + 3]);
        Assert.Equal(255, px[(0 * n + n / 2) * 4 + 3]);
        Assert.Equal(255, px[((n / 2) * n + 0) * 4 + 3]);
    }

    [Fact]
    public void Mask_CornerRadiusIsAboutATenthOfTheSize()
    {
        var n = 50; // radius 5: the corner pixel is cut, (6,6) is inside
        var px = IconTrimmer.Mask(Solid(n, n, 100, 100, 100)).Bgra.ToArray();
        Assert.True(px[3] < 64);
        Assert.Equal(255, px[(6 * n + 6) * 4 + 3]);
    }

    [Fact]
    public void Mask_CornerEdgeIsSoft()
    {
        var n = 40;
        var px = IconTrimmer.Mask(Solid(n, n, 40, 190, 230)).Bgra.ToArray();
        var partial = Enumerable.Range(0, n * n).Count(i => px[i * 4 + 3] is > 0 and < 255);
        Assert.InRange(partial, 4, n * 2); // a thin anti-aliased fringe, only around the four corners
    }

    [Fact]
    public void Mask_DoesNotChangeTheInput()
    {
        var data = Solid(30, 30, 10, 20, 30);
        var before = data.Bgra.ToArray();
        IconTrimmer.Mask(data);
        Assert.Equal(before, data.Bgra.ToArray());
    }

    [Fact]
    public void Mask_TinyImageIsLeftAlone()
    {
        var data = new TemplateImageData(3, 3, new byte[3 * 3 * 4]);
        Assert.Same(data, IconTrimmer.Mask(data));
    }

    [Fact]
    public void Silhouette_IsBlackWithScaledAlpha()
    {
        var data = new TemplateImageData(1, 2, new byte[] { 10, 20, 30, 255, 10, 20, 30, 0 });
        var s = IconTrimmer.Silhouette(data, 0.5);
        Assert.Equal(new byte[] { 0, 0, 0, 128, 0, 0, 0, 0 }, s.Bgra.ToArray());
    }

    [Fact]
    public void Silhouette_OfAMaskedIcon_LinesUpWithIt()
    {
        var masked = IconTrimmer.Mask(Solid(40, 40, 40, 190, 230));
        var cover = IconTrimmer.Silhouette(masked, 0.65);
        Assert.Equal(masked.Width, cover.Width);
        Assert.Equal(masked.Height, cover.Height);
        var icon = masked.Bgra.Span;
        var shape = cover.Bgra.Span;
        for (var i = 0; i < masked.Width * masked.Height; i++)
        {
            Assert.Equal((byte)Math.Round(icon[i * 4 + 3] * 0.65), shape[i * 4 + 3]);
        }
    }
}
