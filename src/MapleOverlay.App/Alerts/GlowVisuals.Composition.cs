using System.Numerics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Shapes;
using MapleOverlay.App.Overlay;
using MapleOverlay.Core;
using MapleOverlay.Core.Alerts;
using Windows.UI.Composition;
using Path = System.Windows.Shapes.Path;

namespace MapleOverlay.App.Alerts;

// The icon glows made of parts that Windows moves (CompositionParts). Each is laid out as its WPF look, which stays as the fallback and the preview.
internal static partial class GlowVisuals
{
    /// <summary>What makes <paramref name="style"/> for <see cref="CompositionGlowWindow"/>, or null if only WPF draws it.</summary>
    /// <param name="once">Play once, then hold, if the style can (<see cref="GlowStyles.CanPlayOnce"/>).</param>
    public static Func<CompositionStage, PixelRect, CompositionLook>? Composed(GlowStyle style, AlertColor color, GlowGeometry glow, ClientRect target, double speed = 1, bool once = false)
    {
        once &= GlowStyles.CanPlayOnce(style);
        Action<CompositionParts, Frame>? fill = style switch
        {
            GlowStyle.Radiate => (parts, f) => MovedRadiate(parts, f, glow, target, speed, once),
            GlowStyle.Orbit => (parts, f) => MovedOrbit(parts, f, glow, target, 1),
            GlowStyle.OrbitTwin => (parts, f) => MovedOrbit(parts, f, glow, target, 2),
            GlowStyle.ShineSweep => MovedShine,
            GlowStyle.ThinRipples => (parts, f) => MovedRipples(parts, f, once),
            GlowStyle.Sparkle => MovedSparkle,
            GlowStyle.NeonFlicker => MovedNeon,
            GlowStyle.ConfettiBurst => (parts, f) => MovedConfetti(parts, f, once),
            GlowStyle.FallingPetals => MovedPetals,
            GlowStyle.Butterfly => MovedButterfly,
            _ => Sketches.MovedIcon(style, color, once) is { } sketch ? (parts, f) => sketch(parts, f.W, f.M) : null,
        };
        return fill is null ? null : (stage, bounds) => CompositionParts.Look(stage, bounds, speed, parts =>
        {
            var scale = bounds.Width / parts.Width;
            fill(parts, new Frame(ToColor(color), glow.Spread / scale, target.Width / scale, target.Height / scale, glow.Ring / scale, scale));
        }, once: once);
    }

    /// <summary>The cell in the glow's window, in WPF's units: the margin round it, its size, the ring's width, and how many pixels a unit has.</summary>
    private readonly record struct Frame(Color Color, double M, double W, double H, double Ring, double Scale);

    /// <summary>A picture of the whole window with <paramref name="element"/> in it, so it lies exactly on the screen's pixels. It scales about the cell's middle.</summary>
    private static SpriteVisual Show(CompositionParts parts, FrameworkElement element, double left, double top)
    {
        var holder = new Canvas();
        Place(holder, element, left, top);
        return parts.Add(parts.Picture(parts.Width, parts.Height, holder), 0, 0, pivot: new Vector2((float)parts.Width / 2, (float)parts.Height / 2));
    }

    /// <summary>A picture of <paramref name="shape"/>, drawn about (0, 0), with room for its glow.</summary>
    private static Cut Shaped(CompositionParts parts, FrameworkElement shape, double reach)
    {
        var holder = new Canvas();
        Place(holder, shape, reach, reach);
        return new Cut(parts.Picture(2 * reach, 2 * reach, holder), new Vector2((float)reach));
    }

    private static Vector3 Even(double scale) => new((float)scale, (float)scale, 1);

    /// <summary>The first or second of two waves that go out once, the second half a life after the first. <paramref name="pose"/> is by how far it is (0 to 1).</summary>
    private static void Wave(CompositionParts parts, SpriteVisual part, double life, int which, Func<double, Pose> pose)
    {
        var start = which * life / 2;
        parts.Play(part, life * 1.5, start, start + life, t => pose(Math.Clamp((t - start) / life, 0, 1)) with { X = part.CenterPoint.X, Y = part.CenterPoint.Y });
    }

    private static void MovedRadiate(CompositionParts parts, Frame f, GlowGeometry glow, ClientRect target, double speed, bool once)
    {
        var (c, m, w, h, ring, scale) = f;
        var maxScale = RadiateMaxScale(glow, target);
        for (var i = 0; i < 2; i++)
        {
            var halo = Show(parts, new Border
            {
                Width = w, Height = h, BorderThickness = new Thickness(ring * 2), CornerRadius = new CornerRadius(ring * 2),
                BorderBrush = new SolidColorBrush(c), Effect = new BlurEffect { Radius = RadiateHaloBlur(glow) / scale },
            }, m, m);
            var seconds = GlowMotion.RadiatePulse.TotalSeconds;
            (double Scale, double Opacity) At(double p) => GlowMotion.RadiateHalo(GlowMotion.RadiatePulse * Math.Min(p, 0.99999), maxScale);
            if (once)
            {
                Wave(parts, halo, seconds, i, p => new Pose(0, 0, 0, At(p).Scale, At(p).Scale, At(p).Opacity));
                continue;
            }
            parts.Loop(halo, "Scale", seconds, i / 2.0, p => Even(At(p).Scale), HaloSamples);
            parts.Loop(halo, "Opacity", seconds, i / 2.0, (0, At(0).Opacity), (1, At(1).Opacity));
        }

        // The opening runs at its own pace, whatever the pattern's speed. The tint clears from the middle out: pictures of four moments, each fading into the next.
        void Opening(SpriteVisual part, double seconds, Func<double, double> opacity) =>
            parts.Open(part, seconds * speed, t => new Pose(0, 0, Opacity: Math.Clamp(opacity(t / speed), 0, 1)));
        const int moments = 4;
        for (var i = 0; i < moments; i++)
        {
            var (moment, at) = (i, (double)i / moments);
            var tint = Show(parts, new Border
            {
                Width = w, Height = h, CornerRadius = new CornerRadius(IconCorner(w, h)),
                Background = new RadialGradientBrush([new GradientStop(Color.FromArgb(0, c.R, c.G, c.B), -0.3 + 1.3 * at), new GradientStop(Color.FromArgb(0xD8, c.R, c.G, c.B), 1.3 * at)]) { RadiusX = 0.71, RadiusY = 0.71 },
            }, m, m);
            Opening(tint, 0.8, t =>
            {
                var p = Math.Clamp((t - 0.08) / 0.7, 0, 1) * moments - moment;
                return p < 0 && moment == 0 ? 1 : 1 - Math.Abs(p);
            });
        }
        Opening(Show(parts, new Border { Width = w, Height = h, CornerRadius = new CornerRadius(IconCorner(w, h)), Background = Brushes.White }, m, m), 0.22, t => 0.9 * (1 - t / 0.22));
        var rim = Show(parts, new Border
        {
            Width = w + 2 * ring, Height = h + 2 * ring, BorderThickness = new Thickness(ring), CornerRadius = new CornerRadius(ring * 2), BorderBrush = new SolidColorBrush(Lighten(c, 0.45)),
            Effect = new DropShadowEffect { Color = c, ShadowDepth = 0, BlurRadius = RadiateBorderBlur(glow) / scale, Opacity = 1 },
        }, m - ring, m - ring);
        Opening(rim, 0.12, t => t / 0.12);
    }

    private static void MovedOrbit(CompositionParts parts, Frame f, GlowGeometry glow, ClientRect target, int spots)
    {
        var (c, m, w, h, ring, scale) = f;
        Show(parts, new Rectangle { Width = w + 2 * ring, Height = h + 2 * ring, RadiusX = ring * 2, RadiusY = ring * 2, Stroke = new SolidColorBrush(c), StrokeThickness = ring, Opacity = 0.35 }, m - ring, m - ring);
        var path = OrbitPath(glow, target, scale);
        var spacing = path.Perimeter * GlowMotion.CometShare / CometDots;
        var lap = GlowMotion.OrbitLap.TotalSeconds;
        // The glow round the whole comet is a soft spot behind each dot: they overlap, so each is fainter.
        var blur = Math.Max(4, ring * 3);
        var dots = Enumerable.Range(0, CometDots).Select(i =>
        {
            var size = ring * (3.2 - 2.0 * i / CometDots);
            return parts.Drawn(x =>
            {
                var far = size / 2 + blur * 0.5;
                x.DrawEllipse(new RadialGradientBrush(Color.FromArgb((byte)(OrbitGlow * 255), c.R, c.G, c.B), Color.FromArgb(0, c.R, c.G, c.B)), null, default, far, far);
                x.DrawEllipse(new RadialGradientBrush(i == 0 ? Lighten(c, 0.5) : c, Color.FromArgb(0, c.R, c.G, c.B)), null, default, size / 2, size / 2);
            });
        }).ToArray();
        for (var spot = 0; spot < spots; spot++)
        for (var i = CometDots - 1; i >= 0; i--) // tail first, so the head is on top
        {
            var back = (double)spot / spots * path.Perimeter - i * spacing;
            var faded = 1 - 0.9 * i / CometDots;
            parts.Play(parts.Child(dots[i]), lap, 0, lap, t =>
            {
                var at = path.PointAt(t / lap * path.Perimeter + back);
                return new Pose(at.X, at.Y, Opacity: faded);
            }, lap / OrbitSamples);
        }
    }

    /// <summary>How strong the soft spot behind each dot of the comet is.</summary>
    private const double OrbitGlow = 0.2;

    private static void MovedShine(CompositionParts parts, Frame f)
    {
        var (c, m, w, h, ring, scale) = f;
        Show(parts, CellBorder(c, w, h, ring, Math.Max(3, ring * 3), ring * 0.8, 0.85), m, m);
        // The band crosses in the first 70% of a lap: it slides at one pace on a sheet that is as much longer.
        double band = w * 0.22, slant = h * 0.3, loop = (w + band + slant) / 0.7;
        var sheet = new Canvas();
        Place(sheet, new Polygon
        {
            Points = [new Point(0, h), new Point(band, h), new Point(band + slant, 0), new Point(slant, 0)],
            Fill = new SolidColorBrush(Color.FromArgb(150, 255, 255, 255)), Effect = new BlurEffect { Radius = Math.Max(1, ring) },
        }, m + loop - band - slant, m);
        CompositionSurfaceBrush Surface(PartPicture picture)
        {
            var brush = (CompositionSurfaceBrush)picture.Brush;
            brush.Scale = new Vector2((float)(1 / scale)); // a picture has the screen's pixels
            return brush;
        }
        var light = Surface(parts.Picture(m + loop + 2 * ring, m + h, sheet));
        var icon = Surface(parts.Picture(m + w, m + h, x => x.DrawRoundedRectangle(Brushes.White, null, new Rect(m, m, w, h), IconCorner(w, h), IconCorner(w, h))));
        parts.Slide(light, icon, new Rect(m, m, w, h), loop, loop / ShineLap.TotalSeconds);
    }

    private static void MovedRipples(CompositionParts parts, Frame f, bool once)
    {
        var (c, m, w, h, ring, _) = f;
        var reach = m * 0.9;
        for (var i = 0; i < 2; i++)
        {
            var wave = Show(parts, new Border { Width = w, Height = h, BorderThickness = new Thickness(Math.Max(1, ring * 0.6)), CornerRadius = new CornerRadius(ring * 2), BorderBrush = new SolidColorBrush(Lighten(c, 0.2)) }, m, m);
            if (once)
            {
                Wave(parts, wave, RippleLife.TotalSeconds, i, p => new Pose(0, 0, 0, 1 + 2 * reach * p / Math.Max(1, w), 1 + 2 * reach * p / Math.Max(1, h), RippleOpacity(p)));
                continue;
            }
            parts.Loop(wave, "Scale", RippleLife.TotalSeconds, i / 2.0, p => new Vector3((float)(1 + 2 * reach * p / Math.Max(1, w)), (float)(1 + 2 * reach * p / Math.Max(1, h)), 1), 1);
            parts.Loop(wave, "Opacity", RippleLife.TotalSeconds, i / 2.0, RippleOpacity, 14);
        }
        Show(parts, CellBorder(c, w, h, ring, Math.Max(3, ring * 2), ring * 0.8, 0.95), m, m);
    }

    private static void MovedSparkle(CompositionParts parts, Frame f)
    {
        var (c, m, w, h, ring, _) = f;
        Show(parts, CellBorder(c, w, h, ring, Math.Max(3, ring * 2), ring * 0.7, 0.7), m, m);
        var blur = Math.Max(2, ring * 1.5);
        foreach (var star in Stars(m, w, h, ring))
        {
            var part = parts.Child(Shaped(parts, new Path
            {
                Data = ScreenBorder.StarGeometry(star.Radius), Fill = new SolidColorBrush(Lighten(c, 0.6)),
                Effect = new DropShadowEffect { Color = c, ShadowDepth = 0, BlurRadius = blur, Opacity = 1 },
            }, star.Radius + blur + 1), null, star.X, star.Y);
            parts.Loop(part, "Opacity", star.Seconds, star.Start, (0, 0), (0.3, 1), (0.6, 0), (1, 0));
            parts.Loop(part, "Scale", star.Seconds, star.Start, p => Even(0.5 + 0.6 * Math.Max(0, 1 - Math.Abs(p - 0.3) / 0.3)), 10);
        }
    }

    private static void MovedNeon(CompositionParts parts, Frame f)
    {
        var (c, m, w, h, ring, _) = f;
        var sign = new Canvas { Width = w + 2 * m, Height = h + 2 * m };
        Place(sign, CellBorder(c, w, h, ring, Math.Max(3, NeonHalo(m, w, h)), ring * 0.9, 1), m, m);
        Place(sign, NeonLine(w, h, ring), m + ring, m + ring);
        var length = NeonLoop.TotalSeconds;
        var levels = new List<(double At, double Value)> { (0, NeonLevel(0)) };
        for (var t = 0.008; t < length; t += 0.008)
        {
            if (NeonLevel(t) is var level && level != levels[^1].Value)
            {
                levels.Add(((t - 0.001) / length, levels[^1].Value));
                levels.Add((t / length, level));
            }
        }
        levels.Add((1, levels[^1].Value));
        parts.Loop(Show(parts, sign, 0, 0), "Opacity", length, 0, [.. levels]);
    }

    private static void MovedConfetti(CompositionParts parts, Frame f, bool once)
    {
        var (c, m, w, h, ring, _) = f;
        var seconds = ConfettiBurstLength.TotalSeconds;
        // The ring and its glow fade each on their own, as WPF does it: the glow shows through the ring.
        var blur = Math.Max(3, ring * 2);
        var glow = CellBorder(c, w, h, ring, blur, ring * 0.9, 1);
        (glow.BorderBrush, glow.Effect) = (new SolidColorBrush(c), new BlurEffect { Radius = blur });
        var border = CellBorder(c, w, h, ring, blur, ring * 0.9, 1);
        border.Effect = null;
        foreach (var part in new[] { glow, border })
        {
            var shown = Show(parts, part, m, m);
            if (!once) // else it stays at full strength
            {
                parts.Loop(shown, "Opacity", seconds, 0, (0, 1), (1, 0.35));
            }
        }
        var cell = Math.Min(w, h);
        for (var i = 0; i < ConfettiCount; i++)
        {
            var (angle, reach, sizeShare, white) = ConfettiParticle(i);
            var size = Math.Max(2, cell * sizeShare);
            var start = cell * 0.4;
            var end = Math.Max(start, ConfettiMaxRadius(angle, w, h, m) * reach - size);
            var room = size + Math.Max(2, ring) + 1;
            var holder = new Canvas();
            Place(holder, new Rectangle
            {
                Width = size, Height = size, Fill = new SolidColorBrush(white ? Colors.White : Lighten(c, 0.2)),
                Effect = new DropShadowEffect { Color = c, ShadowDepth = 0, BlurRadius = Math.Max(2, ring), Opacity = 0.8 },
            }, room - size / 2, room - size / 2);
            var bit = new Cut(parts.Picture(2 * room, 2 * room, holder), new Vector2((float)room));
            parts.Play(parts.Child(bit), seconds, 0, seconds, t =>
            {
                var p = t / seconds;
                var far = start + (end - start) * (1 - (1 - p) * (1 - p));
                return new Pose(m + w / 2 + Math.Cos(angle) * far, m + h / 2 + Math.Sin(angle) * far, Opacity: 1 - p);
            });
        }
    }

    private static void MovedPetals(CompositionParts parts, Frame f)
    {
        var (c, m, w, h, ring, _) = f;
        Show(parts, CellBorder(c, w, h, ring, Math.Max(3, ring * 2), ring * 0.7, 0.85), m, m);
        foreach (var petal in Petals(m, w, h, ring))
        {
            var part = parts.Child(Shaped(parts, Petal(c, petal.Size), petal.Size * 1.2 + 1));
            var pivot = part.CenterPoint;
            parts.Loop(part, "Offset", petal.Seconds, petal.Start, l => new Vector3((float)(petal.X + Math.Sin(l * 8) * ring), (float)(m * 0.2 + petal.Fall * l), 0) - pivot, 24);
            parts.Loop(part, "RotationAngleInDegrees", petal.Seconds, petal.Start, (0, 0), (1, 540));
            parts.Loop(part, "Opacity", petal.Seconds, petal.Start, (0, 0), (1 / 6.0, 1), (5 / 6.0, 1), (1, 0));
        }
    }

    private static void MovedButterfly(CompositionParts parts, Frame f)
    {
        var (c, m, w, h, ring, _) = f;
        Show(parts, CellBorder(c, w, h, ring, Math.Max(3, ring * 2), ring * 0.6, 0.75), m, m);
        var size = WingSize(m, ring);
        var wings = new Canvas();
        foreach (var wing in Wings(c, size))
        {
            wings.Children.Add(wing);
        }
        var body = parts.Child(Shaped(parts, wings, size * 1.8 + 1));
        var pivot = body.CenterPoint;
        parts.Loop(body, "Offset", ButterflyLap.TotalSeconds, 0, p =>
        {
            var at = ButterflyAt(p, w, h, m, ring);
            return new Vector3((float)at.X, (float)at.Y, 0) - pivot;
        }, 48);
        parts.Loop(body, "Scale.X", WingBeat.TotalSeconds, 0, p => 0.3 + 0.7 * Math.Abs(Math.Cos(p * Math.PI)), 10);
    }
}
