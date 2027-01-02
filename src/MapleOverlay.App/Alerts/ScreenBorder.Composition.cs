using System.Numerics;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using MapleOverlay.App.Overlay;
using MapleOverlay.Core.Alerts;
using Windows.UI.Composition;

namespace MapleOverlay.App.Alerts;

// The screen glows that Windows moves (CompositionGlowWindow), from the same numbers as their WPF looks.
internal static partial class ScreenBorder
{
    /// <summary>
    /// How <paramref name="pattern"/> is made for <see cref="CompositionGlowWindow"/>, or null for one that only WPF draws.
    /// </summary>
    public static Func<CompositionStage, PixelRect, CompositionLook>? Composed(AlertColor color, ScreenGlowPattern pattern, bool repeat, double speed, int corners, int? barPercent = null, ScreenGlowArea area = ScreenGlowArea.Own) =>
        Composed(color, pattern, repeat, speed, corners, barPercent, ScreenGlowLimits.AreaOf(pattern, area) == ScreenGlowArea.Edges);

    private static Func<CompositionStage, PixelRect, CompositionLook>? Composed(AlertColor color, ScreenGlowPattern pattern, bool repeat, double speed, int corners, int? barPercent, bool edges) => pattern switch
    {
        ScreenGlowPattern.Rain => Parts(speed, parts => ComposedRain(parts, color, edges)),
        ScreenGlowPattern.Embers => Parts(speed, parts => ComposedEmbers(parts, color, edges)),
        ScreenGlowPattern.Aurora => Parts(speed, parts => ComposedAurora(parts, color, speed)),
        ScreenGlowPattern.SparkleEdge => Parts(speed, parts => ComposedSparkles(parts, color, edges)),
        ScreenGlowPattern.Scanline => Parts(speed, parts => ComposedScanline(parts, color)),
        ScreenGlowPattern.PetalFall => Parts(speed, parts => ComposedPetals(parts, color, edges)),
        ScreenGlowPattern.Fireflies => Parts(speed, parts => ComposedFireflies(parts, color, edges)),
        ScreenGlowPattern.Fireworks => Parts(speed, parts => ComposedFireworks(parts, color, edges)),
        ScreenGlowPattern.CinemaBars => Parts(speed, parts => ComposedCinemaBars(parts, color, (barPercent ?? ScreenGlowLimits.DefaultBarPercent) / 100.0, repeat)),
        ScreenGlowPattern.CornerBlooms => (stage, bounds) => ComposedBlooms(stage, bounds, color, repeat, speed is > 0 and <= 4 ? speed : 1, corners),
        ScreenGlowPattern.Sandstorm => (stage, bounds) => Sketches.ComposedSand(stage, bounds, color, speed is > 0 and <= 4 ? speed : 1, edges),
        _ when Sketches.Moved(color, pattern, corners, edges) is { } fill => (stage, bounds) => CompositionParts.Look(stage, bounds, speed, fill, Sketches.ScreenWidth),
        _ => null,
    };

    private static Func<CompositionStage, PixelRect, CompositionLook> Parts(double speed, Action<CompositionParts> fill) =>
        (stage, bounds) => CompositionParts.Look(stage, bounds, speed, fill);

    private static CompositionLook ComposedBlooms(CompositionStage stage, PixelRect bounds, AlertColor color, bool repeat, double speed, int corners)
    {
        var compositor = stage.Compositor;
        var look = new CompositionLook(compositor.CreateContainerVisual());
        try
        {
            var c = Color.FromRgb(color.R, color.G, color.B);
            var linear = look.Hold(compositor.CreateLinearEasingFunction());
            var fills = new[] { Blossom(c), Blossom(GlowVisuals.Lighten(c, 0.45)) };
            // One picture for each size, so an open blossom is shown pixel for pixel. The corners share them.
            var pictures = new Dictionary<(bool Light, double Radius), (CompositionSurfaceBrush Brush, int Side)>();
            var groups = new Dictionary<(bool Right, bool Bottom), Windows.UI.Composition.ContainerVisual>(); // the corners' blossoms don't reach each other
            foreach (var bloom in Blooms(bounds.Width, bounds.Height, corners))
            {
                if (!pictures.TryGetValue((bloom.Light, bloom.Radius), out var picture))
                {
                    var drawn = BlossomPicture(fills[bloom.Light ? 1 : 0], bloom.Radius);
                    picture = (look.Hold(compositor.CreateSurfaceBrush(look.Hold(stage.Upload(drawn)))), drawn.PixelWidth);
                    pictures.Add((bloom.Light, bloom.Radius), picture);
                }
                var flower = look.Hold(compositor.CreateSpriteVisual());
                flower.Brush = picture.Brush;
                flower.Size = new Vector2(picture.Side);
                flower.CenterPoint = new Vector3(picture.Side / 2f, picture.Side / 2f, 0);
                flower.Offset = new Vector3((float)bloom.At.X - picture.Side / 2f, (float)bloom.At.Y - picture.Side / 2f, 0);
                flower.Scale = Vector3.Zero; // until its turn comes
                var corner = (bloom.At.X > bounds.Width / 2.0, bloom.At.Y > bounds.Height / 2.0);
                if (!groups.TryGetValue(corner, out var group))
                {
                    groups.Add(corner, group = look.Group());
                }
                group.Children.InsertAtTop(flower);

                var (wait, length) = repeat ? (0, BloomSeconds) : (bloom.Delay * BloomSeconds, BloomOpening * BloomSeconds);
                Func<double, double> open = repeat ? p => BloomOpen(p, bloom.Delay) : p => (1 - Math.Cos(Math.PI * p)) / 2;
                Play("Scale", compositor.CreateVector3KeyFrameAnimation(), (a, p) => a.InsertKeyFrame((float)p, new Vector3((float)open(p), (float)open(p), 1), linear));
                Play("RotationAngleInDegrees", compositor.CreateScalarKeyFrameAnimation(), (a, p) => a.InsertKeyFrame((float)p, (float)(-80 * (1 - open(p))), linear));
                if (repeat)
                {
                    Play("Opacity", compositor.CreateScalarKeyFrameAnimation(), (a, p) => a.InsertKeyFrame((float)p, (float)BloomStrength(p), linear));
                }

                void Play<T>(string property, T animation, Action<T, double> keyFrame) where T : KeyFrameAnimation
                {
                    const int steps = 36; // as the WPF look's loops
                    for (var i = 0; i <= steps; i++)
                    {
                        keyFrame(animation, (double)i / steps);
                    }
                    animation.Duration = TimeSpan.FromSeconds(length / speed);
                    animation.DelayTime = TimeSpan.FromSeconds(wait / speed);
                    animation.IterationBehavior = repeat ? AnimationIterationBehavior.Forever : AnimationIterationBehavior.Count;
                    flower.StartAnimation(property, animation);
                    animation.Dispose(); // the visual has its own copy
                }
            }
            return look;
        }
        catch
        {
            look.Dispose();
            throw;
        }
    }

    /// <summary>An open blossom, with a pixel to spare all round so that it turns with soft edges.</summary>
    internal static BitmapSource BlossomPicture(Brush fill, double radius)
    {
        var side = 2 * ((int)Math.Ceiling(radius) + 1);
        var visual = new DrawingVisual();
        using (var x = visual.RenderOpen())
        {
            x.DrawEllipse(fill, null, new Point(side / 2.0, side / 2.0), radius, radius);
        }
        var picture = new RenderTargetBitmap(side, side, 96, 96, PixelFormats.Pbgra32);
        picture.Render(visual);
        return picture;
    }
}
