using MapleOverlay.Core;
using MapleOverlay.Features.Fatal;

namespace MapleOverlay.Features.Tests.Fatal;

public class IconTrimmerTests
{
    // An icon of size n x n with a golden 1px frame and mid-grey interior, placed at (ox, oy) in a w x h black image.
    private static TemplateImageData Boxed(int w, int h, int ox, int oy, int n)
    {
        var bgra = new byte[w * h * 4];
        for (var i = 0; i < w * h; i++) { bgra[i * 4 + 3] = 255; }
        for (var y = 0; y < n; y++)
        {
            for (var x = 0; x < n; x++)
            {
                var frame = x == 0 || y == 0 || x == n - 1 || y == n - 1;
                var i = ((oy + y) * w + ox + x) * 4;
                bgra[i] = frame ? (byte)40 : (byte)120;
                bgra[i + 1] = frame ? (byte)190 : (byte)120;
                bgra[i + 2] = frame ? (byte)230 : (byte)120;
            }
        }
        return new TemplateImageData(w, h, bgra);
    }

    [Fact]
    public void Trim_RemovesDarkMargin()
    {
        var result = IconTrimmer.Trim(Boxed(40, 40, 6, 8, 26));
        Assert.Equal(26, result.Width);
        Assert.Equal(26, result.Height);
    }

    [Fact]
    public void Trim_MakesDarkCornerPixelsTransparentButKeepsFrameAndCentre()
    {
        var result = IconTrimmer.Trim(Boxed(40, 40, 6, 8, 26));
        var px = result.Bgra.Span;
        // The frame's corner pixel is bright, so it stays; the interior stays opaque.
        Assert.Equal(255, px[3]);
        Assert.Equal(255, px[((13 * 26) + 13) * 4 + 3]);
    }

    [Fact]
    public void Trim_DarkCornerOfTightImageBecomesTransparent()
    {
        var size = 26;
        var bgra = new byte[size * size * 4];
        for (var i = 0; i < size * size; i++)
        {
            bgra[i * 4 + 1] = 160; bgra[i * 4 + 2] = 160; bgra[i * 4 + 3] = 255;
        }
        bgra[3] = 255; bgra[0] = bgra[1] = bgra[2] = 0; // dark top-left corner pixel
        var result = IconTrimmer.Trim(new TemplateImageData(size, size, bgra));
        Assert.Equal(size, result.Width);
        Assert.True(result.Bgra.Span[3] < 128);
        Assert.Equal(255, result.Bgra.Span[(13 * size + 13) * 4 + 3]);
    }

    [Fact]
    public void Trim_AllDarkImageIsLeftAlone()
    {
        var data = new TemplateImageData(30, 30, new byte[30 * 30 * 4]);
        Assert.Same(data, IconTrimmer.Trim(data));
    }

    [Fact]
    public void Trim_TinyImageIsLeftAlone()
    {
        var data = new TemplateImageData(5, 5, new byte[5 * 5 * 4]);
        Assert.Same(data, IconTrimmer.Trim(data));
    }

    [Fact]
    public void Trim_ExcessiveTrimIsRefused()
    {
        // A small bright blob in a big dark image: trimming would remove more than 40% of a side.
        var data = Boxed(60, 60, 20, 20, 12);
        Assert.Same(data, IconTrimmer.Trim(data));
    }

    [Fact]
    public void Silhouette_IsBlackWithScaledAlpha()
    {
        var data = new TemplateImageData(1, 2, new byte[] { 10, 20, 30, 255, 10, 20, 30, 0 });
        var s = IconTrimmer.Silhouette(data, 0.5);
        Assert.Equal(new byte[] { 0, 0, 0, 128, 0, 0, 0, 0 }, s.Bgra.ToArray());
    }
}
