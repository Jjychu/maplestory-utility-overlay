using MapleOverlay.App.Calibration;
using MapleOverlay.Calibration;

namespace MapleOverlay.App.Tests.Calibration;

public class ImageViewMapperTests
{
    private static readonly ImageViewMapper Zoom2 = new(100, 50, 2);

    [Fact]
    public void Drag_in_any_direction_gives_the_same_whole_pixel_box()
    {
        var down = Zoom2.BoxFromDrag(20, 10, 60.9, 30.2);
        var up = Zoom2.BoxFromDrag(60.9, 30.2, 20, 10);

        Assert.Equal(new PixelRect(10, 5, 21, 11), down);
        Assert.Equal(down, up);
    }

    [Fact]
    public void A_click_without_movement_is_one_pixel()
    {
        Assert.Equal(new PixelRect(5, 5, 1, 1), Zoom2.BoxFromDrag(10.5, 10.5, 10.5, 10.5));
    }

    [Fact]
    public void Drags_outside_the_image_are_clamped_to_it()
    {
        var box = Zoom2.BoxFromDrag(-50, -50, 5000, 5000);

        Assert.Equal(new PixelRect(0, 0, 100, 50), box);
        Assert.True(box.FitsInside(new PixelSize(100, 50)));
    }

    [Fact]
    public void ToView_scales_boxes_by_the_zoom()
    {
        Assert.Equal((20.0, 10.0, 40.0, 30.0), Zoom2.ToView(new PixelRect(10, 5, 20, 15)));
    }

    [Fact]
    public void Fit_zoom_fits_the_limiting_side_and_survives_bad_input()
    {
        Assert.Equal(0.5, ImageViewMapper.FitZoom(1000, 500, 500, 400));
        Assert.Equal(8, ImageViewMapper.FitZoom(10, 10, 10000, 10000));
        Assert.Equal(1, ImageViewMapper.FitZoom(1000, 500, 0, 0));
    }
}
