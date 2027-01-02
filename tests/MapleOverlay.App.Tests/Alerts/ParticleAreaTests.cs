using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using MapleOverlay.App.Alerts;
using MapleOverlay.App.Overlay;
using MapleOverlay.App.Tests.Pipeline;
using MapleOverlay.Core.Alerts;
using Point = System.Windows.Point;
using Size = System.Windows.Size;

namespace MapleOverlay.App.Tests.Alerts;

/// <summary>"Whole Screen" and "Edges" of the particle glows.</summary>
public class ParticleAreaTests
{
    private static readonly AlertColor Color = new(0xFF, 0xD2, 0x4A);

    private const double W = 1280, H = 720;

    /// <summary>The sums are those of the layouts from before the place could be picked: they must not move.</summary>
    [Fact]
    public void Where_nothing_is_picked_every_particle_is_where_it_was()
    {
        Assert.Equal(49747.25034899229, ScreenBorder.RainStreaks(W, H, false).Sum(s => s.Left + s.Length + s.Seconds + s.Offset), 1e-6);
        Assert.Equal(24130.817629223417, ScreenBorder.EmberSparks(W, false).Sum(s => s.Left + s.Size + s.Seconds + s.Offset), 1e-6);
        Assert.Equal(41560.18431913294, ScreenBorder.DriftingPetals(W, H, false).Sum(s => s.X + s.Lean + s.Size + s.Seconds + s.Offset), 1e-6);
        Assert.Equal(34858.09661116492, ScreenBorder.FireflyDots(W, H, true).Sum(s => s.X + s.Y + s.Size + s.A + s.B + s.Seconds), 1e-6);
        Assert.Equal(47164.55978932091, ScreenBorder.SparkleStars(W, H, true).Sum(s => s.X + s.Y + s.Radius + s.Seconds + s.Offset), 1e-6);
        Assert.Equal(new Point(0.14, 0.22), ScreenBorder.FireworkCentres(false)[0]);
    }

    [Fact]
    public void Along_the_edges_what_falls_or_rises_keeps_to_both_side_strips()
    {
        const double strip = W * ScreenBorder.StripShare;
        foreach (var across in new[]
        {
            ScreenBorder.RainStreaks(W, H, true).Select(s => s.Left).ToList(),
            ScreenBorder.EmberSparks(W, true).Select(s => s.Left).ToList(),
            ScreenBorder.DriftingPetals(W, H, true).Select(p => p.X).ToList(),
            ScreenBorder.DriftingPetals(W, H, true).Select(p => p.X + p.Lean).ToList(), // where it lands
        })
        {
            Assert.All(across, x => Assert.True(x is >= 0 and <= W && (x <= strip * 1.2 || x >= W - strip * 1.2), $"{x} is in the middle"));
            Assert.Contains(across, x => x < strip);
            Assert.Contains(across, x => x > W - strip);
        }
        Assert.All(ScreenBorder.FireworkCentres(true), c => Assert.True(Math.Min(Math.Min(c.X, 1 - c.X), Math.Min(c.Y, 1 - c.Y)) <= 0.1));
        Assert.Equal(ScreenBorder.FireworkCount, ScreenBorder.FireworkCentres(true).Length);
    }

    [Fact]
    public void Over_the_whole_screen_every_part_of_it_has_some()
    {
        foreach (var places in new[]
        {
            ScreenBorder.FireflyDots(W, H, false).Select(d => (d.X, d.Y)).ToList(),
            ScreenBorder.SparkleStars(W, H, false).Select(s => (s.X, s.Y)).ToList(),
        })
        {
            Assert.All(places, p => Assert.True(p.X is >= 0 and <= W && p.Y is >= 0 and <= H));
            Assert.Equal(12, places.Select(p => ((int)(p.X / W * 4), (int)(p.Y / H * 3))).Distinct().Count());
        }
    }

    [Theory]
    [InlineData(ScreenGlowPattern.Rain, ScreenBorder.RainCount, ScreenBorder.RainEdgeCount)]
    [InlineData(ScreenGlowPattern.Embers, ScreenBorder.EmberCount, ScreenBorder.EmberEdgeCount)]
    [InlineData(ScreenGlowPattern.PetalFall, ScreenBorder.ScreenPetalCount, ScreenBorder.EdgePetalCount)]
    [InlineData(ScreenGlowPattern.Fireworks, ScreenBorder.FireworkCount * ScreenBorder.FireworkSparks, ScreenBorder.FireworkCount * ScreenBorder.FireworkSparks)]
    [InlineData(ScreenGlowPattern.SparkleEdge, ScreenBorder.StarScreenCount, ScreenBorder.StarCount)]
    [InlineData(ScreenGlowPattern.Fireflies, ScreenBorder.FireflyScreenCount, ScreenBorder.FireflyCount)]
    public void Both_places_are_drawn_by_WPF_and_by_Windows(ScreenGlowPattern pattern, int whole, int edges) => StaThread.Run(() =>
    {
        foreach (var (area, pieces) in new[] { (ScreenGlowArea.WholeScreen, whole), (ScreenGlowArea.Edges, edges) })
        {
            var root = ScreenBorder.Build(Color, pattern, area: area);
            root.Measure(new Size(W, H));
            root.Arrange(new Rect(0, 0, W, H));
            root.UpdateLayout();
            Assert.Equal(pieces, root.Children.OfType<Canvas>().Single().Children.Count);

            var window = new CompositionGlowWindow(
                new PixelRect(-30000, -30000, 640, 360), ScreenBorder.Composed(Color, pattern, false, 1, (int)ScreenCorners.All, area: area)!);
            Assert.True(window.IsVisible);
            window.Close();
        }
    });

    [Fact]
    public void Windows_shows_sand_along_the_edges() => StaThread.Run(() =>
    {
        var window = new CompositionGlowWindow(
            new PixelRect(-30000, -30000, 640, 360), ScreenBorder.Composed(Color, ScreenGlowPattern.Sandstorm, false, 1, (int)ScreenCorners.All, area: ScreenGlowArea.Edges)!);
        Assert.True(window.IsVisible);
        window.Close();
    });

    [Fact]
    public void Along_the_edges_sand_flies_level_at_the_top_and_the_bottom()
    {
        Assert.InRange(Sketches.EdgeClumps.Length, 15, 25);
        foreach (var clump in Sketches.EdgeClumps)
        {
            var path = clump.LevelPath(H).ToList();
            Assert.All(path.Zip(path.Skip(1)), s => Assert.True((float)s.First.At < (float)s.Second.At));
            Assert.All(path, p => Assert.True(p.Py is > 150 and < 210 or > H - 20 and < H + 40, $"clump {clump.Number} at {p.Py}"));
        }
        Assert.Contains(Sketches.EdgeClumps, c => c.Level(H) < H / 2);
        Assert.Contains(Sketches.EdgeClumps, c => c.Level(H) > H / 2);
    }

    /// <summary>Sand, petals, birds and ice: nothing of them in the middle, as much as ever near the edge.</summary>
    [Theory]
    [InlineData(ScreenGlowPattern.Sandstorm)]
    [InlineData(ScreenGlowPattern.PetalGust)]
    [InlineData(ScreenGlowPattern.RavenFlock)]
    [InlineData(ScreenGlowPattern.DiamondDust)]
    public void What_is_drawn_again_every_frame_leaves_the_middle_clear_along_the_edges(ScreenGlowPattern pattern) => StaThread.Run(() =>
    {
        Assert.True(Middle(ScreenGlowArea.Own) > 0);
        Assert.Equal(0, Middle(ScreenGlowArea.Edges));

        int Middle(ScreenGlowArea area)
        {
            var root = ScreenBorder.Build(Color, pattern, area: area);
            root.Measure(new Size(W, H));
            root.Arrange(new Rect(0, 0, W, H));
            root.UpdateLayout();
            AlertAnimations.Stop(root);
            root.Children.OfType<SketchElement>().Single().Time = 2.5;
            root.UpdateLayout();
            var picture = new RenderTargetBitmap((int)W, (int)H, 96, 96, PixelFormats.Pbgra32);
            picture.Render(root);
            var pixels = new byte[640 * 300 * 4];
            picture.CopyPixels(new Int32Rect(320, 210, 640, 300), pixels, 640 * 4, 0);
            return pixels.Where((_, i) => i % 4 == 3).Count(a => a > 0);
        }
    });

    /// <summary>Opt-in (MAPLEOVERLAY_RENDER_DIR): draws both places of each particle glow over a fight, in a window off screen.</summary>
    [Theory]
    [InlineData(ScreenGlowPattern.Rain)]
    [InlineData(ScreenGlowPattern.Embers)]
    [InlineData(ScreenGlowPattern.PetalFall)]
    [InlineData(ScreenGlowPattern.Fireworks)]
    [InlineData(ScreenGlowPattern.SparkleEdge)]
    [InlineData(ScreenGlowPattern.Fireflies)]
    [InlineData(ScreenGlowPattern.Sandstorm)]
    [InlineData(ScreenGlowPattern.PetalGust)]
    [InlineData(ScreenGlowPattern.RavenFlock)]
    [InlineData(ScreenGlowPattern.DiamondDust)]
    public void Pictures(ScreenGlowPattern pattern)
    {
        if (Environment.GetEnvironmentVariable("MAPLEOVERLAY_RENDER_DIR") is not { Length: > 0 } folder)
        {
            return;
        }
        StaThread.Run(() =>
        {
            var fight = new BitmapImage(new Uri(RepoFiles.Screenshot("03_720p_boss-bar_buff-timers.png")));
            foreach (var area in new[] { ScreenGlowArea.WholeScreen, ScreenGlowArea.Edges })
            {
                var sketch = pattern >= ScreenGlowPattern.BladeCuts;
                var glow = ScreenBorder.Build(Color, pattern, area: area);
                var root = new Grid
                {
                    Width = 1280, Height = 720, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top,
                    Background = Brushes.Black, Children = { new Image { Source = fight, Stretch = Stretch.Fill, Opacity = 0.4 }, glow },
                };
                var window = new AlertWindow { Content = root };
                var place = new PixelRect(-30000, -30000, 3840, 2160); // room for it at up to 300% display scaling
                window.PlaceInPixels(place);
                window.Show();
                window.PlaceInPixels(place);
                Wait(sketch ? 100 : 1200);
                if (sketch)
                {
                    AlertAnimations.Stop(glow);
                    glow.Children.OfType<SketchElement>().Single().Time = 2.5;
                    Wait(50);
                }
                var picture = new RenderTargetBitmap(1280, 720, 96, 96, PixelFormats.Pbgra32);
                picture.Render(root);
                window.Close();
                using var file = File.Create(Path.Combine(folder, $"{pattern}-{area}.png"));
                new PngBitmapEncoder { Frames = { BitmapFrame.Create(picture) } }.Save(file);
            }
        });
    }

    private static void Wait(int milliseconds)
    {
        var frame = new DispatcherFrame();
        var timer = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromMilliseconds(milliseconds) };
        timer.Tick += (_, _) =>
        {
            timer.Stop();
            frame.Continue = false;
        };
        timer.Start();
        Dispatcher.PushFrame(frame);
    }
}
