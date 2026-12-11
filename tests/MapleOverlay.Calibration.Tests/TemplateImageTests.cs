using MapleOverlay.Core.Detection;

namespace MapleOverlay.Calibration.Tests;

public class TemplateImageTests
{
    [Fact]
    public void Crop_copies_the_rectangle()
    {
        var image = Images.Gradient(20, 10);

        var crop = image.Crop(new PixelRect(5, 3, 4, 2));

        Assert.Equal(new PixelSize(4, 2), crop.Size);
        var px = crop.Pixels.Span;
        Assert.Equal(5, px[0]); // B = x
        Assert.Equal(3, px[1]); // G = y
        var last = (1 * 4 + 3) * 4;
        Assert.Equal(8, px[last]);
        Assert.Equal(4, px[last + 1]);
    }

    [Fact]
    public void Crop_outside_the_image_throws()
    {
        var image = Images.Gradient(20, 10);

        Assert.Throws<ArgumentOutOfRangeException>(() => image.Crop(new PixelRect(18, 0, 4, 2)));
    }

    [Fact]
    public void Constructor_checks_buffer_length()
    {
        Assert.Throws<ArgumentException>(() => new TemplateImage(2, 2, new byte[15]));
    }

    [Fact]
    public void Png_round_trip_keeps_BGRA_pixels()
    {
        var image = Images.Gradient(17, 9);
        using var stream = new MemoryStream();

        image.SavePng(stream);
        stream.Position = 0;
        var loaded = TemplateImage.LoadPng(stream);

        Assert.True(image.PixelsEqual(loaded));
    }

    [Fact]
    public void FromFrame_honours_stride()
    {
        // 3x2 frame with 4 bytes of row padding.
        const int stride = 3 * 4 + 4;
        var pixels = new byte[stride * 2];
        for (var y = 0; y < 2; y++)
        {
            for (var x = 0; x < 3; x++)
            {
                pixels[y * stride + x * 4] = (byte)(10 * y + x);
            }
        }
        var frame = new CapturedFrame(3, 2, stride, pixels, TimeSpan.Zero);

        var crop = TemplateImage.FromFrame(frame, new PixelRect(1, 0, 2, 2));

        Assert.Equal([1, 2, 11, 12], Enumerable.Range(0, 4).Select(i => crop.Pixels.Span[i * 4]).Select(b => (int)b));
    }

    [Fact]
    public void PixelsEqual_detects_differences()
    {
        var a = Images.Gradient(4, 4);
        var bytes = a.Pixels.ToArray();
        bytes[5] ^= 1;

        Assert.False(a.PixelsEqual(new TemplateImage(4, 4, bytes)));
        Assert.False(a.PixelsEqual(Images.Gradient(4, 3)));
        Assert.True(a.PixelsEqual(Images.Gradient(4, 4)));
    }
}
