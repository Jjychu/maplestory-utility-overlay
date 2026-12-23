using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using MapleOverlay.App.Alerts;
using MapleOverlay.Core.Alerts;
using MapleOverlay.TestSupport;

namespace MapleOverlay.App.Tests.Alerts;

public class PlainFrameTests
{
    private const int Width = 320, Height = 180;

    /// <summary>The picture's see-throughness at a pixel.</summary>
    private static byte AlphaAt(FrameworkElement root, int x, int y)
    {
        root.Measure(new Size(Width, Height));
        root.Arrange(new Rect(0, 0, Width, Height));
        root.UpdateLayout();
        var picture = new RenderTargetBitmap(Width, Height, 96, 96, PixelFormats.Pbgra32);
        picture.Render(root);
        var pixel = new byte[4];
        picture.CopyPixels(new Int32Rect(x, y, 1, 1), pixel, 4, 0);
        return pixel[3];
    }

    [Theory]
    [InlineData(ScreenGlowPattern.Edges)]
    [InlineData(ScreenGlowPattern.SolidFrame)]
    public void Only_the_picked_sides_are_drawn(ScreenGlowPattern pattern) => StaThread.Run(() =>
    {
        var root = ScreenBorder.Build(AlertColor.DefaultGlow, pattern, sides: (int)ScreenSides.Top);

        Assert.True(AlphaAt(root, Width / 2, 0) > 0);
        Assert.Equal(0, AlphaAt(root, Width / 2, Height - 1));
        Assert.Equal(0, AlphaAt(root, 0, Height / 2));
    });

    [Theory]
    [InlineData(ScreenGlowPattern.Edges)]
    [InlineData(ScreenGlowPattern.Vignette)]
    [InlineData(ScreenGlowPattern.SolidFrame)]
    [InlineData(ScreenGlowPattern.NeonFrame)]
    [InlineData(ScreenGlowPattern.CornerMarks)]
    public void A_bigger_size_reaches_further_in(ScreenGlowPattern pattern) => StaThread.Run(() =>
    {
        // A point just inside the top left, which a thin one leaves clear and a thick one covers.
        var (x, y) = pattern switch
        {
            ScreenGlowPattern.Edges => (Width / 2, 40),
            ScreenGlowPattern.Vignette => (Width / 2, 50),
            _ => (20, 6),
        };
        var thin = AlphaAt(ScreenBorder.Build(AlertColor.DefaultGlow, pattern, sizePercent: 25), x, y);
        var thick = AlphaAt(ScreenBorder.Build(AlertColor.DefaultGlow, pattern, sizePercent: 250), x, y);

        Assert.True(thick > thin, $"{pattern}: {thin} then {thick}");
    });

    [Fact]
    public void Corner_marks_are_drawn_only_in_the_picked_corners() => StaThread.Run(() =>
    {
        var root = ScreenBorder.Build(AlertColor.DefaultGlow, ScreenGlowPattern.CornerMarks, corners: (int)ScreenCorners.TopLeft);

        Assert.True(AlphaAt(root, 2, 2) > 0);
        Assert.Equal(0, AlphaAt(root, Width - 3, Height - 3));
    });
}
