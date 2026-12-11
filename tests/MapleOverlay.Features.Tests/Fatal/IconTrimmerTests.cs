using MapleOverlay.Core;
using MapleOverlay.Features.Fatal;

namespace MapleOverlay.Features.Tests.Fatal;

public class IconTrimmerTests
{
    private static void Put(byte[] bgra, int w, int x, int y, byte b, byte g, byte r)
    {
        var i = (y * w + x) * 4;
        bgra[i] = b; bgra[i + 1] = g; bgra[i + 2] = r; bgra[i + 3] = 255;
    }

    // An n x n icon at (ox, oy) in a w x h image filled with a flat grey/purple margin colour (not near-black).
    // gold: a 2 px gold frame, else a grey bevel with a black outline (like a stone tile). The interior has a picture.
    private static TemplateImageData Mimic(int w, int h, int ox, int oy, int n, bool gold, (byte B, byte G, byte R)? margin = null)
    {
        var m = margin ?? ((byte)110, (byte)92, (byte)104); // grey/purple
        var bgra = new byte[w * h * 4];
        for (var y = 0; y < h; y++)
        {
            for (var x = 0; x < w; x++) { Put(bgra, w, x, y, m.Item1, m.Item2, m.Item3); }
        }
        for (var y = 0; y < n; y++)
        {
            for (var x = 0; x < n; x++)
            {
                var edge = Math.Min(Math.Min(x, y), Math.Min(n - 1 - x, n - 1 - y));
                byte b, g, r;
                if (gold && edge < 2) { (b, g, r) = (40, 190, 230); }
                else if (!gold && edge == 0) { (b, g, r) = (180, 175, 178); }
                else if (!gold && edge == 1) { (b, g, r) = (5, 5, 5); }
                else if (!gold && edge < 4) { (b, g, r) = (130, 130, 130); }
                else if (((x / 3) + (y / 3)) % 2 == 0) { (b, g, r) = (90, 40, 60); }
                else { (b, g, r) = (70, 60, 20); }
                Put(bgra, w, ox + x, oy + y, b, g, r);
            }
        }
        return new TemplateImageData(w, h, bgra);
    }

    [Theory]
    [InlineData(4)]
    [InlineData(10)]
    [InlineData(18)]
    public void Trim_GoldFramedIconInThickGreyMargin_IsCroppedToTheFrame(int margin)
    {
        var n = 40;
        var result = IconTrimmer.Trim(Mimic(n + 2 * margin, n + 2 * margin, margin, margin, n, gold: true));
        Assert.Equal(n, result.Width);
        Assert.Equal(n, result.Height);
    }

    [Fact]
    public void Trim_OffCenterIconWithUnevenMargins()
    {
        var result = IconTrimmer.Trim(Mimic(70, 66, 4, 14, 40, gold: true));
        Assert.Equal(40, result.Width);
        Assert.Equal(40, result.Height);
    }

    [Theory]
    [InlineData(5)]
    [InlineData(12)]
    public void Trim_IconWithoutGoldFrame_UsesEdges(int margin)
    {
        var n = 44;
        var result = IconTrimmer.Trim(Mimic(n + 2 * margin, n + 2 * margin, margin, margin, n, gold: false));
        Assert.Equal(n, result.Width);
        Assert.Equal(n, result.Height);
    }

    [Fact]
    public void Trim_OffCenterIconWithoutGoldFrame()
    {
        var result = IconTrimmer.Trim(Mimic(72, 64, 3, 12, 44, gold: false));
        Assert.Equal(44, result.Width);
        Assert.Equal(44, result.Height);
    }

    [Fact]
    public void Trim_AlreadyTightGoldIcon_KeepsItsSize()
    {
        var result = IconTrimmer.Trim(Mimic(40, 40, 0, 0, 40, gold: true));
        Assert.Equal(40, result.Width);
        Assert.Equal(40, result.Height);
    }

    [Fact]
    public void Trim_AlreadyTightGreyIcon_KeepsItsSize()
    {
        var result = IconTrimmer.Trim(Mimic(44, 44, 0, 0, 44, gold: false));
        Assert.Equal(44, result.Width);
        Assert.Equal(44, result.Height);
    }

    [Fact]
    public void Trim_GoldBlobInTheMarginIsNotMistakenForTheFrame()
    {
        // A small gold speck in the margin (a bright game object behind the icon) must not widen the crop.
        var data = Mimic(70, 56, 20, 8, 40, gold: true);
        var bgra = data.Bgra.ToArray();
        for (var y = 20; y < 28; y++)
        {
            for (var x = 4; x < 9; x++) { Put(bgra, 70, x, y, 34, 133, 176); }
        }
        var result = IconTrimmer.Trim(new TemplateImageData(70, 56, bgra));
        Assert.Equal(40, result.Width);
        Assert.Equal(40, result.Height);
    }

    [Fact]
    public void Trim_BrightStripBehindTheIcon_DoesNotStretchTheCrop()
    {
        // A sharp bright strip in the margin below the icon is a strong edge too; the icon is about square, so it is ignored.
        var data = Mimic(60, 72, 8, 8, 44, gold: false);
        var bgra = data.Bgra.ToArray();
        for (var y = 60; y < 63; y++)
        {
            for (var x = 0; x < 60; x++) { Put(bgra, 60, x, y, 250, 250, 250); }
        }
        var result = IconTrimmer.Trim(new TemplateImageData(60, 72, bgra));
        Assert.Equal(44, result.Width);
        Assert.Equal(44, result.Height);
    }

    [Fact]
    public void Trim_DarkMarginAroundGreyIcon_StillTrimmed()
    {
        var result = IconTrimmer.Trim(Mimic(60, 60, 8, 8, 44, gold: false, ((byte)0, (byte)0, (byte)0)));
        Assert.Equal(44, result.Width);
        Assert.Equal(44, result.Height);
    }

    [Fact]
    public void Trim_FadesTheCornersOfTheIconToTransparent_AndKeepsTheCentre()
    {
        var n = 40;
        var result = IconTrimmer.Trim(Mimic(60, 60, 10, 10, n, gold: true));
        var px = result.Bgra.ToArray();
        // Corner pixel (even though it is bright gold) is outside the rounded shape; edges' middles and the centre stay opaque.
        Assert.True(px[3] < 40, $"corner alpha {px[3]}");
        Assert.True(px[((n - 1) * n + n - 1) * 4 + 3] < 40);
        Assert.Equal(255, px[((n / 2) * n + n / 2) * 4 + 3]);
        Assert.Equal(255, px[(0 * n + n / 2) * 4 + 3]);
        Assert.Equal(255, px[((n / 2) * n + 0) * 4 + 3]);
    }

    [Fact]
    public void Trim_CornerEdgeIsSoft()
    {
        var n = 40;
        var result = IconTrimmer.Trim(Mimic(60, 60, 10, 10, n, gold: true));
        var px = result.Bgra.ToArray();
        var partial = Enumerable.Range(0, n * n).Count(i => px[i * 4 + 3] is > 0 and < 255);
        Assert.InRange(partial, 4, n * 2); // a thin anti-aliased fringe, only around the four corners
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
    public void Trim_BrightIconInBlack_FallsBackToTheBrightnessRule()
    {
        // No gold, no sharp icon edges the edge rule would accept, but a clear bright block in black.
        var size = 50;
        var bgra = new byte[size * size * 4];
        for (var i = 0; i < size * size; i++) { bgra[i * 4 + 3] = 255; }
        for (var y = 6; y < 44; y++)
        {
            for (var x = 8; x < 44; x++) { Put(bgra, size, x, y, 120, 125, 120); }
        }
        var result = IconTrimmer.Trim(new TemplateImageData(size, size, bgra));
        Assert.Equal(36, result.Width);
        Assert.Equal(38, result.Height);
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
    public void Trim_UniformImageIsNotShrunk()
    {
        var bgra = new byte[30 * 30 * 4];
        for (var i = 0; i < 30 * 30; i++) { Put(bgra, 30, i % 30, i / 30, 100, 100, 100); }
        var result = IconTrimmer.Trim(new TemplateImageData(30, 30, bgra));
        Assert.Equal(30, result.Width);
        Assert.Equal(30, result.Height);
    }

    [Fact]
    public void Trim_ExcessiveTrimIsRefused()
    {
        // A small gold blob in a big dark image: trimming would remove far too much.
        var data = Mimic(60, 60, 20, 20, 12, gold: true, ((byte)0, (byte)0, (byte)0));
        Assert.Same(data, IconTrimmer.Trim(data));
    }

    [Fact]
    public void Silhouette_IsBlackWithScaledAlpha()
    {
        var data = new TemplateImageData(1, 2, new byte[] { 10, 20, 30, 255, 10, 20, 30, 0 });
        var s = IconTrimmer.Silhouette(data, 0.5);
        Assert.Equal(new byte[] { 0, 0, 0, 128, 0, 0, 0, 0 }, s.Bgra.ToArray());
    }

    [Fact]
    public void Silhouette_OfATrimmedIcon_LinesUpWithIt()
    {
        var trimmed = IconTrimmer.Trim(Mimic(64, 64, 12, 12, 40, gold: true));
        var cover = IconTrimmer.Silhouette(trimmed, 0.65);
        Assert.Equal(trimmed.Width, cover.Width);
        Assert.Equal(trimmed.Height, cover.Height);
        var icon = trimmed.Bgra.Span;
        var shape = cover.Bgra.Span;
        for (var i = 0; i < trimmed.Width * trimmed.Height; i++)
        {
            Assert.Equal((byte)Math.Round(icon[i * 4 + 3] * 0.65), shape[i * 4 + 3]);
        }
    }
}
