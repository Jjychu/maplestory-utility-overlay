using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using MapleOverlay.App.Alerts;
using MapleOverlay.App.Overlay;
using MapleOverlay.Core;
using MapleOverlay.Core.Alerts;

namespace MapleOverlay.App.Tests.Alerts;

/// <summary>The glows shown as one still picture that Windows fades. The windows are placed far off screen.</summary>
public class StillGlowWindowTests
{
    private static readonly PixelRect OffScreen = new(-30000, -30000, 300, 200);
    private static readonly AlertColor Color = new(0xA0, 0x60, 0xFF);

    private static FrameworkElement Edges(double scale) => ScreenBorder.Build(Color);

    [Fact]
    public void The_window_is_click_through_on_top_and_never_activated() => StaThread.Run(() =>
    {
        var window = new StillGlowWindow(OffScreen, Edges);
        var style = NativeMethods.GetExtendedStyle(window.Handle);
        foreach (var bit in new[]
        {
            NativeMethods.WS_EX_LAYERED, NativeMethods.WS_EX_TRANSPARENT, NativeMethods.WS_EX_NOACTIVATE,
            NativeMethods.WS_EX_TOOLWINDOW, NativeMethods.WS_EX_TOPMOST,
        })
        {
            Assert.NotEqual(0, style & bit);
        }
        Assert.Equal(0, style & NativeMethods.WS_EX_APPWINDOW);
        Assert.NotEqual(window.Handle, NativeMethods.GetForegroundWindow());
        Assert.True(window.IsVisible);
        window.Close();
    });

    [Fact]
    public void It_follows_the_game_window_and_is_drawn_again_only_for_a_new_size() => StaThread.Run(() =>
    {
        var drawn = 0;
        var window = new StillGlowWindow(OffScreen, scale =>
        {
            drawn++;
            return Edges(scale);
        });
        Assert.Equal(OffScreen, NativeMethods.GetWindowBounds(window.Handle));

        var moved = OffScreen with { X = -29000 };
        window.PlaceInPixels(moved);
        Assert.Equal((moved, 1), (NativeMethods.GetWindowBounds(window.Handle), drawn));

        var resized = moved with { Width = 400, Height = 300 };
        window.PlaceInPixels(resized);
        Assert.Equal((resized, 2), (NativeMethods.GetWindowBounds(window.Handle), drawn));
        window.Close();
    });

    [Fact]
    public void Closing_it_says_so_once_and_it_can_still_be_told_to_move_or_fade() => StaThread.Run(() =>
    {
        var window = new StillGlowWindow(OffScreen, Edges);
        var closed = 0;
        window.Closed += (_, _) => closed++;
        window.Fade(new DoubleAnimation(0, 1, TimeSpan.FromSeconds(5)));

        window.Close();
        window.Close();
        window.PlaceInPixels(OffScreen);
        window.Fade(new DoubleAnimation(1, 0, TimeSpan.Zero));

        Assert.Equal((1, false), (closed, window.IsVisible));
    });

    [Fact]
    public void Its_strength_follows_the_animation_with_no_other_window_open() => StaThread.Run(() =>
    {
        var window = new StillGlowWindow(OffScreen, Edges);
        Assert.Equal(0, window.Alpha); // not seen before it is faded in
        var levels = new List<byte>();
        var done = new DispatcherFrame();
        var watch = new DispatcherTimer(DispatcherPriority.Normal) { Interval = TimeSpan.FromMilliseconds(10) };
        watch.Tick += (_, _) => levels.Add(window.Alpha);
        var giveUp = new DispatcherTimer(DispatcherPriority.Normal) { Interval = TimeSpan.FromSeconds(10) };
        giveUp.Tick += (_, _) => done.Continue = false;
        var up = new DoubleAnimation(0, 0.7, TimeSpan.FromMilliseconds(400));
        var completed = false;
        up.Completed += (_, _) =>
        {
            completed = true;
            done.Continue = false;
        };
        watch.Start();
        giveUp.Start();
        window.Fade(up);

        Dispatcher.PushFrame(done);

        Assert.True(completed);
        Assert.Equal((byte)Math.Round(0.7 * 255), window.Alpha);
        Assert.Contains(levels, a => a is > 0 and < 170); // on its way up
        Assert.Equal(levels.Order(), levels);
        window.Close();
    });

    [Fact]
    public void Only_the_looks_in_which_nothing_moves_are_still() => StaThread.Run(() =>
    {
        var cell = new ClientRect(100, 100, 40, 40);
        foreach (var (style, _) in GlowStyles.All)
        {
            var glow = GlowLayout.For(new PixelRect(0, 0, 1280, 720), cell, style)!.Value;
            var visual = FlashService.BuildVisual(style, Color, glow, cell, 1);
            Assert.True(FlashService.IsStill(style) != AnyAnimated(visual), style.ToString());
        }
        foreach (var pattern in Enum.GetValues<ScreenGlowPattern>())
        {
            var root = ScreenBorder.Build(Color, pattern);
            root.Measure(new Size(1280, 720));
            root.Arrange(new Rect(0, 0, 1280, 720));
            root.UpdateLayout();
            Assert.True(ScreenBorder.IsStill(pattern) != AnyAnimated(root), pattern.ToString());
        }

        // Also the radar's turning, which AlertAnimations doesn't look for.
        static bool AnyAnimated(DependencyObject root) => AlertAnimations.AnyAnimated(root)
            || root is UIElement { RenderTransform.HasAnimatedProperties: true }
            || LogicalTreeHelper.GetChildren(root).OfType<DependencyObject>().Any(AnyAnimated);
    });

    [Theory]
    [InlineData(1)]
    [InlineData(1.5)]
    public void The_picture_fills_the_window_at_any_display_scaling(double scale) => StaThread.Run(() =>
    {
        var picture = StillGlowWindow.Picture(Edges, 300, 200, scale);

        Assert.Equal((300, 200), (picture.PixelWidth, picture.PixelHeight));
        var pixels = new byte[300 * 200 * 4];
        picture.CopyPixels(pixels, 300 * 4, 0);
        byte Alpha(int x, int y) => pixels[(y * 300 + x) * 4 + 3];
        Assert.All(new[] { Alpha(0, 100), Alpha(299, 100), Alpha(150, 0), Alpha(150, 199) }, a => Assert.InRange(a, 200, 255));
        Assert.Equal(0, Alpha(150, 100)); // the middle is clear
    });

    /// <summary>A see-through ring lets its own shadow show through; a picture faded as a whole would not.</summary>
    [Fact]
    public void A_moving_glows_unchanging_ring_is_a_picture_with_its_opacity_drawn_in() => StaThread.Run(() =>
    {
        var cell = new ClientRect(100, 100, 45, 45);
        var glow = GlowLayout.For(new PixelRect(0, 0, 1280, 720), cell, GlowStyle.ScanLine)!.Value;

        var visual = (Canvas)FlashService.BuildVisual(GlowStyle.ScanLine, Color, glow, cell, 1.5);

        var ring = Assert.IsType<Image>(visual.Children[0]);
        Assert.Equal(1, ring.Opacity);
        var picture = Assert.IsAssignableFrom<System.Windows.Media.Imaging.BitmapSource>(ring.Source);
        Assert.Equal((glow.Bounds.Width, glow.Bounds.Height), (picture.PixelWidth, picture.PixelHeight)); // one to one on screen
        Assert.Equal(glow.Bounds.Width / 1.5, ring.Width, 6);
    });
}
