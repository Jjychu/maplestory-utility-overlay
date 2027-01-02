using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using MapleOverlay.App.Alerts;
using MapleOverlay.App.Overlay;
using MapleOverlay.Core;
using MapleOverlay.Core.Alerts;
using Color = System.Windows.Media.Color;

namespace MapleOverlay.App.Tests.Alerts;

/// <summary>The glows round an icon that Windows moves. The windows are placed far off screen, except for the opt-in pictures.</summary>
public class CompositionIconGlowTests
{
    private static readonly AlertColor Gold = new(0xFF, 0xD7, 0x00);

    private static readonly GlowStyle[] Moved =
    [
        GlowStyle.Radiate, GlowStyle.Orbit, GlowStyle.OrbitTwin, GlowStyle.ShineSweep, GlowStyle.ThinRipples, GlowStyle.Sparkle, GlowStyle.NeonFlicker,
        GlowStyle.ConfettiBurst, GlowStyle.FallingPetals, GlowStyle.Butterfly, GlowStyle.BladeFlurry, GlowStyle.ClashingSteel, GlowStyle.Vortex,
        GlowStyle.CollapsingStar, GlowStyle.SpellCircle,
    ];

    public static TheoryData<GlowStyle> Styles() => new(Moved);

    [Fact]
    public void Windows_moves_these_styles_and_WPF_draws_the_others()
    {
        var target = new ClientRect(0, 0, 56, 56);
        var composed = Enum.GetValues<GlowStyle>()
            .Where(s => GlowVisuals.Composed(s, Gold, GlowLayout.For(new PixelRect(0, 0, 1280, 720), target, s)!.Value, target) is not null);
        Assert.Equal(Moved.Order(), composed.Order());
    }

    [Theory]
    [MemberData(nameof(Styles))]
    public void It_opens_round_cells_of_every_size_and_shape_at_every_speed(GlowStyle style) => StaThread.Run(() =>
    {
        foreach (var (width, height) in new[] { (8, 8), (32, 32), (56, 40), (30, 64), (200, 200) })
        foreach (var speed in new[] { 0.25, 1, 3 })
        {
            var target = new ClientRect(10, 10, width, height);
            var glow = GlowLayout.For(new PixelRect(-30000, -30000, 1280, 720), target, style)!.Value;
            var window = new CompositionGlowWindow(glow.Bounds, GlowVisuals.Composed(style, Gold, glow, target, speed)!);
            Assert.Equal(glow.Bounds, NativeMethods.GetWindowBounds(window.Handle));
            Assert.NotEqual(0, NativeMethods.GetExtendedStyle(window.Handle) & NativeMethods.WS_EX_TRANSPARENT);
            window.Close();
            Assert.False(window.HoldsLook);
        }
    });

    /// <summary>These two burst outwards: they once went past the window, where they were cut off in a straight line.</summary>
    [Theory]
    [InlineData(GlowStyle.SpellCircle)]
    [InlineData(GlowStyle.CollapsingStar)]
    public void A_burst_ends_inside_the_preview_and_the_window(GlowStyle style) => StaThread.Run(() =>
    {
        const int cell = 40, margin = 60, side = cell + 2 * margin; // more room than it has in either
        for (var t = 0.0; t < 3; t += 0.05)
        {
            var visual = new DrawingVisual();
            using (var x = visual.RenderOpen())
            {
                Sketches.DrawIcon(x, style, Gold, cell, margin, t);
            }
            var picture = new RenderTargetBitmap(side, side, 96, 96, PixelFormats.Pbgra32);
            picture.Render(visual);
            var pixels = new byte[side * side * 4];
            picture.CopyPixels(pixels, side * 4, 0);
            for (var i = 0; i < side * side; i++)
            {
                var far = Math.Max(Math.Abs(i % side + 0.5 - side / 2.0), Math.Abs(i / side + 0.5 - side / 2.0));
                Assert.True(far < 45 || pixels[i * 4 + 3] < 40, $"{t:0.00} s: strength {pixels[i * 4 + 3]} at {far} pixels from the middle");
            }
        }
    });

    [Fact]
    public void Only_a_style_with_an_end_that_plays_once_comes_to_rest() => StaThread.Run(() =>
    {
        var target = new ClientRect(400, 300, 56, 56);
        foreach (var style in Moved)
        foreach (var once in new[] { false, true })
        {
            var glow = GlowLayout.For(new PixelRect(0, 0, 1280, 720), target, style)!.Value;
            var window = new CompositionGlowWindow(glow.Bounds, GlowVisuals.Composed(style, Gold, glow, target, once: once)!);
            Assert.True(window.GoesOn == !(once && GlowStyles.CanPlayOnce(style)), $"{style}, once: {once}");
            window.Close();
        }
    });

    /// <summary>What the preview and the fallback hold: the glow round the edge at full strength, and nothing else of the burst.</summary>
    [Theory]
    [InlineData(GlowStyle.SpellCircle)]
    [InlineData(GlowStyle.CollapsingStar)]
    public void A_look_that_plays_once_ends_on_the_ready_glow(GlowStyle style) => StaThread.Run(() =>
    {
        const int cell = 40, margin = 20, side = cell + 2 * margin;
        byte[] At(double t, bool once)
        {
            var visual = new DrawingVisual();
            using (var x = visual.RenderOpen())
            {
                Sketches.DrawIcon(x, style, Gold, cell, margin, t, once);
            }
            var picture = new RenderTargetBitmap(side, side, 96, 96, PixelFormats.Pbgra32);
            picture.Render(visual);
            var pixels = new byte[side * side * 4];
            picture.CopyPixels(pixels, side * 4, 0);
            return pixels;
        }
        int Ring(byte[] pixels) => pixels[((margin - 2) * side + side / 2) * 4 + 3];
        Assert.True(Ring(At(2.999, true)) > 200);
        Assert.True(Ring(At(2.999, false)) < 20); // the loop has faded, to start over
        Assert.Equal(At(2.8, true), At(2.999, true));
    });

    /// <summary>What is held has to be something to see, and the same as a moment before: nothing is cut off half way.</summary>
    [Theory]
    [InlineData(GlowStyle.FrozenOver)]
    [InlineData(GlowStyle.ChaosBurst)]
    [InlineData(GlowStyle.InkCircle)]
    [InlineData(GlowStyle.Vortex)]
    public void A_look_that_plays_once_is_at_rest_when_it_holds(GlowStyle style) => StaThread.Run(() =>
    {
        const int cell = 40, margin = 24, side = cell + 2 * margin;
        byte[] At(double t)
        {
            var visual = new DrawingVisual();
            using (var x = visual.RenderOpen())
            {
                Sketches.DrawIcon(x, style, Gold, cell, margin, t, once: true);
            }
            var picture = new RenderTargetBitmap(side, side, 96, 96, PixelFormats.Pbgra32);
            picture.Render(visual);
            var pixels = new byte[side * side * 4];
            picture.CopyPixels(pixels, side * 4, 0);
            return pixels;
        }
        var (before, held) = (At(Sketches.LastMoment(style) - 0.1), At(Sketches.LastMoment(style)));
        Assert.True(held.Where((_, i) => i % 4 == 3).Count(a => a > 150) > 60);
        Assert.True(before.Zip(held, (a, b) => Math.Abs(a - b)).Max() <= 8, $"{before.Zip(held, (a, b) => Math.Abs(a - b)).Max()} apart");
    });

    /// <summary>Opt-in, as <see cref="Pictures"/>: the styles that can play once, doing so. From 3.3 s on they have to look the same.</summary>
    [Fact]
    public void Play_once_pictures() => Save([.. GlowStyles.All.Select(s => s.Style).Where(s => GlowStyles.CanPlayOnce(s))], once: true);

    /// <summary>
    /// Opt-in (MAPLEOVERLAY_RENDER_DIR): shows every style round an icon in the corner of the primary screen for about 6 s, by WPF in
    /// one row and by Windows in the row under it, and saves what the screen shows, twice as large.
    /// </summary>
    [Fact]
    public void Pictures() => Save(Moved, once: false);

    private static void Save(GlowStyle[] styles, bool once)
    {
        if (Environment.GetEnvironmentVariable("MAPLEOVERLAY_RENDER_DIR") is not { Length: > 0 } folder)
        {
            return;
        }
        StaThread.Run(() =>
        {
            const int columns = 8, apart = 150, cell = 56, inset = (apart - cell) / 2;
            var rows = (styles.Length + columns - 1) / columns * 2;
            var place = new PixelRect(0, 0, columns * apart, rows * apart);
            var canvas = new Canvas();
            var behind = new AlertWindow { Background = new SolidColorBrush(Color.FromRgb(20, 30, 50)), Content = canvas };
            behind.PlaceInPixels(place);
            behind.Show();
            behind.PlaceInPixels(place);
            var scale = behind.PixelScale;
            var windows = new List<IGlowWindow>();
            for (var i = 0; i < styles.Length; i++)
            foreach (var composed in new[] { false, true })
            {
                var target = new ClientRect(i % columns * apart + inset, (i / columns * 2 + (composed ? 1 : 0)) * apart + inset, cell, cell);
                var icon = new Border { Width = cell / scale, Height = cell / scale, Background = new SolidColorBrush(Color.FromRgb(70, 90, 130)), CornerRadius = new CornerRadius(5) };
                Canvas.SetLeft(icon, target.X / scale);
                Canvas.SetTop(icon, target.Y / scale);
                canvas.Children.Add(icon);
                var glow = GlowLayout.For(place, target, styles[i])!.Value;
                if (composed)
                {
                    if (GlowVisuals.Composed(styles[i], Gold, glow, target, once: once) is { } moved) // else WPF draws it in game too
                    {
                        windows.Add(new CompositionGlowWindow(glow.Bounds, moved));
                    }
                }
                else
                {
                    var live = new LiveGlowWindow { Content = FlashService.BuildVisual(styles[i], Gold, glow, target, scale, once: once) };
                    live.PlaceInPixels(glow.Bounds);
                    live.Show();
                    live.PlaceInPixels(glow.Bounds);
                    windows.Add(live);
                }
            }
            foreach (var window in windows)
            {
                window.Fade(new DoubleAnimation(0.9, 0.9, TimeSpan.FromMilliseconds(1)));
            }
            var clock = System.Diagnostics.Stopwatch.StartNew();
            foreach (var moment in new[] { 150, 500, 1100, 1700, 2150, 2400, 3300, 5300 })
            {
                CompositionGlowWindowTests.Wait((int)Math.Max(1, moment - clock.ElapsedMilliseconds));
                var shot = new TransformedBitmap(CompositionGlowWindowTests.Shot(place), new ScaleTransform(1.6, 1.6));
                using var file = File.Create(Path.Combine(folder, $"{(once ? "once" : "icons")}-{moment}.png"));
                var png = new PngBitmapEncoder { Frames = { BitmapFrame.Create(shot) } };
                png.Save(file);
            }
            foreach (var window in windows)
            {
                window.Close();
            }
            behind.Close();
        });
    }
}
