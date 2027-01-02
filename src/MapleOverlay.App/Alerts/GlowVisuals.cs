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
internal static partial class GlowVisuals
{
    private const int HaloSamples = 16;
    private const int OrbitSamples = 60;
    internal const int CometDots = 12;
    private const int SquarePulseTexture = 128;

    /// <summary>The corner rounding of a square pulse, as a share of its half-size: barely rounded, like the game's icon.</summary>
    public const double SquarePulseCornerShare = 0.12;

    /// <summary>How rounded the icon's own corners are, as a share of its side (the widgets cut their icons the same).</summary>
    public const double IconCornerShare = 0.1;

    private static double IconCorner(double w, double h) => Math.Min(w, h) * IconCornerShare;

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
    public static FrameworkElement BuildRadiate(AlertColor color, GlowGeometry glow, ClientRect target, double scale, double speed = 1, bool once = false)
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
            };
            var transform = new ScaleTransform(1, 1);
            var pulse = Drawn(halo, m, m, glow, scale);
            pulse.RenderTransformOrigin = new Point(0.5, 0.5);
            pulse.RenderTransform = transform;
            pulse.Opacity = 0;
            canvas.Children.Add(pulse);
            var begin = TimeSpan.FromTicks(GlowMotion.RadiatePulse.Ticks / 2 * i);
            var scaleAnimation = Sampled(GlowMotion.RadiatePulse, HaloSamples, t => GlowMotion.RadiateHalo(t, maxScale).Scale, begin, speed, once);
            transform.BeginAnimation(ScaleTransform.ScaleXProperty, scaleAnimation);
            transform.BeginAnimation(ScaleTransform.ScaleYProperty, scaleAnimation);
            pulse.BeginAnimation(UIElement.OpacityProperty,
                Sampled(GlowMotion.RadiatePulse, HaloSamples, t => GlowMotion.RadiateHalo(t, maxScale).Opacity, begin, speed, once));
        }

        // The tint: full colour at first, clearing from the middle outward.
        var clear = new GradientStop(Color.FromArgb(0, c.R, c.G, c.B), -0.3);
        var tinted = new GradientStop(Color.FromArgb(0xD8, c.R, c.G, c.B), 0);
        var tint = new Border
        {
            Width = w,
            Height = h,
            CornerRadius = new CornerRadius(IconCorner(w, h)),
            Background = new RadialGradientBrush(new GradientStopCollection { clear, tinted }) { RadiusX = 0.71, RadiusY = 0.71 },
        };
        Place(canvas, tint, m, m);
        var tintBegin = TimeSpan.FromMilliseconds(80);
        var tintLength = TimeSpan.FromMilliseconds(700);
        clear.BeginAnimation(GradientStop.OffsetProperty, Once(-0.3, 1, tintLength, tintBegin));
        tinted.BeginAnimation(GradientStop.OffsetProperty, Once(0, 1.3, tintLength, tintBegin));

        // The white flash on top of the tint.
        var flash = new Border { Width = w, Height = h, CornerRadius = new CornerRadius(IconCorner(w, h)), Background = Brushes.White };
        Place(canvas, flash, m, m);
        flash.BeginAnimation(UIElement.OpacityProperty, Once(0.9, 0, TimeSpan.FromMilliseconds(220)));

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
        var rim = Drawn(border, m - ring, m - ring, glow, scale);
        canvas.Children.Add(rim);
        rim.BeginAnimation(UIElement.OpacityProperty, Once(0, 1, TimeSpan.FromMilliseconds(120)));
        return canvas;
    }

    /// <summary>A change that runs once, redrawn no more often than the looping ones: without a limit it follows the monitor, 164 times a second on a fast one.</summary>
    private static DoubleAnimation Once(double from, double to, TimeSpan length, TimeSpan begin = default)
    {
        var animation = new DoubleAnimation(from, to, length) { BeginTime = begin };
        Timeline.SetDesiredFrameRate(animation, AlertAnimations.FrameRate);
        return animation;
    }

    /// <summary>
    /// <paramref name="element"/>, whose blur or shadow is dear to draw and whose picture never changes, as a picture drawn
    /// once: growing or fading it doesn't work the blur out again every frame. The picture is the glow's whole window, so
    /// it lies exactly on the screen's pixels. (WPF's own <see cref="BitmapCache"/> draws the shadow visibly differently.)
    /// A see-through element with a shadow must have its opacity itself, not on the picture: its shadow shows through it.
    /// </summary>
    private static Image Drawn(FrameworkElement element, double left, double top, GlowGeometry glow, double scale)
    {
        var holder = new Canvas();
        Place(holder, element, left, top);
        var fine = scale * glow.Detail;
        var (width, height) = ((int)Math.Ceiling(glow.Bounds.Width * glow.Detail), (int)Math.Ceiling(glow.Bounds.Height * glow.Detail));
        var picture = StillGlowWindow.Picture(_ => holder, width, height, fine);
        picture.Freeze();
        return new Image { Source = picture, Width = width / fine, Height = height / fine, IsHitTestVisible = false };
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
    /// Radiate (square pulses): no steady border, flash or tint; a new pulse every <see cref="GlowMotion.PulseOnlyInterval"/>, each starting
    /// as a bright point at the cell's centre and growing to the margin while fading out. The colour bands of a pulse are
    /// barely rounded squares following the cell's box (<see cref="SquarePulseLevel"/>), so a pulse covers the corners of the
    /// icon too. The blur sits on an unscaled container so it keeps the same size while the pulse grows.
    /// </summary>
    public static FrameworkElement BuildRadiateSquarePulse(AlertColor color, GlowGeometry glow, ClientRect target, double scale, double speed = 1) =>
        // No corner radius on the shape itself: the rounding is in the painted bands.
        BuildPulses(SquarePulseBrush(ToColor(color)), new CornerRadius(0), glow, target, scale, speed);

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
    private static FrameworkElement BuildPulses(Brush fill, CornerRadius corners, GlowGeometry glow, ClientRect target, double scale, double speed)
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
            var growth = Sampled(GlowMotion.RadiatePulse, HaloSamples, t => GlowMotion.PulseOnlyWave(t).Growth, begin, speed: speed);
            transform.BeginAnimation(ScaleTransform.ScaleXProperty, growth);
            transform.BeginAnimation(ScaleTransform.ScaleYProperty, growth);
            container.BeginAnimation(UIElement.OpacityProperty,
                Sampled(GlowMotion.RadiatePulse, HaloSamples, t => GlowMotion.PulseOnlyWave(t).Opacity, begin, speed: speed));
        }
        return canvas;
    }

    /// <summary>
    /// Orbit: a faint ring round the cell and <paramref name="spots"/> bright comets (a head with a fading tail, a
    /// quarter of the border long), evenly spaced, travelling round it together, one lap a second.
    /// </summary>
    public static FrameworkElement BuildOrbit(AlertColor color, GlowGeometry glow, ClientRect target, double scale, int spots = 1, double speed = 1)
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
                t => path.PointAt(GlowMotion.OrbitDistance(t, path.Perimeter, which, spots) - behind).X - size / 2, speed: speed));
            dot.BeginAnimation(Canvas.TopProperty, Sampled(GlowMotion.OrbitLap, OrbitSamples,
                t => path.PointAt(GlowMotion.OrbitDistance(t, path.Perimeter, which, spots) - behind).Y - size / 2, speed: speed));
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

    /// <summary>How long one lock-on takes: the brackets snap in, flash, hold and fade.</summary>
    public static readonly TimeSpan LockOnPeriod = TimeSpan.FromMilliseconds(1500);

    /// <summary>How far out the Lock-on brackets sit <paramref name="p"/> of the way through a period, as a share of their starting distance: they snap in over the first 45 % (fast at first), then stay on the cell.</summary>
    public static double LockOnOffset(double p) => p < 0.45 ? Math.Pow(1 - p / 0.45, 2) : 0;

    /// <summary>The brackets' opacity: full until 80 % of the period, then fading.</summary>
    public static double LockOnOpacity(double p) => p < 0.8 ? 1 : Math.Max(0, 1 - (p - 0.8) / 0.2);

    /// <summary>The flash over the cell when the brackets land (45-65 % of the period): at most 0.28, fading.</summary>
    public static double LockOnFlash(double p) => p is >= 0.45 and < 0.65 ? 0.28 * (1 - (p - 0.45) / 0.2) : 0;

    /// <summary>How long one shine sweep takes, with its rest.</summary>
    public static readonly TimeSpan ShineLap = TimeSpan.FromMilliseconds(1700);

    /// <summary>How far the shine band has crossed the cell (0 just off the left, 1 off the right) <paramref name="p"/> of the way through a lap: it crosses in the first 70 % and rests off to the right.</summary>
    public static double ShineProgress(double p) => Math.Min(1, p / 0.7);

    /// <summary>How long one ripple takes to grow from the cell's edge to the margin.</summary>
    public static readonly TimeSpan RippleLife = TimeSpan.FromMilliseconds(1400);

    /// <summary>A ripple's opacity <paramref name="p"/> of the way through its life: 0.9 falling to 0.</summary>
    public static double RippleOpacity(double p) => 0.9 * Math.Pow(1 - p, 1.2);

    /// <summary>The ring round the cell with its glow.</summary>
    private static Border CellBorder(Color c, double w, double h, double ring, double blur, double thickness, double opacity) => new()
    {
        Width = w,
        Height = h,
        BorderThickness = new Thickness(thickness),
        CornerRadius = new CornerRadius(Math.Max(0, IconCorner(w, h) - thickness / 2)),
        BorderBrush = new SolidColorBrush(Lighten(c, 0.25)),
        Opacity = opacity,
        Effect = new DropShadowEffect { Color = c, ShadowDepth = 0, BlurRadius = blur, Opacity = 1 },
    };

    /// <summary>
    /// Lock-on: four corner brackets start out at the margin's edge, snap in onto the cell with a flash over it, hold, and
    /// fade; again every <see cref="LockOnPeriod"/>.
    /// </summary>
    public static FrameworkElement BuildLockOn(AlertColor color, GlowGeometry glow, ClientRect target, double scale, double speed = 1, bool once = false)
    {
        var c = ToColor(color);
        var m = glow.Spread / scale;
        var w = target.Width / scale;
        var h = target.Height / scale;
        var ring = glow.Ring / scale;
        var canvas = new Canvas { IsHitTestVisible = false };

        var flash = new Border { Width = w, Height = h, CornerRadius = new CornerRadius(IconCorner(w, h)), Background = new SolidColorBrush(Lighten(c, 0.5)), Opacity = 0 };
        Place(canvas, flash, m, m);
        flash.BeginAnimation(UIElement.OpacityProperty, Sampled(LockOnPeriod, 30, t => LockOnFlash(GlowMotion.Phase(t, LockOnPeriod)), speed: speed, once: once));

        var brackets = new Canvas { IsHitTestVisible = false, Effect = new DropShadowEffect { Color = c, ShadowDepth = 0, BlurRadius = Math.Max(3, ring * 2), Opacity = 1 } };
        canvas.Children.Add(brackets);
        if (!once) // else they stay
        {
            brackets.BeginAnimation(UIElement.OpacityProperty, Sampled(LockOnPeriod, 30, t => LockOnOpacity(GlowMotion.Phase(t, LockOnPeriod)), speed: speed));
        }
        var length = Math.Clamp(Math.Min(w, h) * 0.3, ring * 2, Math.Max(ring * 2, Math.Min(w, h) / 2));
        var travel = m * 0.7; // the brackets start this far past their resting place
        var stroke = Math.Max(1.5, ring * 0.9);
        var rest = -stroke * 0.4; // the brackets overlap the icon's edge a little (the centre line sits inside it)
        foreach (var (sx, sy) in new[] { (-1, -1), (1, -1), (1, 1), (-1, 1) })
        {
            var cx = m + (sx < 0 ? -rest : w + rest);
            var cy = m + (sy < 0 ? -rest : h + rest);
            var figure = new PathFigure { StartPoint = new Point(cx, cy - sy * length) };
            figure.Segments.Add(new LineSegment(new Point(cx, cy), true));
            figure.Segments.Add(new LineSegment(new Point(cx - sx * length, cy), true));
            var geometry = new PathGeometry();
            geometry.Figures.Add(figure);
            var move = new TranslateTransform();
            brackets.Children.Add(new System.Windows.Shapes.Path
            {
                Data = geometry, Stroke = new SolidColorBrush(Lighten(c, 0.3)), StrokeThickness = stroke,
                StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round, StrokeLineJoin = PenLineJoin.Round, RenderTransform = move,
            });
            // Outward is negative on the left and top, positive on the right and bottom.
            var x = Sampled(LockOnPeriod, 30, t => sx * LockOnOffset(GlowMotion.Phase(t, LockOnPeriod)) * travel, speed: speed, once: once);
            var y = Sampled(LockOnPeriod, 30, t => sy * LockOnOffset(GlowMotion.Phase(t, LockOnPeriod)) * travel, speed: speed, once: once);
            move.BeginAnimation(TranslateTransform.XProperty, x);
            move.BeginAnimation(TranslateTransform.YProperty, y);
        }
        return canvas;
    }

    /// <summary>Shine sweep: a bright ring round the cell and a slanted band of light crossing the icon, then a rest.</summary>
    public static FrameworkElement BuildShineSweep(AlertColor color, GlowGeometry glow, ClientRect target, double scale, double speed = 1, bool once = false)
    {
        var c = ToColor(color);
        var m = glow.Spread / scale;
        var w = target.Width / scale;
        var h = target.Height / scale;
        var ring = glow.Ring / scale;
        var canvas = new Canvas { IsHitTestVisible = false };
        canvas.Children.Add(Drawn(CellBorder(c, w, h, ring, Math.Max(3, ring * 3), ring * 0.8, 0.85), m, m, glow, scale));

        var clip = new Canvas { Width = w, Height = h, ClipToBounds = false, Clip = new RectangleGeometry(new Rect(0, 0, w, h), IconCorner(w, h), IconCorner(w, h)), IsHitTestVisible = false };
        Place(canvas, clip, m, m);
        var band = w * 0.22;
        var slant = h * 0.3;
        var light = new Polygon
        {
            Points = [new Point(0, h), new Point(band, h), new Point(band + slant, 0), new Point(slant, 0)],
            Fill = new SolidColorBrush(Color.FromArgb(150, 255, 255, 255)),
            Effect = new BlurEffect { Radius = Math.Max(1, ring) },
        };
        var move = new TranslateTransform(-band - slant, 0);
        light.RenderTransform = move;
        clip.Children.Add(light);
        var sweep = Sampled(ShineLap, 40, t => -band - slant + ShineProgress(GlowMotion.Phase(t, ShineLap)) * (w + band + slant), speed: speed, once: once); // the band ends past the icon's edge
        move.BeginAnimation(TranslateTransform.XProperty, sweep);
        return canvas;
    }

    /// <summary>Thin ripples: a crisp ring on the cell and two thin rings growing out from its edge to the margin, half a life apart.</summary>
    public static FrameworkElement BuildThinRipples(AlertColor color, GlowGeometry glow, ClientRect target, double scale, double speed = 1, bool once = false)
    {
        var c = ToColor(color);
        var m = glow.Spread / scale;
        var w = target.Width / scale;
        var h = target.Height / scale;
        var ring = glow.Ring / scale;
        var canvas = new Canvas { IsHitTestVisible = false };
        var reach = m * 0.9;
        for (var i = 0; i < 2; i++)
        {
            var wave = new Border
            {
                Width = w, Height = h, BorderThickness = new Thickness(Math.Max(1, ring * 0.6)), CornerRadius = new CornerRadius(ring * 2),
                BorderBrush = new SolidColorBrush(Lighten(c, 0.2)), RenderTransformOrigin = new Point(0.5, 0.5), Opacity = 0,
            };
            var grow = new ScaleTransform(1, 1);
            wave.RenderTransform = grow;
            Place(canvas, wave, m, m);
            var begin = TimeSpan.FromTicks(RippleLife.Ticks / 2 * i);
            grow.BeginAnimation(ScaleTransform.ScaleXProperty, Sampled(RippleLife, 14, t => 1 + 2 * reach * GlowMotion.Phase(t, RippleLife) / Math.Max(1, w), begin, speed, once));
            grow.BeginAnimation(ScaleTransform.ScaleYProperty, Sampled(RippleLife, 14, t => 1 + 2 * reach * GlowMotion.Phase(t, RippleLife) / Math.Max(1, h), begin, speed, once));
            wave.BeginAnimation(UIElement.OpacityProperty, Sampled(RippleLife, 14, t => RippleOpacity(GlowMotion.Phase(t, RippleLife)), begin, speed, once));
        }
        canvas.Children.Add(Drawn(CellBorder(c, w, h, ring, Math.Max(3, ring * 2), ring * 0.8, 0.95), m, m, glow, scale));
        return canvas;
    }

    /// <summary>Sparkle: a ring on the cell, stars twinkling round its edge and smaller ones over the icon.</summary>
    public static FrameworkElement BuildSparkle(AlertColor color, GlowGeometry glow, ClientRect target, double scale, double speed = 1)
    {
        var c = ToColor(color);
        var m = glow.Spread / scale;
        var w = target.Width / scale;
        var h = target.Height / scale;
        var ring = glow.Ring / scale;
        var canvas = new Canvas { IsHitTestVisible = false };
        canvas.Children.Add(Drawn(CellBorder(c, w, h, ring, Math.Max(3, ring * 2), ring * 0.7, 0.7), m, m, glow, scale));
        var stars = new Canvas { IsHitTestVisible = false, Effect = new DropShadowEffect { Color = c, ShadowDepth = 0, BlurRadius = Math.Max(2, ring * 1.5), Opacity = 1 } };
        canvas.Children.Add(stars);
        var fill = new SolidColorBrush(Lighten(c, 0.6));
        foreach (var star in Stars(m, w, h, ring))
        {
            AddTwinklingStar(stars, fill, star, speed);
        }
        return canvas;
    }

    /// <summary>The Sparkle stars: where each is, its size, how long its twinkle takes and how far into it (0 to 1) it starts.</summary>
    private static List<(double X, double Y, double Radius, double Seconds, double Start)> Stars(double m, double w, double h, double ring)
    {
        var random = new Random(3);
        var stars = new List<(double, double, double, double, double)>();
        void Add(double radius, double x, double y)
        {
            var seconds = 0.8 + random.NextDouble() * 0.8;
            stars.Add((x, y, radius, seconds, random.NextDouble()));
        }
        for (var i = 0; i < SparkleStars; i++)
        {
            var angle = (i + random.NextDouble() * 0.6) / SparkleStars * 2 * Math.PI;
            var radius = Math.Max(3, ring * (1.1 + random.NextDouble() * 1.1));
            var reach = Math.Max(2, m * 0.45);
            Add(radius, m + w / 2 + Math.Cos(angle) * (w / 2 + reach), m + h / 2 + Math.Sin(angle) * (h / 2 + reach));
        }
        // Over the icon: one star in each quarter of the cell, kept clear of the edge.
        for (var i = 0; i < SparkleIconStars; i++)
        {
            var radius = Math.Max(2.5, ring * (0.8 + random.NextDouble() * 0.6));
            var x = (i % 2 + 0.2 + random.NextDouble() * 0.6) / 2;
            var y = (i / 2 + 0.2 + random.NextDouble() * 0.6) / 2;
            Add(radius, m + w * x, m + h * y);
        }
        return stars;
    }

    /// <summary>Adds a star that fades in while it swells, then fades out, at its own random pace.</summary>
    private static void AddTwinklingStar(Canvas stars, Brush fill, (double X, double Y, double Radius, double Seconds, double Start) at, double speed)
    {
        var star = new Path
        {
            Data = ScreenBorder.StarGeometry(at.Radius), Fill = fill, Opacity = 0, RenderTransformOrigin = new Point(0, 0),
        };
        var grow = new ScaleTransform(1, 1);
        star.RenderTransform = grow;
        Canvas.SetLeft(star, at.X);
        Canvas.SetTop(star, at.Y);
        stars.Children.Add(star);
        var period = TimeSpan.FromSeconds(at.Seconds);
        var begin = TimeSpan.FromSeconds(-at.Start * at.Seconds);
        var twinkle = new DoubleAnimationUsingKeyFrames { Duration = period, RepeatBehavior = RepeatBehavior.Forever, BeginTime = begin / speed, SpeedRatio = speed };
        twinkle.KeyFrames.Add(new LinearDoubleKeyFrame(0, KeyTime.FromPercent(0)));
        twinkle.KeyFrames.Add(new LinearDoubleKeyFrame(1, KeyTime.FromPercent(0.3)));
        twinkle.KeyFrames.Add(new LinearDoubleKeyFrame(0, KeyTime.FromPercent(0.6)));
        twinkle.KeyFrames.Add(new LinearDoubleKeyFrame(0, KeyTime.FromPercent(1)));
        Timeline.SetDesiredFrameRate(twinkle, AlertAnimations.FrameRate);
        star.BeginAnimation(UIElement.OpacityProperty, twinkle);
        var swell = new DoubleAnimationUsingKeyFrames { Duration = period, RepeatBehavior = RepeatBehavior.Forever, BeginTime = begin / speed, SpeedRatio = speed };
        swell.KeyFrames.Add(new LinearDoubleKeyFrame(0.5, KeyTime.FromPercent(0)));
        swell.KeyFrames.Add(new LinearDoubleKeyFrame(1.1, KeyTime.FromPercent(0.3)));
        swell.KeyFrames.Add(new LinearDoubleKeyFrame(0.5, KeyTime.FromPercent(0.6)));
        swell.KeyFrames.Add(new LinearDoubleKeyFrame(0.5, KeyTime.FromPercent(1)));
        Timeline.SetDesiredFrameRate(swell, AlertAnimations.FrameRate);
        grow.BeginAnimation(ScaleTransform.ScaleXProperty, swell);
        grow.BeginAnimation(ScaleTransform.ScaleYProperty, swell);
    }

    /// <summary>How many stars the Sparkle style has round the cell's edge.</summary>
    internal const int SparkleStars = 7;

    /// <summary>How many stars the Sparkle style has over the icon, one in each quarter.</summary>
    internal const int SparkleIconStars = 4;

    // ----- Radar sweep -----

    /// <summary>How many turns a second the radar wedge makes (clockwise).</summary>
    internal const double RadarTurnsPerSecond = 0.8;

    /// <summary>The radar wedge's size in degrees: the tail brightens over this much of the circle to the leading edge.</summary>
    internal const double RadarWedgeDegrees = 120;

    /// <summary>How far round the leading edge has turned <paramref name="seconds"/> in, in degrees (0 to just under 360), at normal speed.</summary>
    internal static double RadarAngle(double seconds) => RadarTurnsPerSecond * 360 * seconds % 360;

    /// <summary>The opacity of radar slice <paramref name="index"/> of <paramref name="count"/> (the last is the leading edge): up to 0.8, rising along the tail.</summary>
    internal static double RadarSliceOpacity(int index, int count) => 0.8 * Math.Pow((index + 1.0) / count, 1.5);

    /// <summary>Radar sweep: a faint ring and a wedge of light turning clockwise round the cell, clipped to it.</summary>
    public static FrameworkElement BuildRadarSweep(AlertColor color, GlowGeometry glow, ClientRect target, double scale, double speed = 1)
    {
        var c = ToColor(color);
        var m = glow.Spread / scale;
        var w = target.Width / scale;
        var h = target.Height / scale;
        var ring = glow.Ring / scale;
        var canvas = new Canvas { IsHitTestVisible = false };
        canvas.Children.Add(Drawn(CellBorder(c, w, h, ring, Math.Max(3, ring * 2), ring * 0.7, 0.35), m, m, glow, scale));

        var clip = new Canvas { Width = w, Height = h, IsHitTestVisible = false, Clip = new RectangleGeometry(new Rect(0, 0, w, h), IconCorner(w, h), IconCorner(w, h)) };
        Place(canvas, clip, m, m);
        var spin = new RotateTransform(0, w / 2, h / 2);
        var wedge = new Canvas { Width = w, Height = h, IsHitTestVisible = false, RenderTransform = spin };
        clip.Children.Add(wedge);
        var radius = Math.Sqrt(w * w + h * h) / 2 * 1.1;
        const int slices = 20;
        var step = RadarWedgeDegrees / slices;
        var tail = Lighten(c, 0.35);
        for (var i = 0; i < slices; i++)
        {
            // The leading edge is the last slice's far side, at 0 degrees (to the right); the tail trails behind it.
            var from = (-RadarWedgeDegrees + i * step) * Math.PI / 180;
            var to = (-RadarWedgeDegrees + (i + 1) * step + (i == slices - 1 ? 0 : 0.8)) * Math.PI / 180;
            wedge.Children.Add(new Polygon
            {
                Points = [new Point(w / 2, h / 2),
                    new Point(w / 2 + Math.Cos(from) * radius, h / 2 + Math.Sin(from) * radius),
                    new Point(w / 2 + Math.Cos(to) * radius, h / 2 + Math.Sin(to) * radius)],
                Fill = new SolidColorBrush(tail), Opacity = RadarSliceOpacity(i, slices),
            });
        }
        wedge.Children.Add(new Line
        {
            X1 = w / 2, Y1 = h / 2, X2 = w / 2 + radius, Y2 = h / 2,
            Stroke = new SolidColorBrush(Lighten(c, 0.7)), StrokeThickness = Math.Max(1, ring * 0.5), Opacity = 0.9,
        });
        var turn = new DoubleAnimation(0, 360, TimeSpan.FromSeconds(1 / RadarTurnsPerSecond)) { RepeatBehavior = RepeatBehavior.Forever, SpeedRatio = speed };
        Timeline.SetDesiredFrameRate(turn, AlertAnimations.FrameRate);
        spin.BeginAnimation(RotateTransform.AngleProperty, turn);
        return canvas;
    }

    // ----- Scan line -----

    /// <summary>How many cell heights a second the scan line moves.</summary>
    internal const double ScanLineCellsPerSecond = 0.9;

    /// <summary>How far one pass goes, in cell heights: the line leaves the cell and the pass ends with a short gap before it restarts.</summary>
    internal const double ScanLinePassCells = 1.3;

    /// <summary>How long one scan pass takes at normal speed.</summary>
    public static readonly TimeSpan ScanLinePass = TimeSpan.FromSeconds(ScanLinePassCells / ScanLineCellsPerSecond);

    /// <summary>How far down the cell (in pixels of a cell <paramref name="height"/> tall) the line is <paramref name="phase"/> (0 to 1) of the way through a pass; past <paramref name="height"/> it is off the cell.</summary>
    internal static double ScanLineY(double phase, double height) => (phase - Math.Floor(phase)) * ScanLinePassCells * height;

    /// <summary>Scan line: a faint ring and a bright thin line moving down the icon, with a trail that fades upward.</summary>
    public static FrameworkElement BuildScanLine(AlertColor color, GlowGeometry glow, ClientRect target, double scale, double speed = 1)
    {
        var c = ToColor(color);
        var m = glow.Spread / scale;
        var w = target.Width / scale;
        var h = target.Height / scale;
        var ring = glow.Ring / scale;
        var canvas = new Canvas { IsHitTestVisible = false };
        canvas.Children.Add(Drawn(CellBorder(c, w, h, ring, Math.Max(3, ring * 2), ring * 0.7, 0.4), m, m, glow, scale));

        var clip = new Canvas { Width = w, Height = h, IsHitTestVisible = false, Clip = new RectangleGeometry(new Rect(0, 0, w, h), IconCorner(w, h), IconCorner(w, h)) };
        Place(canvas, clip, m, m);
        var move = new TranslateTransform();
        var trailHeight = h * 0.4;
        var line = Math.Max(1.5, ring * 0.6);
        var group = new Canvas { Width = w, Height = trailHeight + line, IsHitTestVisible = false, RenderTransform = move };
        group.Children.Add(new Rectangle
        {
            Width = w, Height = trailHeight,
            Fill = new LinearGradientBrush(Color.FromArgb(0, c.R, c.G, c.B), Color.FromArgb(150, c.R, c.G, c.B), 90),
        });
        var bright = new Rectangle { Width = w, Height = line, Fill = new SolidColorBrush(Lighten(c, 0.75)) };
        Canvas.SetTop(bright, trailHeight);
        group.Children.Add(bright);
        // The line (not the trail) starts at the cell's top: the group is lifted by its trail.
        Canvas.SetTop(group, -trailHeight);
        clip.Children.Add(group);
        var run = new DoubleAnimation(ScanLineY(0, h), ScanLineY(1 - 1e-9, h), ScanLinePass) { RepeatBehavior = RepeatBehavior.Forever, SpeedRatio = speed };
        Timeline.SetDesiredFrameRate(run, AlertAnimations.FrameRate);
        move.BeginAnimation(TranslateTransform.YProperty, run);
        return canvas;
    }

    // ----- Neon flicker -----

    /// <summary>How long the Neon flicker pattern is laid out for before it loops: the rare long drop-out comes round every 7.3 s.</summary>
    public static readonly TimeSpan NeonLoop = TimeSpan.FromSeconds(7.3);

    /// <summary>The share of full strength the neon sign drops to.</summary>
    internal const double NeonLow = 0.15;

    /// <summary>
    /// The neon sign's strength <paramref name="seconds"/> in, at normal speed (1, or <see cref="NeonLow"/> in a
    /// drop-out): a fast flicker (43 rad/s) gated by a slow one (5 rad/s), and a rare long drop-out (3 % of every 7.3 s).
    /// It depends on the time alone, so it is the same every time.
    /// </summary>
    internal static double NeonLevel(double seconds)
    {
        var flicker = Math.Sin(43 * seconds) > 0.55 && Math.Sin(5 * seconds) > 0.4;
        var rare = seconds % NeonLoop.TotalSeconds / NeonLoop.TotalSeconds < 0.03;
        return flicker || rare ? NeonLow : 1;
    }

    /// <summary>A looping step animation of <paramref name="level"/> over <paramref name="window"/>, with a key frame only where the value changes.</summary>
    internal static DoubleAnimationUsingKeyFrames Steps(TimeSpan window, TimeSpan resolution, Func<double, double> level, double speed)
    {
        var animation = new DoubleAnimationUsingKeyFrames { Duration = window, RepeatBehavior = RepeatBehavior.Forever, SpeedRatio = speed };
        Timeline.SetDesiredFrameRate(animation, AlertAnimations.FrameRate);
        double? last = null;
        for (var t = TimeSpan.Zero; t < window; t += resolution)
        {
            var value = level(t.TotalSeconds);
            if (last != value)
            {
                animation.KeyFrames.Add(new DiscreteDoubleKeyFrame(value, KeyTime.FromTimeSpan(t)));
                last = value;
            }
        }
        return animation;
    }

    /// <summary>Neon flicker: a bright ring with a strong halo and a thin white inner line that drop out together now and then.</summary>
    public static FrameworkElement BuildNeonFlicker(AlertColor color, GlowGeometry glow, ClientRect target, double scale, double speed = 1)
    {
        var c = ToColor(color);
        var m = glow.Spread / scale;
        var w = target.Width / scale;
        var h = target.Height / scale;
        var ring = glow.Ring / scale;
        var canvas = new Canvas { IsHitTestVisible = false };
        var halo = NeonHalo(m, w, h);
        var sign = new Canvas { Width = w + 2 * m, Height = h + 2 * m, IsHitTestVisible = false };
        sign.Children.Add(Drawn(CellBorder(c, w, h, ring, Math.Max(3, halo), ring * 0.9, 1), m, m, glow, scale));
        Place(sign, NeonLine(w, h, ring), m + ring, m + ring);
        canvas.Children.Add(sign);
        sign.BeginAnimation(UIElement.OpacityProperty, Steps(NeonLoop, TimeSpan.FromMilliseconds(8), NeonLevel, speed));
        return canvas;
    }

    /// <summary>The neon halo's blur: up to 45 % of the cell, but never more than the margin.</summary>
    private static double NeonHalo(double m, double w, double h) => Math.Min(Math.Min(w, h) * 0.45, m * 0.9);

    /// <summary>The thin white line inside the neon ring.</summary>
    private static Border NeonLine(double w, double h, double ring) => new()
    {
        Width = w - 2 * ring, Height = h - 2 * ring, CornerRadius = new CornerRadius(Math.Max(0, IconCorner(w, h) - ring)), Opacity = 0.6,
        BorderThickness = new Thickness(Math.Max(1, ring * 0.35)), BorderBrush = Brushes.White,
    };

    // ----- Confetti burst -----

    /// <summary>How many particles a burst has.</summary>
    internal const int ConfettiCount = 16;

    /// <summary>How many bursts a second at normal speed.</summary>
    internal const double ConfettiBurstsPerSecond = 0.85;

    /// <summary>How long one burst takes at normal speed.</summary>
    public static readonly TimeSpan ConfettiBurstLength = TimeSpan.FromSeconds(1 / ConfettiBurstsPerSecond);

    /// <summary>
    /// Particle <paramref name="index"/>: its angle (evenly spread plus a small jitter), how far it goes as a share (0-1)
    /// of the way to the margin, its size as a share (0.05-0.1) of the cell, and whether it is white. Fixed per index.
    /// </summary>
    internal static (double Angle, double Reach, double Size, bool White) ConfettiParticle(int index)
    {
        var random = new Random(index * 7919 + 13);
        var angle = (index + (random.NextDouble() - 0.5) * 0.6) / ConfettiCount * 2 * Math.PI;
        return (angle, 0.8 + random.NextDouble() * 0.2, 0.05 + random.NextDouble() * 0.05, random.Next(3) == 0);
    }

    /// <summary>
    /// How far from the cell's centre a particle flying at <paramref name="angle"/> may get: the edge of the glow window
    /// (the cell grown by 90 % of the margin <paramref name="margin"/> on every side), so it never spreads onto the neighbours.
    /// </summary>
    internal static double ConfettiMaxRadius(double angle, double width, double height, double margin)
    {
        double half(double side) => side / 2 + margin * 0.9;
        var cos = Math.Abs(Math.Cos(angle));
        var sin = Math.Abs(Math.Sin(angle));
        var rx = cos < 1e-9 ? double.PositiveInfinity : half(width) / cos;
        var ry = sin < 1e-9 ? double.PositiveInfinity : half(height) / sin;
        return Math.Min(rx, ry);
    }

    /// <summary>Confetti burst: a bright ring that eases down each burst, with squares flying out from the cell's centre.</summary>
    public static FrameworkElement BuildConfettiBurst(AlertColor color, GlowGeometry glow, ClientRect target, double scale, double speed = 1, bool once = false)
    {
        var c = ToColor(color);
        var m = glow.Spread / scale;
        var w = target.Width / scale;
        var h = target.Height / scale;
        var ring = glow.Ring / scale;
        var canvas = new Canvas { IsHitTestVisible = false };
        var border = CellBorder(c, w, h, ring, Math.Max(3, ring * 2), ring * 0.9, 1);
        Place(canvas, border, m, m); // not a picture: with its strength changing, its glow shows through it
        var rounds = once ? new RepeatBehavior(1) : RepeatBehavior.Forever;
        if (!once) // else it stays at full strength
        {
            var ease = new DoubleAnimation(1, 0.35, ConfettiBurstLength) { RepeatBehavior = rounds, SpeedRatio = speed };
            Timeline.SetDesiredFrameRate(ease, AlertAnimations.FrameRate);
            border.BeginAnimation(UIElement.OpacityProperty, ease);
        }

        var bits = new Canvas { IsHitTestVisible = false, Effect = new DropShadowEffect { Color = c, ShadowDepth = 0, BlurRadius = Math.Max(2, ring), Opacity = 0.8 } };
        canvas.Children.Add(bits);
        var cell = Math.Min(w, h);
        for (var i = 0; i < ConfettiCount; i++)
        {
            var (angle, reach, sizeShare, white) = ConfettiParticle(i);
            var size = Math.Max(2, cell * sizeShare);
            var start = cell * 0.4;
            var end = Math.Max(start, ConfettiMaxRadius(angle, w, h, m) * reach - size);
            var fly = new TranslateTransform(Math.Cos(angle) * start, Math.Sin(angle) * start);
            var bit = new Rectangle
            {
                Width = size, Height = size, Fill = new SolidColorBrush(white ? Colors.White : Lighten(c, 0.2)),
                RenderTransform = fly, Opacity = 0,
            };
            Canvas.SetLeft(bit, m + w / 2 - size / 2);
            Canvas.SetTop(bit, m + h / 2 - size / 2);
            bits.Children.Add(bit);
            var outward = new QuadraticEase { EasingMode = EasingMode.EaseOut };
            var x = new DoubleAnimation(Math.Cos(angle) * start, Math.Cos(angle) * end, ConfettiBurstLength) { RepeatBehavior = rounds, SpeedRatio = speed, EasingFunction = outward };
            var y = new DoubleAnimation(Math.Sin(angle) * start, Math.Sin(angle) * end, ConfettiBurstLength) { RepeatBehavior = rounds, SpeedRatio = speed, EasingFunction = outward };
            var fade = new DoubleAnimation(1, 0, ConfettiBurstLength) { RepeatBehavior = rounds, SpeedRatio = speed };
            foreach (var a in new Timeline[] { x, y, fade })
            {
                Timeline.SetDesiredFrameRate(a, AlertAnimations.FrameRate);
            }
            fly.BeginAnimation(TranslateTransform.XProperty, x);
            fly.BeginAnimation(TranslateTransform.YProperty, y);
            bit.BeginAnimation(UIElement.OpacityProperty, fade);
        }
        return canvas;
    }

    // ----- Falling petals -----

    /// <summary>How many petals the icon style has.</summary>
    internal const int PetalCount = 9;

    /// <summary>A petal of about twice <paramref name="size"/> long, centred on its own origin.</summary>
    internal static System.Windows.Shapes.Path Petal(Color c, double size)
    {
        var figure = new PathFigure { StartPoint = new Point(0, -size), IsClosed = true };
        figure.Segments.Add(new QuadraticBezierSegment(new Point(size * 0.9, -size * 0.1), new Point(0, size), true));
        figure.Segments.Add(new QuadraticBezierSegment(new Point(-size * 0.9, -size * 0.1), new Point(0, -size), true));
        var geometry = new PathGeometry();
        geometry.Figures.Add(figure);
        geometry.Freeze();
        var light = Lighten(c, 0.3);
        return new System.Windows.Shapes.Path
        {
            Data = geometry,
            Fill = new SolidColorBrush(Color.FromArgb(235, light.R, light.G, light.B)),
            Stroke = new SolidColorBrush(Lighten(c, 0.7)),
            StrokeThickness = Math.Max(0.6, size * 0.12),
        };
    }

    /// <summary>A petal's opacity <paramref name="life"/> (0 to 1) of the way down: it fades in and out over a sixth at each end.</summary>
    internal static double PetalOpacity(double life) => Math.Clamp(6 * Math.Min(life, 1 - life), 0, 1);

    /// <summary>
    /// Falling petals: a ring on the cell, petals tumbling down its two sides and a few dropping over its top edge; the
    /// middle of the icon stays clear.
    /// </summary>
    public static FrameworkElement BuildFallingPetals(AlertColor color, GlowGeometry glow, ClientRect target, double scale, double speed = 1)
    {
        var c = ToColor(color);
        var m = glow.Spread / scale;
        var w = target.Width / scale;
        var h = target.Height / scale;
        var ring = glow.Ring / scale;
        var canvas = new Canvas { IsHitTestVisible = false };
        Place(canvas, CellBorder(c, w, h, ring, Math.Max(3, ring * 2), ring * 0.7, 0.85), m, m);
        foreach (var (x, fall, size, seconds, start) in Petals(m, w, h, ring))
        {
            var petal = Petal(c, size);
            var spin = new RotateTransform();
            var move = new TranslateTransform();
            petal.RenderTransform = new TransformGroup { Children = { spin, move } };
            petal.Opacity = 0;
            canvas.Children.Add(petal);
            var period = TimeSpan.FromSeconds(seconds);
            // Each starts part way down: begun in the past, so no key frame pair straddles the jump back to the top.
            DoubleAnimationUsingKeyFrames Falling(Func<double, double> value) => Sampled(period, 24, t => value(t / period), -period * start, speed);
            move.BeginAnimation(TranslateTransform.XProperty, Falling(l => x + Math.Sin(l * 8) * ring));
            move.BeginAnimation(TranslateTransform.YProperty, Falling(l => m * 0.2 + fall * l));
            spin.BeginAnimation(RotateTransform.AngleProperty, Falling(l => 540 * l));
            petal.BeginAnimation(UIElement.OpacityProperty, Falling(PetalOpacity));
        }
        return canvas;
    }

    /// <summary>The petals: the line each falls along, how far, its size, how long it takes and how far down (0 to 1) it starts.</summary>
    private static List<(double X, double Fall, double Size, double Seconds, double Start)> Petals(double m, double w, double h, double ring)
    {
        var random = new Random(5);
        var petals = new List<(double, double, double, double, double)>();
        for (var i = 0; i < PetalCount; i++)
        {
            // Every third petal falls over the top edge and fades a quarter of the way down; the others go down a side.
            var top = i % 3 == 0;
            var side = i % 2 == 0 ? m - ring : m + w + ring;
            var x = top ? m + w * random.NextDouble() : side + (random.NextDouble() - 0.5) * m * 0.6;
            var fall = top ? m + h * 0.25 : h + m * 1.6;
            petals.Add((x, fall, ring * (0.8 + 0.5 * random.NextDouble()), 1.8 + random.NextDouble(), random.NextDouble()));
        }
        return petals;
    }

    // ----- Butterfly -----

    /// <summary>How long one lap round the cell and one wing beat take.</summary>
    internal static readonly TimeSpan ButterflyLap = TimeSpan.FromSeconds(3), WingBeat = TimeSpan.FromMilliseconds(400);

    /// <summary>A wing's length: it follows the ring, but never more than half the margin, so the butterfly stays in the window.</summary>
    internal static double WingSize(double margin, double ring) => Math.Min(ring * 1.5, margin * 0.5);

    /// <summary>
    /// Where the butterfly's body is <paramref name="phase"/> (0 to 1) of the way round a cell <paramref name="width"/> by
    /// <paramref name="height"/>, from the glow window's corner: round the cell's edge, bobbing as it goes.
    /// </summary>
    internal static Point ButterflyAt(double phase, double width, double height, double margin, double ring)
    {
        var angle = phase * 2 * Math.PI;
        return new Point(
            margin + width / 2 + Math.Cos(angle) * (width / 2 + margin * 0.25),
            margin + height / 2 + Math.Sin(angle) * (height / 2 + margin * 0.1) + Math.Sin(angle * 4) * ring * 0.5);
    }

    /// <summary>Butterfly: a ring on the cell and a butterfly beating its wings as it circles.</summary>
    public static FrameworkElement BuildButterfly(AlertColor color, GlowGeometry glow, ClientRect target, double scale, double speed = 1)
    {
        var c = ToColor(color);
        var m = glow.Spread / scale;
        var w = target.Width / scale;
        var h = target.Height / scale;
        var ring = glow.Ring / scale;
        var canvas = new Canvas { IsHitTestVisible = false };
        Place(canvas, CellBorder(c, w, h, ring, Math.Max(3, ring * 2), ring * 0.6, 0.75), m, m);

        var beat = new ScaleTransform(1, 1);
        var fly = new TranslateTransform();
        var body = new Canvas { IsHitTestVisible = false, RenderTransform = fly };
        foreach (var wing in Wings(c, WingSize(m, ring)))
        {
            wing.RenderTransform = beat;
            body.Children.Add(wing);
        }
        canvas.Children.Add(body);
        beat.BeginAnimation(ScaleTransform.ScaleXProperty, Sampled(WingBeat, 10, t => 0.3 + 0.7 * Math.Abs(Math.Cos(t / WingBeat * Math.PI)), speed: speed));
        fly.BeginAnimation(TranslateTransform.XProperty, Sampled(ButterflyLap, 48, t => ButterflyAt(t / ButterflyLap, w, h, m, ring).X, speed: speed));
        fly.BeginAnimation(TranslateTransform.YProperty, Sampled(ButterflyLap, 48, t => ButterflyAt(t / ButterflyLap, w, h, m, ring).Y, speed: speed));
        return canvas;
    }

    /// <summary>The butterfly's two wings, spread, either side of (0, 0).</summary>
    private static IEnumerable<System.Windows.Shapes.Path> Wings(Color c, double size)
    {
        var light = Lighten(c, 0.35);
        var fill = new SolidColorBrush(Color.FromArgb(235, light.R, light.G, light.B));
        foreach (var side in new[] { -1, 1 })
        {
            var figure = new PathFigure { StartPoint = new Point(0, 0), IsClosed = true };
            figure.Segments.Add(new BezierSegment(new Point(side * size * 1.6, -size * 1.6), new Point(side * size * 1.7, 0), new Point(0, 0), true));
            figure.Segments.Add(new BezierSegment(new Point(side * size * 1.3, size * 0.3), new Point(side * size * 0.7, size * 1.3), new Point(0, 0), true));
            var geometry = new PathGeometry();
            geometry.Figures.Add(figure);
            geometry.Freeze();
            yield return new System.Windows.Shapes.Path { Data = geometry, Fill = fill, Stroke = Brushes.White, StrokeThickness = 0.8 };
        }
    }

    /// <summary>A soft dot: nearly white in the middle, then the colour, then nothing, so it needs no blur.</summary>
    internal static System.Windows.Shapes.Ellipse SoftDot(Color c, double size)
    {
        var brush = new RadialGradientBrush();
        brush.GradientStops.Add(new GradientStop(Lighten(c, 0.85), 0));
        brush.GradientStops.Add(new GradientStop(Lighten(c, 0.2), 0.45));
        brush.GradientStops.Add(new GradientStop(Color.FromArgb(0, c.R, c.G, c.B), 1));
        brush.Freeze();
        return new System.Windows.Shapes.Ellipse { Width = size, Height = size, Fill = brush };
    }

    /// <summary>A repeating key-frame animation sampled from <paramref name="value"/> over one <paramref name="period"/>.</summary>
    internal static DoubleAnimationUsingKeyFrames Sampled(TimeSpan period, int samples, Func<TimeSpan, double> value, TimeSpan? begin = null, double speed = 1, bool once = false)
    {
        var animation = new DoubleAnimationUsingKeyFrames
        {
            Duration = period,
            RepeatBehavior = once ? new RepeatBehavior(1) : RepeatBehavior.Forever,
            BeginTime = (begin ?? TimeSpan.Zero) / speed,
            SpeedRatio = speed,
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
