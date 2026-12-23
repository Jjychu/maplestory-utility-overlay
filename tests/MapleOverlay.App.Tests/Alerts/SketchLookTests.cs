using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using MapleOverlay.App.Alerts;
using MapleOverlay.App.Overlay;
using MapleOverlay.Core;
using MapleOverlay.Core.Alerts;
using Color = System.Windows.Media.Color;

namespace MapleOverlay.App.Tests.Alerts;

public class SketchLookTests
{
    public static TheoryData<ScreenGlowPattern> Screens => new(Enum.GetValues<ScreenGlowPattern>().Where(p => p is >= ScreenGlowPattern.BladeCuts && !ScreenGlowLimits.IsBasic(p))); // the plain glows aren't sketches

    [Theory]
    [MemberData(nameof(Screens))]
    public void Each_drawn_screen_look_paints_something_and_stops(ScreenGlowPattern pattern)
    {
        StaThread.Run(() =>
        {
            var root = ScreenBorder.Build(AlertColor.DefaultGlow, pattern);
            var sketch = root.Children.OfType<SketchElement>().Single();
            Assert.True(AlertAnimations.AnyAnimated(root));

            AlertAnimations.Stop(root);
            Assert.False(AlertAnimations.AnyAnimated(root));

            sketch.Time = 1.5;
            Assert.True(Painted(root, 640, 360) > 200);
        });
    }

    [Theory]
    [InlineData(GlowStyle.BladeCuts)]
    [InlineData(GlowStyle.Constellation)]
    [InlineData(GlowStyle.ConstellationDrift)]
    [InlineData(GlowStyle.BladeFlurry)]
    [InlineData(GlowStyle.SpeedLines)]
    [InlineData(GlowStyle.FrozenOver)]
    [InlineData(GlowStyle.ClashingSteel)]
    [InlineData(GlowStyle.Vortex)]
    [InlineData(GlowStyle.ChaosBurst)]
    [InlineData(GlowStyle.InkCircle)]
    [InlineData(GlowStyle.CollapsingStar)]
    [InlineData(GlowStyle.SpellCircle)]
    public void Each_drawn_icon_look_paints_round_the_cell(GlowStyle style)
    {
        StaThread.Run(() =>
        {
            var cell = new ClientRect(100, 100, 40, 40);
            var glow = GlowLayout.For(new PixelRect(0, 0, 1280, 720), cell, style)!.Value;
            var visual = (SketchElement)FlashService.BuildVisual(style, AlertColor.DefaultGlow, glow, cell, 1);
            AlertAnimations.Stop(visual);
            visual.Time = 1.2;

            Assert.True(Painted(visual, glow.Bounds.Width, glow.Bounds.Height) > 50);
        });
    }

    private static int Painted(FrameworkElement element, int width, int height)
    {
        element.Measure(new System.Windows.Size(width, height));
        element.Arrange(new Rect(0, 0, width, height));
        element.UpdateLayout();
        var picture = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32);
        picture.Render(element);
        var pixels = new byte[width * height * 4];
        picture.CopyPixels(pixels, width * 4, 0);
        return Enumerable.Range(0, width * height).Count(i => pixels[i * 4 + 3] > 40);
    }
}
