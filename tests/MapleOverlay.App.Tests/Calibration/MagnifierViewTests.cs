using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using MapleOverlay.App.Calibration;
using MapleOverlay.Calibration;

namespace MapleOverlay.App.Tests.Calibration;

public class MagnifierViewTests
{
    [Fact]
    public void A_box_bigger_than_the_view_is_not_drawn_outside_it() => StaThread.Run(() =>
    {
        const int size = (int)MagnifierView.ViewSize;
        var image = BitmapSource.Create(400, 300, 96, 96, PixelFormats.Bgra32, null, new byte[400 * 300 * 4], 400 * 4);
        var view = new MagnifierView
        {
            Image = image,
            Box = new PixelRect(100, 100, 230, 86), // e.g. the buff favorites
            Center = (100, 100),                    // the pointer on its corner: the outline runs right and down
            HorizontalAlignment = HorizontalAlignment.Left,
            VerticalAlignment = VerticalAlignment.Top,
        };
        var host = new Border { Child = view };
        host.Measure(new Size(size * 3, size * 3));
        host.Arrange(new Rect(0, 0, size * 3, size * 3));
        host.UpdateLayout();

        var rendered = new RenderTargetBitmap(size * 3, size * 3, 96, 96, PixelFormats.Pbgra32);
        rendered.Render(host);
        var pixels = new byte[size * 3 * size * 3 * 4];
        rendered.CopyPixels(pixels, size * 3 * 4, 0);

        var outside = 0;
        for (var y = 0; y < size * 3; y++)
        {
            for (var x = 0; x < size * 3; x++)
            {
                if ((x >= size || y >= size) && pixels[(y * size * 3 + x) * 4 + 3] != 0)
                {
                    outside++;
                }
            }
        }
        Assert.Equal(0, outside);
    });
}
