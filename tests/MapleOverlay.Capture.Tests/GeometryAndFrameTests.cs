using MapleOverlay.Core.Detection;

namespace MapleOverlay.Capture.Tests;

public class GeometryAndFrameTests
{
    [Fact]
    public void Client_area_is_offset_by_the_title_bar_and_border()
    {
        var visible = new PixelRect(92, 19, 1296, 759);
        var client = new PixelRect(100, 50, 1280, 720);

        var region = CaptureGeometry.ClientAreaInCapture(visible, client, 1296, 759);

        Assert.Equal(new PixelRect(8, 31, 1280, 720), region);
    }

    [Fact]
    public void Borderless_window_uses_the_whole_capture()
    {
        var bounds = new PixelRect(0, 0, 2560, 1440);

        Assert.Equal(bounds, CaptureGeometry.ClientAreaInCapture(bounds, bounds, 2560, 1440));
    }

    [Fact]
    public void Client_area_is_clipped_to_the_captured_image()
    {
        var visible = new PixelRect(0, 0, 800, 600);
        var client = new PixelRect(8, 31, 1280, 720); // window just grew; capture is still the old size

        Assert.Equal(new PixelRect(8, 31, 792, 569), CaptureGeometry.ClientAreaInCapture(visible, client, 800, 600));
    }

    [Fact]
    public void Non_overlapping_client_area_is_empty()
    {
        var region = CaptureGeometry.ClientAreaInCapture(
            new PixelRect(0, 0, 100, 100), new PixelRect(500, 500, 10, 10), 100, 100);

        Assert.True(region.IsEmpty);
    }

    [Fact]
    public void Copy_packs_rows_and_owns_its_pixels()
    {
        // 2x2 frame with 4 bytes of row padding (stride 12).
        var pixels = Enumerable.Range(0, 24).Select(i => (byte)i).ToArray();
        var frame = new CapturedFrame(2, 2, 12, pixels, TimeSpan.FromSeconds(3));

        var copy = frame.Copy();
        pixels[0] = 99;

        Assert.Equal(8, copy.Stride);
        Assert.Equal(TimeSpan.FromSeconds(3), copy.Timestamp);
        Assert.Equal(new byte[] { 0, 1, 2, 3, 4, 5, 6, 7, 12, 13, 14, 15, 16, 17, 18, 19 }, copy.Pixels.ToArray());
    }

    [Fact]
    public void Default_options_are_valid()
    {
        var options = new CaptureOptions();

        options.Validate();
        Assert.Equal(CaptureOptions.DefaultFramesPerSecond, options.FramesPerSecond);
    }

    [Fact]
    public void Options_need_some_way_to_find_the_game()
    {
        var options = new CaptureOptions { WindowClassNames = [], ProcessNames = [] };

        Assert.Throws<ArgumentException>(options.Validate);
    }
}
