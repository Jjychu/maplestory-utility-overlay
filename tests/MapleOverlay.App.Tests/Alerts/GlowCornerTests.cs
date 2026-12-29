using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using MapleOverlay.App.Alerts;
using MapleOverlay.App.Overlay;
using MapleOverlay.Core;
using MapleOverlay.Core.Alerts;

namespace MapleOverlay.App.Tests.Alerts;

public class GlowCornerTests
{
    [Theory]
    [InlineData(GlowStyle.NeonFlicker, 32)]
    [InlineData(GlowStyle.NeonFlicker, 48)]
    [InlineData(GlowStyle.ShineSweep, 32)]
    [InlineData(GlowStyle.ShineSweep, 48)]
    [InlineData(GlowStyle.Sparkle, 48)]
    [InlineData(GlowStyle.ThinRipples, 48)]
    public void The_ring_on_the_icon_covers_the_icons_corners(GlowStyle style, int size) => StaThread.Run(() =>
    {
        var target = new ClientRect(200, 200, size, size);
        var glow = GlowLayout.For(new PixelRect(0, 0, 2560, 1440), target, style)!.Value;
        var (width, height) = (glow.Bounds.Width, glow.Bounds.Height);
        var host = new Grid { Width = width, Height = height };
        host.Children.Add(FlashService.BuildVisual(style, new AlertColor(255, 208, 30), glow, target, 1));
        host.Measure(new Size(width, height));
        host.Arrange(new Rect(0, 0, width, height));
        var picture = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32);
        picture.Render(host);
        var pixels = new byte[width * height * 4];
        picture.CopyPixels(pixels, width * 4, 0);

        // Just inside each of the icon's own rounded corners, on the diagonal.
        var near = glow.Spread + (int)Math.Ceiling(size * GlowVisuals.IconCornerShare * (1 - 1 / Math.Sqrt(2)));
        var far = 2 * glow.Spread + size - 1 - near;
        foreach (var (x, y) in new[] { (near, near), (far, near), (near, far), (far, far) })
        {
            Assert.InRange(pixels[(y * width + x) * 4 + 3], 150, 255);
        }
    });
}
