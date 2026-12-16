using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using MapleOverlay.Core;
using MapleOverlay.Core.Alerts;

namespace MapleOverlay.App.Alerts;

/// <summary>A rounded rectangle as a closed path, walked clockwise from the start of its top edge (after the top-left corner).</summary>
internal readonly record struct RoundedRectPath(double X, double Y, double Width, double Height, double Radius)
{
    /// <summary>The corner radius actually used: at most half the shorter side, never negative.</summary>
    public double R => Math.Clamp(Radius, 0, Math.Min(Width, Height) / 2);

    public double Perimeter => 2 * (Width + Height) - 8 * R + 2 * Math.PI * R;

    /// <summary>The point <paramref name="distance"/> along the path (wraps round; negative goes backwards).</summary>
    public Point PointAt(double distance)
    {
        var perimeter = Perimeter;
        if (perimeter <= 0)
        {
            return new Point(X, Y);
        }
        var d = distance % perimeter;
        if (d < 0)
        {
            d += perimeter;
        }
        var r = R;
        var straightW = Width - 2 * r;
        var straightH = Height - 2 * r;
        var arc = Math.PI * r / 2;

        // Top edge, top-right corner, right edge, bottom-right, bottom, bottom-left, left, top-left.
        if (d <= straightW) return new Point(X + r + d, Y);
        d -= straightW;
        if (d <= arc) return Arc(X + Width - r, Y + r, -90, d);
        d -= arc;
        if (d <= straightH) return new Point(X + Width, Y + r + d);
        d -= straightH;
        if (d <= arc) return Arc(X + Width - r, Y + Height - r, 0, d);
        d -= arc;
        if (d <= straightW) return new Point(X + Width - r - d, Y + Height);
        d -= straightW;
        if (d <= arc) return Arc(X + r, Y + Height - r, 90, d);
        d -= arc;
        if (d <= straightH) return new Point(X, Y + Height - r - d);
        d -= straightH;
        return Arc(X + r, Y + r, 180, Math.Min(d, arc));

        Point Arc(double cx, double cy, double startDegrees, double along)
        {
            var angle = (startDegrees + (r > 0 ? along / r : 0) * 180 / Math.PI) * Math.PI / 180;
            return new Point(cx + r * Math.Cos(angle), cy + r * Math.Sin(angle));
        }
    }
}

/// <summary>The timing of the Radiate and Orbit styles (pure arithmetic, used to build the animations and testable).</summary>
internal static class GlowMotion
{
    /// <summary>One outward pulse of the Radiate halo.</summary>
    public static readonly TimeSpan RadiatePulse = TimeSpan.FromMilliseconds(900);

    /// <summary>One lap of the Orbit spot round the cell.</summary>
    public static readonly TimeSpan OrbitLap = TimeSpan.FromSeconds(1);

    /// <summary>The Orbit comet's length as a share of the border.</summary>
    public const double CometShare = 0.25;

    /// <summary>
    /// The Radiate halo <paramref name="t"/> after its pulse started: it grows from the cell's size (scale 1) to
    /// <paramref name="maxScale"/>, fast at first (ease-out), while fading from 0.9 to 0; then it starts again.
    /// </summary>
    public static (double Scale, double Opacity) RadiateHalo(TimeSpan t, double maxScale)
    {
        var p = Phase(t, RadiatePulse);
        var eased = 1 - (1 - p) * (1 - p);
        return (1 + (maxScale - 1) * eased, 0.9 * (1 - p));
    }

    /// <summary>How often a new pulse starts in Radiate (pulses only); each lasts <see cref="RadiatePulse"/>, so two overlap.</summary>
    public static readonly TimeSpan PulseOnlyInterval = TimeSpan.FromTicks(RadiatePulse.Ticks / 2);

    /// <summary>
    /// One Radiate (pulses only) pulse <paramref name="sincePulseStart"/> after it started: its growth runs from 0 (a
    /// point at the cell's centre) to 1 (its full size, reaching the margin), fast at first (ease-out), while its
    /// opacity falls from 0.95 to 0, slowly at first, so it is bright near the centre and gone as it reaches the
    /// margin's edge. Outside the pulse's <see cref="RadiatePulse"/> it is (0, 0): there is no steady part.
    /// </summary>
    public static (double Growth, double Opacity) PulseOnlyWave(TimeSpan sincePulseStart)
    {
        if (sincePulseStart < TimeSpan.Zero || sincePulseStart >= RadiatePulse)
        {
            return (0, 0);
        }
        var p = (double)sincePulseStart.Ticks / RadiatePulse.Ticks;
        return (1 - (1 - p) * (1 - p), 0.95 * (1 - p * p));
    }

    /// <summary>When each Radiate (pulses only) pulse starts during a glow of <paramref name="total"/>: 0, then every <see cref="PulseOnlyInterval"/>.</summary>
    public static IEnumerable<TimeSpan> PulseOnlyStarts(TimeSpan total)
    {
        for (var start = TimeSpan.Zero; start < total; start += PulseOnlyInterval)
        {
            yield return start;
        }
    }

    /// <summary>
    /// How far round the border (0 to <paramref name="perimeter"/>) the head of spot <paramref name="spot"/> of
    /// <paramref name="spots"/> is at <paramref name="t"/>: the spots are evenly spaced (two spots: half a lap apart) and
    /// all go round once per <see cref="OrbitLap"/>.
    /// </summary>
    public static double OrbitDistance(TimeSpan t, double perimeter, int spot = 0, int spots = 1)
    {
        spots = Math.Max(1, spots);
        var phase = Phase(t, OrbitLap) + (double)spot / spots;
        return (phase - Math.Floor(phase)) * perimeter;
    }

    /// <summary>Where <paramref name="t"/> falls in a repeating <paramref name="period"/>, 0 to just under 1.</summary>
    public static double Phase(TimeSpan t, TimeSpan period)
    {
        if (period <= TimeSpan.Zero)
        {
            return 0;
        }
        var ticks = t.Ticks % period.Ticks;
        if (ticks < 0)
        {
            ticks += period.Ticks;
        }
        return (double)ticks / period.Ticks;
    }
}

/// <summary>
/// Builds the Radiate and Orbit glows (WPF shapes and animations only). Sizes are device-independent units for a
/// glow window of <see cref="GlowGeometry.Bounds"/> at <c>scale</c> pixels per unit; the cell sits
/// <see cref="GlowGeometry.Spread"/> pixels in from each edge. The animations repeat until the window closes; the
/// caller fades the whole thing in and out (strength and length).
/// </summary>
internal static class GlowVisuals
{
    private const int HaloSamples = 16;
    private const int OrbitSamples = 60;
    internal const int CometDots = 12;
    private const int SquarePulseTexture = 128;

    /// <summary>The corner rounding of a square pulse, as a share of its half-size: barely rounded, like the game's icon.</summary>
    public const double SquarePulseCornerShare = 0.12;

    /// <summary>The Radiate halo's blur in pixels: soft, but at most 40 % of the margin so the halo stays tight.</summary>
    public static double RadiateHaloBlur(GlowGeometry glow) => Math.Max(1, Math.Min(glow.Ring * 2.5, glow.Spread * 0.4));

    /// <summary>The Radiate border's glow in pixels: it sits one ring outside the cell, so it gets what is left of the margin.</summary>
    public static double RadiateBorderBlur(GlowGeometry glow) => Math.Clamp(glow.Spread - glow.Ring, 2, Math.Max(2, glow.Ring * 3));

    /// <summary>
    /// The Radiate halo's largest scale: at full size its outer edge plus its blur reaches at most the margin
    /// (<see cref="GlowGeometry.Spread"/>, from <see cref="GlowLayout.RadiateMarginShare"/>) past the cell edge,
    /// with 10 % to spare, so it never spreads far onto neighbouring cells.
    /// </summary>
    public static double RadiateMaxScale(GlowGeometry glow, ClientRect target)
    {
        var side = Math.Max(1, Math.Min(target.Width, target.Height));
        var room = Math.Max(0, glow.Spread - RadiateHaloBlur(glow)) * 0.9;
        return 1 + 2 * room / side;
    }

    /// <summary>How far past the cell edge the Radiate halo reaches at its largest, blur included, in pixels.</summary>
    public static double RadiateHaloReach(GlowGeometry glow, ClientRect target)
    {
        var side = Math.Max(1, Math.Min(target.Width, target.Height));
        return side * (RadiateMaxScale(glow, target) - 1) / 2 + RadiateHaloBlur(glow);
    }

    /// <summary>
    /// Radiate: a white flash over the cell, a colour tint that clears from the middle outward, a crisp bright border
    /// with a small glow, and two blurred halos that pulse outward from the cell, half a pulse apart.
    /// </summary>
    public static UIElement BuildRadiate(AlertColor color, GlowGeometry glow, ClientRect target, double scale)
    {
        var c = ToColor(color);
        var m = glow.Spread / scale;
        var w = target.Width / scale;
        var h = target.Height / scale;
        var ring = glow.Ring / scale;
        var canvas = new Canvas { IsHitTestVisible = false };

        // Halos first, so the border and tint draw over them.
        var maxScale = RadiateMaxScale(glow, target);
        for (var i = 0; i < 2; i++)
        {
            var halo = new Border
            {
                Width = w,
                Height = h,
                BorderThickness = new Thickness(ring * 2),
                CornerRadius = new CornerRadius(ring * 2),
                BorderBrush = new SolidColorBrush(c),
                Effect = new BlurEffect { Radius = RadiateHaloBlur(glow) / scale },
                RenderTransformOrigin = new Point(0.5, 0.5),
                Opacity = 0,
            };
            var transform = new ScaleTransform(1, 1);
            halo.RenderTransform = transform;
            Place(canvas, halo, m, m);
            var begin = TimeSpan.FromTicks(GlowMotion.RadiatePulse.Ticks / 2 * i);
            var scaleAnimation = Sampled(GlowMotion.RadiatePulse, HaloSamples, t => GlowMotion.RadiateHalo(t, maxScale).Scale, begin);
            transform.BeginAnimation(ScaleTransform.ScaleXProperty, scaleAnimation);
            transform.BeginAnimation(ScaleTransform.ScaleYProperty, scaleAnimation);
            halo.BeginAnimation(UIElement.OpacityProperty,
                Sampled(GlowMotion.RadiatePulse, HaloSamples, t => GlowMotion.RadiateHalo(t, maxScale).Opacity, begin));
        }

        // The tint: full colour at first, clearing from the middle outward.
        var clear = new GradientStop(Color.FromArgb(0, c.R, c.G, c.B), -0.3);
        var tinted = new GradientStop(Color.FromArgb(0xD8, c.R, c.G, c.B), 0);
        var tint = new Border
        {
            Width = w,
            Height = h,
            CornerRadius = new CornerRadius(ring * 1.5),
            Background = new RadialGradientBrush(new GradientStopCollection { clear, tinted }) { RadiusX = 0.71, RadiusY = 0.71 },
        };
        Place(canvas, tint, m, m);
        var tintBegin = TimeSpan.FromMilliseconds(80);
        var tintLength = TimeSpan.FromMilliseconds(700);
        clear.BeginAnimation(GradientStop.OffsetProperty, new DoubleAnimation(-0.3, 1, tintLength) { BeginTime = tintBegin });
        tinted.BeginAnimation(GradientStop.OffsetProperty, new DoubleAnimation(0, 1.3, tintLength) { BeginTime = tintBegin });

        // The white flash on top of the tint.
        var flash = new Border { Width = w, Height = h, CornerRadius = new CornerRadius(ring * 1.5), Background = Brushes.White };
        Place(canvas, flash, m, m);
        flash.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0.9, 0, TimeSpan.FromMilliseconds(220)));

        // The crisp bright border hugging the cell.
        var border = new Border
        {
            Width = w + 2 * ring,
            Height = h + 2 * ring,
            BorderThickness = new Thickness(ring),
            CornerRadius = new CornerRadius(ring * 2),
            BorderBrush = new SolidColorBrush(Lighten(c, 0.45)),
            Effect = new DropShadowEffect { Color = c, ShadowDepth = 0, BlurRadius = RadiateBorderBlur(glow) / scale, Opacity = 1 },
        };
        Place(canvas, border, m - ring, m - ring);
        border.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(120)));
        return canvas;
    }

    /// <summary>How far past the cell edge a Radiate (pulses only) pulse's shape reaches at full size, in pixels (its blur comes on top, within the margin).</summary>
    public static double PulseOnlyRoom(GlowGeometry glow) => Math.Max(0, glow.Spread - RadiateHaloBlur(glow)) * 0.9;

    /// <summary>
    /// The Radiate (pulses only) pulses showing <paramref name="sinceGlowStart"/> after the glow started, as half-sizes
    /// in pixels measured from the cell's centre (blur not included) with their opacity. Each pulse grows from 0 at its
    /// start to half the cell plus <see cref="PulseOnlyRoom"/> on each axis; nothing else is drawn.
    /// </summary>
    public static IReadOnlyList<(double HalfWidth, double HalfHeight, double Opacity)> PulseOnlyAt(
        GlowGeometry glow, ClientRect target, TimeSpan sinceGlowStart)
    {
        var room = PulseOnlyRoom(glow);
        var frames = new List<(double, double, double)>();
        foreach (var start in GlowMotion.PulseOnlyStarts(sinceGlowStart + TimeSpan.FromTicks(1)))
        {
            var since = sinceGlowStart - start;
            if (since >= GlowMotion.RadiatePulse)
            {
                continue;
            }
            var (growth, opacity) = GlowMotion.PulseOnlyWave(since);
            frames.Add((growth * (target.Width / 2.0 + room), growth * (target.Height / 2.0 + room), opacity));
        }
        return frames;
    }

    /// <summary>
    /// Radiate (pulses only): no steady border, flash or tint; a new pulse every <see cref="GlowMotion.PulseOnlyInterval"/>,
    /// each a soft-edged rounded shape that starts as a bright point at the cell's centre and grows to the margin
    /// (<see cref="PulseOnlyRoom"/> past the cell edge, plus its blur) while fading out (<see cref="GlowMotion.PulseOnlyWave"/>).
    /// The blur sits on an unscaled container so it keeps the same size while the pulse grows.
    /// </summary>
    public static UIElement BuildRadiatePulse(AlertColor color, GlowGeometry glow, ClientRect target, double scale)
    {
        var fill = new RadialGradientBrush(new GradientStopCollection(
            PulseProfile(ToColor(color)).Select(s => new GradientStop(s.Color, s.Offset))));
        return BuildPulses(fill, new CornerRadius(glow.Ring / scale * 2), glow, target, scale);
    }

    /// <summary>
    /// Radiate (square pulses): <see cref="BuildRadiatePulse"/> with the same timing, size, blur and colours, but each
    /// pulse's colour bands are barely rounded squares following the cell's box (<see cref="SquarePulseLevel"/>)
    /// instead of an ellipse, so the pulse covers the corners of the icon too.
    /// </summary>
    public static UIElement BuildRadiateSquarePulse(AlertColor color, GlowGeometry glow, ClientRect target, double scale) =>
        // No corner radius on the shape itself: the rounding is in the painted bands.
        BuildPulses(SquarePulseBrush(ToColor(color)), new CornerRadius(0), glow, target, scale);

    /// <summary>A pulse's colour from its centre (offset 0) to its outer edge (offset 1): brightest in a band near the edge (the wavefront), a light fill inside, a soft outer edge.</summary>
    private static (double Offset, Color Color)[] PulseProfile(Color c)
    {
        var bright = Lighten(c, 0.45);
        return
        [
            (0, Color.FromArgb(0x60, bright.R, bright.G, bright.B)),
            (0.55, Color.FromArgb(0x90, c.R, c.G, c.B)),
            (0.8, bright),
            (1, Color.FromArgb(0, c.R, c.G, c.B)),
        ];
    }

    /// <summary>
    /// Which square band of a pulse the point (<paramref name="x"/>, <paramref name="y"/>) is on, both measured from the
    /// centre as shares of the half-width and half-height: 0 at the centre, 1 on the outer edge. The bands are squares
    /// with corners rounded by <see cref="SquarePulseCornerShare"/> of their size.
    /// </summary>
    public static double SquarePulseLevel(double x, double y)
    {
        var far = Math.Max(Math.Abs(x), Math.Abs(y));
        var near = Math.Min(Math.Abs(x), Math.Abs(y));
        const double k = SquarePulseCornerShare;
        const double straight = 1 - k;
        if (near <= straight * far)
        {
            return far; // beside a straight side
        }
        // In a corner: the band t whose corner arc (centre straight*t on both axes, radius k*t) passes through the point.
        var a = 2 * straight * straight - k * k;
        var b = straight * (far + near);
        return (b - Math.Sqrt(Math.Max(0, b * b - a * (far * far + near * near)))) / a;
    }

    /// <summary>The square counterpart of the radial gradient: <see cref="PulseProfile"/> painted by <see cref="SquarePulseLevel"/>, stretched over the pulse's box.</summary>
    private static ImageBrush SquarePulseBrush(Color c)
    {
        var profile = PulseProfile(c);
        var pixels = new byte[SquarePulseTexture * SquarePulseTexture * 4];
        for (var row = 0; row < SquarePulseTexture; row++)
        for (var column = 0; column < SquarePulseTexture; column++)
        {
            var level = SquarePulseLevel(
                (column + 0.5) / SquarePulseTexture * 2 - 1, (row + 0.5) / SquarePulseTexture * 2 - 1);
            var color = ColorAt(profile, level);
            var i = (row * SquarePulseTexture + column) * 4;
            (pixels[i], pixels[i + 1], pixels[i + 2], pixels[i + 3]) = (color.B, color.G, color.R, color.A);
        }
        var bitmap = BitmapSource.Create(
            SquarePulseTexture, SquarePulseTexture, 96, 96, PixelFormats.Bgra32, null, pixels, SquarePulseTexture * 4);
        bitmap.Freeze();
        return new ImageBrush(bitmap) { Stretch = Stretch.Fill };
    }

    /// <summary>The colour at <paramref name="offset"/> of a gradient; past the ends it is the end colour.</summary>
    private static Color ColorAt((double Offset, Color Color)[] stops, double offset)
    {
        for (var i = 1; i < stops.Length; i++)
        {
            if (offset <= stops[i].Offset)
            {
                var (from, to) = (stops[i - 1], stops[i]);
                var t = Math.Clamp((offset - from.Offset) / (to.Offset - from.Offset), 0, 1);
                byte Mix(byte a, byte b) => (byte)Math.Round(a + (b - a) * t);
                return Color.FromArgb(Mix(from.Color.A, to.Color.A), Mix(from.Color.R, to.Color.R),
                    Mix(from.Color.G, to.Color.G), Mix(from.Color.B, to.Color.B));
            }
        }
        return stops[^1].Color;
    }

    /// <summary>The pulses of both pulses-only styles, each painted with <paramref name="fill"/>.</summary>
    private static UIElement BuildPulses(Brush fill, CornerRadius corners, GlowGeometry glow, ClientRect target, double scale)
    {
        var m = glow.Spread / scale;
        var room = PulseOnlyRoom(glow) / scale;
        var w = target.Width / scale;
        var h = target.Height / scale;
        var canvas = new Canvas { IsHitTestVisible = false };

        // Two pulse shapes half a pulse apart, each repeating every pulse: a new pulse every interval.
        var pulses = (int)Math.Round((double)GlowMotion.RadiatePulse.Ticks / GlowMotion.PulseOnlyInterval.Ticks);
        for (var i = 0; i < pulses; i++)
        {
            var container = new Canvas
            {
                Width = w + 2 * m,
                Height = h + 2 * m,
                IsHitTestVisible = false,
                Effect = new BlurEffect { Radius = RadiateHaloBlur(glow) / scale },
                Opacity = 0,
            };
            var shape = new Border
            {
                Width = w + 2 * room,
                Height = h + 2 * room,
                CornerRadius = corners,
                Background = fill,
                RenderTransformOrigin = new Point(0.5, 0.5),
            };
            var transform = new ScaleTransform(0, 0);
            shape.RenderTransform = transform;
            Place(container, shape, m - room, m - room);
            Place(canvas, container, 0, 0);

            var begin = TimeSpan.FromTicks(GlowMotion.PulseOnlyInterval.Ticks * i);
            var growth = Sampled(GlowMotion.RadiatePulse, HaloSamples, t => GlowMotion.PulseOnlyWave(t).Growth, begin);
            transform.BeginAnimation(ScaleTransform.ScaleXProperty, growth);
            transform.BeginAnimation(ScaleTransform.ScaleYProperty, growth);
            container.BeginAnimation(UIElement.OpacityProperty,
                Sampled(GlowMotion.RadiatePulse, HaloSamples, t => GlowMotion.PulseOnlyWave(t).Opacity, begin));
        }
        return canvas;
    }

    /// <summary>
    /// Orbit: a faint ring round the cell and <paramref name="spots"/> bright comets (a head with a fading tail, a
    /// quarter of the border long), evenly spaced, travelling round it together, one lap a second.
    /// </summary>
    public static UIElement BuildOrbit(AlertColor color, GlowGeometry glow, ClientRect target, double scale, int spots = 1)
    {
        var c = ToColor(color);
        var m = glow.Spread / scale;
        var w = target.Width / scale;
        var h = target.Height / scale;
        var ring = glow.Ring / scale;
        var canvas = new Canvas { IsHitTestVisible = false };

        var faint = new Rectangle
        {
            Width = w + 2 * ring,
            Height = h + 2 * ring,
            RadiusX = ring * 2,
            RadiusY = ring * 2,
            Stroke = new SolidColorBrush(c),
            StrokeThickness = ring,
            Opacity = 0.35,
        };
        Place(canvas, faint, m - ring, m - ring);

        // The comet runs along the ring's centre line.
        var path = OrbitPath(glow, target, scale);
        var spacing = path.Perimeter * GlowMotion.CometShare / CometDots;
        var comet = new Canvas
        {
            IsHitTestVisible = false,
            Effect = new DropShadowEffect { Color = c, ShadowDepth = 0, BlurRadius = Math.Max(4, ring * 3), Opacity = 1 },
        };
        canvas.Children.Add(comet);
        var head = Lighten(c, 0.5);
        spots = Math.Max(1, spots);
        for (var spot = 0; spot < spots; spot++)
        for (var i = CometDots - 1; i >= 0; i--) // tail first, so the head draws on top
        {
            var fade = (double)i / CometDots;
            var size = ring * (3.2 - 2.0 * fade);
            var dot = new Ellipse
            {
                Width = size,
                Height = size,
                Opacity = 1 - 0.9 * fade,
                Fill = new RadialGradientBrush(i == 0 ? head : c, Color.FromArgb(0, c.R, c.G, c.B)),
            };
            comet.Children.Add(dot);
            var behind = i * spacing;
            var which = spot;
            dot.BeginAnimation(Canvas.LeftProperty, Sampled(GlowMotion.OrbitLap, OrbitSamples,
                t => path.PointAt(GlowMotion.OrbitDistance(t, path.Perimeter, which, spots) - behind).X - size / 2));
            dot.BeginAnimation(Canvas.TopProperty, Sampled(GlowMotion.OrbitLap, OrbitSamples,
                t => path.PointAt(GlowMotion.OrbitDistance(t, path.Perimeter, which, spots) - behind).Y - size / 2));
        }
        return canvas;
    }

    /// <summary>The Orbit comet's path: the centre line of the ring drawn just outside the cell, in window units.</summary>
    public static RoundedRectPath OrbitPath(GlowGeometry glow, ClientRect target, double scale)
    {
        var m = glow.Spread / scale;
        var ring = glow.Ring / scale;
        return new RoundedRectPath(
            m - ring / 2, m - ring / 2, target.Width / scale + ring, target.Height / scale + ring, ring * 1.5);
    }

    /// <summary>A repeating key-frame animation sampled from <paramref name="value"/> over one <paramref name="period"/>.</summary>
    internal static DoubleAnimationUsingKeyFrames Sampled(TimeSpan period, int samples, Func<TimeSpan, double> value, TimeSpan? begin = null)
    {
        var animation = new DoubleAnimationUsingKeyFrames
        {
            Duration = period,
            RepeatBehavior = RepeatBehavior.Forever,
            BeginTime = begin ?? TimeSpan.Zero,
        };
        Timeline.SetDesiredFrameRate(animation, AlertAnimations.FrameRate);
        for (var k = 0; k <= samples; k++)
        {
            // The last key frame sits just before the period ends, so the value at the end is the end of the cycle.
            var t = k == samples ? period - TimeSpan.FromTicks(1) : TimeSpan.FromTicks(period.Ticks * k / samples);
            animation.KeyFrames.Add(new LinearDoubleKeyFrame(value(t), KeyTime.FromTimeSpan(t)));
        }
        return animation;
    }

    private static void Place(Canvas canvas, UIElement element, double left, double top)
    {
        Canvas.SetLeft(element, left);
        Canvas.SetTop(element, top);
        canvas.Children.Add(element);
    }

    private static Color ToColor(AlertColor color) => Color.FromRgb(color.R, color.G, color.B);

    /// <summary><paramref name="c"/> mixed toward white by <paramref name="amount"/> (0-1), for a bright rim.</summary>
    internal static Color Lighten(Color c, double amount) => Color.FromRgb(
        (byte)Math.Round(c.R + (255 - c.R) * amount),
        (byte)Math.Round(c.G + (255 - c.G) * amount),
        (byte)Math.Round(c.B + (255 - c.B) * amount));
}
