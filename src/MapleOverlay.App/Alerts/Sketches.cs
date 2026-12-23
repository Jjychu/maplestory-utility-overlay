using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using MapleOverlay.Core.Alerts;
using Point = System.Windows.Point;

namespace MapleOverlay.App.Alerts;

/// <summary>
/// The looks drawn frame by frame (<see cref="SketchElement"/>), kept as they were drawn in the previews the maintainer
/// picked them from. A screen look is drawn on a screen 1280 wide and scaled to fit; an icon look on a cell of side
/// <c>s</c> at (0, 0) with a margin <c>m</c> round it.
/// </summary>
internal static class Sketches
{
    private const double Tau = Math.PI * 2;
    private const double ScreenWidth = 1280;

    /// <summary>The chosen colour at an opacity, mixed toward white (light above 0) or black (below).</summary>
    private readonly record struct Paint(byte R, byte G, byte B)
    {
        public Color this[double a, double light = 0]
        {
            get
            {
                var to = light < 0 ? 0.0 : 255.0;
                var k = Math.Abs(light);
                byte Mix(byte v) => (byte)Math.Round(v + (to - v) * k);
                return Color.FromArgb((byte)Math.Round(Math.Clamp(a, 0, 1) * 255), Mix(R), Mix(G), Mix(B));
            }
        }
    }

    // ----- screens -----

    /// <summary>How long a screen look takes to draw in before it holds, or null when it keeps moving.</summary>
    public static double? SettleSeconds(ScreenGlowPattern pattern) => pattern switch
    {
        ScreenGlowPattern.BladeCuts => 0.6,
        ScreenGlowPattern.Constellation => 0.9,
        ScreenGlowPattern.Frost => 0.9,
        _ => null,
    };

    public static SketchElement Screen(AlertColor color, ScreenGlowPattern pattern, bool repeat = false)
    {
        var c = new Paint(color.R, color.G, color.B);
        var settle = SettleSeconds(pattern);
        Action<DrawingContext, double, double> draw = pattern switch
        {
            ScreenGlowPattern.BladeCuts => (x, h, t) => CutScreen(x, h, t / 0.6, c),
            ScreenGlowPattern.Constellation => (x, h, t) => ConstellationScreen(x, h, t / 0.9, c),
            ScreenGlowPattern.ConstellationDrift => (x, h, t) => DriftScreen(x, h, t, c),
            ScreenGlowPattern.Frost => FrostScreen(c),
            ScreenGlowPattern.SilkRibbon => (x, h, t) => RibbonScreen(x, h, t, c),
            ScreenGlowPattern.Bloom => (x, h, t) => BloomScreen(x, h, t, c),
            ScreenGlowPattern.Sandstorm => SandScreen(c),
            ScreenGlowPattern.PetalGust => (x, h, t) => PetalGustScreen(x, h, t, c),
            ScreenGlowPattern.Mist => MistScreen(c),
            ScreenGlowPattern.BladeFlurry => (x, h, t) => FlurryScreen(x, h, t, c),
            ScreenGlowPattern.SpeedLines => (x, h, t) => SpeedScreen(x, h, t, c),
            _ => throw new ArgumentOutOfRangeException(nameof(pattern)),
        };
        return new SketchElement(
            (x, size, t) =>
            {
                var k = size.Width / ScreenWidth;
                x.PushTransform(new ScaleTransform(k, k));
                draw(x, size.Height / k, t);
                x.Pop();
            },
            settle, repeat, frameRate: pattern == ScreenGlowPattern.SpeedLines ? 12 : ScreenBorder.FrameRate);
    }

    // ----- icons -----

    public static SketchElement Icon(GlowStyle style, AlertColor color, double cell, double margin, double speed)
    {
        var c = new Paint(color.R, color.G, color.B);
        Action<DrawingContext, double> draw = style switch
        {
            GlowStyle.BladeCuts => (x, t) => CutIcon(x, cell, margin, t / 0.5, c),
            GlowStyle.Constellation => (x, t) => ConstellationIcon(x, cell, margin, t / 0.6, c),
            GlowStyle.ConstellationDrift => (x, t) => DriftIcon(x, cell, margin, t, c),
            GlowStyle.BladeFlurry => (x, t) => FlurryIcon(x, cell, margin, t, c),
            GlowStyle.SpeedLines => (x, t) => SpeedIcon(x, cell, margin, t, c),
            _ => throw new ArgumentOutOfRangeException(nameof(style)),
        };
        double? settle = style switch { GlowStyle.BladeCuts => 0.5, GlowStyle.Constellation => 0.6, _ => null };
        return new SketchElement(
            (x, _, t) =>
            {
                x.PushTransform(new TranslateTransform(margin, margin));
                draw(x, t);
                x.Pop();
            },
            settle, repeat: false, frameRate: style == GlowStyle.SpeedLines ? 12 : AlertAnimations.FrameRate, speed: speed);
    }

    // ----- shared -----

    private static double Clamp(double v, double a = 0, double b = 1) => Math.Max(a, Math.Min(b, v));

    private static double Ease(double p) => 1 - Math.Pow(1 - Clamp(p), 3);

    private static double Soft(double a, double b, double v)
    {
        v = Clamp((v - a) / (b - a));
        return v * v * (3 - 2 * v);
    }

    private static double Wrap(double v, double n) => (v % n + n) % n;

    /// <summary>The previews' random numbers (mulberry32), so each look is laid out as it was picked.</summary>
    private static Func<double> Rng(int seed) => () =>
    {
        unchecked
        {
            seed += 0x6D2B79F5;
            var n = (seed ^ (seed >>> 15)) * (1 | seed);
            n = (n + (n ^ (n >>> 7)) * (61 | n)) ^ n;
            return (uint)(n ^ (n >>> 14)) / 4294967296.0;
        }
    };

    private static SolidColorBrush Brush(Color color) => new(color);

    private static Pen Line(Color color, double width, PenLineCap cap = PenLineCap.Flat) =>
        new(Brush(color), width) { StartLineCap = cap, EndLineCap = cap, LineJoin = PenLineJoin.Round };

    private static StreamGeometry Shape(Action<StreamGeometryContext> build, FillRule rule = FillRule.Nonzero)
    {
        var geometry = new StreamGeometry { FillRule = rule };
        using (var context = geometry.Open())
        {
            build(context);
        }
        return geometry;
    }

    private static void Polygon(DrawingContext x, Brush? fill, Pen? pen, params Point[] points) => x.DrawGeometry(fill, pen, Shape(g =>
    {
        g.BeginFigure(points[0], isFilled: true, isClosed: true);
        g.PolyLineTo(points.Skip(1).ToList(), isStroked: true, isSmoothJoin: false);
    }));

    /// <summary>A point d of the way round a box (0 to 1, clockwise from the top left) and the heading there.</summary>
    private static (double X, double Y, double Heading) Around(double d, double x0, double y0, double w, double h)
    {
        d = Wrap(d, 1) * 2 * (w + h);
        if (d < w) return (x0 + d, y0, 0);
        d -= w;
        if (d < h) return (x0 + w, y0 + d, Tau / 4);
        d -= h;
        if (d < w) return (x0 + w - d, y0 + h, Tau / 2);
        d -= w;
        return (x0, y0 + h - d, -Tau / 4);
    }

    /// <summary>A point and outward angle on a box with rounded corners.</summary>
    private static (double X, double Y, double Angle) Rounded(double d, double x0, double y0, double w, double h, double r)
    {
        double a = w - 2 * r, b = h - 2 * r, q = r * Tau / 4;
        var v = Wrap(d, 1) * (2 * (a + b) + 4 * q);
        ReadOnlySpan<(double Length, double X, double Y, double Tx, double Ty, double Angle)> sides =
        [
            (a, x0 + r, y0, 1, 0, -Tau / 4), (b, x0 + w, y0 + r, 0, 1, 0), (a, x0 + w - r, y0 + h, -1, 0, Tau / 4), (b, x0, y0 + h - r, 0, -1, Tau / 2),
        ];
        foreach (var (length, cx, cy, tx, ty, g) in sides)
        {
            if (v <= length) return (cx + tx * v, cy + ty * v, g);
            v -= length;
            if (v <= q)
            {
                var turn = g + v / r;
                double ex = cx + tx * length - Math.Cos(g) * r, ey = cy + ty * length - Math.Sin(g) * r;
                return (ex + Math.Cos(turn) * r, ey + Math.Sin(turn) * r, turn);
            }
            v -= q;
        }
        return (x0 + r, y0, -Tau / 4);
    }

    /// <summary>A soft wash of the colour in from all four edges.</summary>
    private static void Wash(DrawingContext x, double h, Paint c, double a, double depth = 0.13)
    {
        const double w = ScreenWidth;
        var d = h * depth;
        if (a <= 0) return;
        foreach (var (from, to, area) in new[]
        {
            (new Point(0, 0), new Point(0, d), new Rect(0, 0, w, d)), (new Point(0, h), new Point(0, h - d), new Rect(0, h - d, w, d)),
            (new Point(0, 0), new Point(d, 0), new Rect(0, 0, d, h)), (new Point(w, 0), new Point(w - d, 0), new Rect(w - d, 0, d, h)),
        })
        {
            var fill = new LinearGradientBrush
            {
                MappingMode = BrushMappingMode.Absolute, StartPoint = from, EndPoint = to,
                GradientStops = [new(c[a], 0), new(c[a * 0.3], 0.4), new(c[0], 1)],
            };
            x.DrawRectangle(fill, null, area);
        }
    }

    private static Geometry Cell(double s) => new RectangleGeometry(new Rect(0, 0, s, s), s * 0.1, s * 0.1);

    /// <summary>Keeps what follows off the icon itself; undone with one Pop.</summary>
    private static void Outside(DrawingContext x, double s, double m) => x.PushClip(Geometry.Combine(
        new RectangleGeometry(new Rect(-m, -m, s + 2 * m, s + 2 * m)), Cell(s), GeometryCombineMode.Exclude, null));

    /// <summary>Soft light outside the cell only.</summary>
    private static void Halo(DrawingContext x, double s, double m, Paint c, double a)
    {
        Outside(x, s, m);
        var inner = m * 0.12;
        x.DrawRoundedRectangle(Brush(c[a]), null, new Rect(-inner, -inner, s + 2 * inner, s + 2 * inner), s * 0.14, s * 0.14);
        const int steps = 7;
        var step = (m - inner) / steps;
        for (var k = 0; k < steps; k++)
        {
            var out_ = inner + (k + 0.5) * step;
            var fade = a * Math.Pow(1 - (k + 0.5) / steps, 1.6);
            x.DrawRoundedRectangle(null, Line(c[fade], step), new Rect(-out_, -out_, s + 2 * out_, s + 2 * out_), s * 0.14 + out_, s * 0.14 + out_);
        }
        x.Pop();
    }

    private static void Ring(DrawingContext x, double s, Paint c, double a, double w = 0.07) =>
        x.DrawRoundedRectangle(null, Line(c[a, 0.3], s * w), new Rect(-s * w / 2, -s * w / 2, s * (1 + w), s * (1 + w)), s * 0.12, s * 0.12);

    // ----- blade cuts and blade flurry -----

    /// <summary>A sword cut from a to b, <paramref name="p"/> of the way drawn.</summary>
    private static void Blade(DrawingContext x, double a, double b, double a2, double b2, double w, double p, Paint c)
    {
        if (p <= 0) return;
        var length = Math.Sqrt((a2 - a) * (a2 - a) + (b2 - b) * (b2 - b)) * Ease(p);
        x.PushTransform(new TranslateTransform(a, b));
        x.PushTransform(new RotateTransform(Math.Atan2(b2 - b, a2 - a) * 360 / Tau));
        foreach (var (k, alpha, light) in new[] { (1.9, 0.22, 0.0), (1.0, 0.95, 0.1), (0.42, 1.0, 0.9) })
        {
            x.DrawGeometry(Brush(c[alpha, light]), null, Shape(g =>
            {
                g.BeginFigure(new Point(0, 0), isFilled: true, isClosed: true);
                g.QuadraticBezierTo(new Point(length * 0.6, -w * k), new Point(length, 0), isStroked: false, isSmoothJoin: false);
                g.QuadraticBezierTo(new Point(length * 0.6, w * k * 0.45), new Point(0, 0), isStroked: false, isSmoothJoin: false);
            }));
        }
        x.Pop();
        x.Pop();
    }

    private static void CutScreen(DrawingContext x, double h, double p, Paint c)
    {
        const double w = ScreenWidth;
        p = Clamp(p);
        Wash(x, h, c, 0.75 * p);
        (double, double, double, double, double)[] cuts =
        [
            (-20, 46, w + 20, 14, 20), (w - 40, -20, w - 14, h + 20, 20), (w + 20, h - 40, -20, h - 10, 20), (38, h + 20, 12, -20, 20),
            (-20, 6, w * 0.62, 62, 8), (w - 4, h * 0.1, w - 66, h + 20, 8), (w + 20, h - 6, w * 0.4, h - 60, 8), (4, h * 0.9, 62, -20, 8),
        ];
        for (var i = 0; i < cuts.Length; i++)
        {
            var (a, b, a2, b2, wide) = cuts[i];
            Blade(x, a, b, a2, b2, wide, (p - i % 4 * 0.16 - (i > 3 ? 0.08 : 0)) / 0.4, c);
        }
    }

    private static void CutIcon(DrawingContext x, double s, double m, double p, Paint c)
    {
        p = Clamp(p);
        double o = m * 0.22, e = m * 0.95, far = s + e;
        Halo(x, s, m, c, 0.6 * p);
        (double, double, double, double)[] cuts =
        [
            (-e, -o * 0.4, far, -o * 1.6), (s + o * 0.4, -e, s + o * 1.6, far), (far, s + o * 0.4, -e, s + o * 1.6), (-o * 0.4, far, -o * 1.6, -e),
        ];
        for (var i = 0; i < cuts.Length; i++)
        {
            var (a, b, a2, b2) = cuts[i];
            Blade(x, a, b, a2, b2, s * 0.13, (p - i * 0.2) / 0.4, c);
        }
    }

    /// <summary>A cut that shoots along its line, then thins out; f runs 0 to 1.</summary>
    private static void Sweep(DrawingContext x, (double A, double B, double A2, double B2) line, double w, double f, Paint c)
    {
        if (f is <= 0 or >= 1) return;
        var (a, b, a2, b2) = line;
        double head = Ease(f / 0.4), tail = Soft(0.25, 1, f) * 0.75;
        x.PushOpacity(1 - Soft(0.45, 1, f));
        Blade(x, a + (a2 - a) * tail, b + (b2 - b) * tail, a + (a2 - a) * head, b + (b2 - b) * head, w * (1 - f * 0.5), 1, c);
        x.Pop();
    }

    private static void FlurryScreen(DrawingContext x, double h, double t, Paint c)
    {
        const double w = ScreenWidth, rate = 7.5;
        Wash(x, h, c, 0.7);
        for (var j = 0; j < 7; j++)
        {
            var i = (int)Math.Floor(t * rate) - j;
            if (i < 0) continue;
            var f = (t - i / rate) / 0.85;
            var r = Rng(i * 37 + 5);
            var side = i % 4;
            double k = 12 + r() * 60, k2 = 12 + r() * 60, u = r() * 0.35, v = 0.65 + r() * 0.35, wide = 9 + r() * 9;
            var line = side switch
            {
                0 => (w * u, k, w * v, k2), 1 => (w - k, h * u, w - k2, h * v), 2 => (w * v, h - k, w * u, h - k2), _ => (k, h * v, k2, h * u),
            };
            Sweep(x, line, wide, f, c);
        }
    }

    private static void FlurryIcon(DrawingContext x, double s, double m, double t, Paint c)
    {
        const double rate = 8;
        Halo(x, s, m, c, 0.6);
        Ring(x, s, c, 0.75, 0.05);
        double o = m * 0.35, e = m * 0.9;
        for (var j = 0; j < 7; j++)
        {
            var i = (int)Math.Floor(t * rate) - j;
            if (i < 0) continue;
            var f = (t - i / rate) / 0.8;
            var r = Rng(i * 53 + 1);
            double q = o * (0.3 + r()), z = o * (0.3 + r());
            var line = (i % 4) switch
            {
                0 => (-e, -q, s + e, -z), 1 => (s + q, -e, s + z, s + e), 2 => (s + e, s + q, -e, s + z), _ => (-q, s + e, -z, -e),
            };
            Sweep(x, line, s * 0.15, f, c);
        }
    }

    // ----- constellation -----

    private static void Star(DrawingContext x, double a, double b, double r, Paint c)
    {
        var points = new Point[8];
        for (var i = 0; i < 8; i++)
        {
            double q = i % 2 == 1 ? r * 0.24 : r, h = i * Tau / 8;
            points[i] = new Point(a + Math.Sin(h) * q, b - Math.Cos(h) * q);
        }
        Polygon(x, Brush(c[1, 0.85]), null, points);
    }

    /// <summary>Stars joined into a closed chain, <paramref name="p"/> of the way lit.</summary>
    private static void StarMap(DrawingContext x, IReadOnlyList<(double X, double Y, double R)> stars, double p, double width, Paint c)
    {
        var n = stars.Count;
        var k = p * n;
        var links = Shape(g =>
        {
            for (var i = 0; i < n && i + 1 <= k; i++)
            {
                foreach (var j in new[] { 1, i % 4 == 0 ? 2 : 1 })
                {
                    var z = stars[(i + j) % n];
                    g.BeginFigure(new Point(stars[i].X, stars[i].Y), isFilled: false, isClosed: false);
                    g.LineTo(new Point(z.X, z.Y), isStroked: true, isSmoothJoin: false);
                }
            }
        });
        x.DrawGeometry(null, Line(c[0.22], width * 4, PenLineCap.Round), links);
        x.DrawGeometry(null, Line(c[0.95, 0.35], width, PenLineCap.Round), links);
        for (var i = 0; i < n && i <= k; i++)
        {
            var (a, b, r) = stars[i];
            var glow = new RadialGradientBrush { GradientStops = [new(c[0.75], 0), new(c[0], 1)] };
            x.DrawEllipse(glow, null, new Point(a, b), r * 1.7, r * 1.7);
            Star(x, a, b, r, c);
        }
    }

    private static List<(double X, double Y, double R)> ScreenStars(double h)
    {
        var r = Rng(31);
        var stars = new List<(double, double, double)>();
        for (var i = 0; i < 46; i++)
        {
            var k = 14 + r() * 62;
            var (a, b, _) = Around((i + r() * 0.6) / 46, k, k, ScreenWidth - 2 * k, h - 2 * k);
            stars.Add((a, b, 7 + Math.Pow(r(), 2) * 17));
        }
        return stars;
    }

    private static void ConstellationScreen(DrawingContext x, double h, double p, Paint c)
    {
        p = Clamp(p);
        Wash(x, h, c, 0.8 * Clamp(p * 2));
        StarMap(x, ScreenStars(h), p, 2, c);
    }

    /// <summary>The constellation that keeps moving: the stars drift and twinkle, and a brighter patch travels round the chain.</summary>
    private static void DriftScreen(DrawingContext x, double h, double t, Paint c)
    {
        Wash(x, h, c, 0.8 * Clamp(t / 0.45));
        var stars = ScreenStars(h);
        var n = stars.Count;
        var head = t * 14 % n;
        for (var i = 0; i < n; i++)
        {
            var (a, b, r) = stars[i];
            var near = Math.Max(0, 1 - Wrap(head - i, n) / 6);
            stars[i] = (a + 9 * Math.Sin(t * 0.9 + i * 2.1), b + 9 * Math.Cos(t * 0.7 + i * 1.3), r * (0.85 + 0.2 * Math.Sin(t * 3 + i * 1.9) + 0.6 * near));
        }
        StarMap(x, stars, Clamp(t / 0.9), 2, c);
    }

    private static List<(double X, double Y, double R)> CellStars(double s, double m, double turn)
    {
        var r = Rng(6);
        var stars = new List<(double, double, double)>();
        for (var i = 0; i < 9; i++)
        {
            var k = m * (0.12 + r() * 0.4);
            var (a, b, _) = Around((i + r() * 0.3) / 9 + turn, -k, -k, s + 2 * k, s + 2 * k);
            stars.Add((a, b, s * (i % 3 != 0 ? 0.1 : 0.19)));
        }
        return stars;
    }

    private static void ConstellationIcon(DrawingContext x, double s, double m, double p, Paint c)
    {
        p = Clamp(p);
        Halo(x, s, m, c, 0.6);
        StarMap(x, CellStars(s, m, 0), p, s * 0.045, c);
    }

    private static void DriftIcon(DrawingContext x, double s, double m, double t, Paint c)
    {
        Halo(x, s, m, c, 0.6);
        var stars = CellStars(s, m, t * 0.08);
        for (var i = 0; i < stars.Count; i++)
        {
            var (a, b, r) = stars[i];
            stars[i] = (a, b, r * (0.85 + 0.3 * Math.Sin(t * 5 + i * 1.9)));
        }
        StarMap(x, stars, Clamp(t / 0.6), s * 0.045, c);
    }

    // ----- frost -----

    private readonly record struct Ice(Point From, Point To, double When, double Thick);

    private static List<Ice> Frost(double h)
    {
        var r = Rng(9);
        var ice = new List<Ice>();
        void Grow(double a, double b, double angle, double length, double when, double thick, int deep)
        {
            // The finest twigs are a few pixels long, so two pieces draw them as well as six.
            var steps = deep < 2 ? 6 : 2;
            double px = a, py = b;
            for (var i = 0; i < steps; i++)
            {
                double q = length / steps, nx = px + Math.Cos(angle) * q, ny = py + Math.Sin(angle) * q;
                var at = when + (double)i / steps * (deep > 0 ? 0.22 : 0.5);
                ice.Add(new Ice(new Point(px, py), new Point(nx, ny), at, thick * (1 - (double)i / steps * 0.85)));
                if (deep < 2 && i > 0)
                {
                    foreach (var d in new[] { 1, -1 })
                    {
                        Grow(nx, ny, angle + d * Tau / 6, length * (deep > 0 ? 0.3 : 0.2) * (1 - (double)i / steps * 0.75) * (0.6 + r() * 0.8), at + 0.05, thick * 0.6, deep + 1);
                    }
                }
                (px, py) = (nx, ny);
            }
        }
        for (var i = 0; i < 120; i++)
        {
            var (a, b, heading) = Around((i + r() * 0.7) / 120, 0, 0, ScreenWidth, h);
            var corner = Math.Abs(a / ScreenWidth - 0.5) * 2 * Math.Abs(b / h - 0.5) * 2;
            var angle = heading + Tau / 4 + (r() - 0.5) * 1.5;
            Grow(a, b, angle, 170 * (0.22 + 0.8 * Math.Pow(corner, 3) + r() * 0.4), 0, 1, 0);
        }
        return ice;
    }

    private static Action<DrawingContext, double, double> FrostScreen(Paint c)
    {
        List<Ice>? ice = null;
        var builtFor = 0.0;
        return (x, h, t) =>
        {
            if (ice is null || builtFor != h)
            {
                (ice, builtFor) = (Frost(h), h);
            }
            var p = t / 0.9;
            var upTo = p < 1 ? p : 2;
            Wash(x, h, c, 0.85 * Clamp(upTo * 2), 0.16);
            var sizes = new[] { 1, 0.6, 0.36 };
            var layers = sizes.Select(_ => new StreamGeometry()).ToArray();
            var open = layers.Select(g => g.Open()).ToArray();
            foreach (var piece in ice)
            {
                if (piece.When > upTo) continue;
                var size = piece.Thick > 0.8 ? 0 : piece.Thick > 0.45 ? 1 : 2;
                open[size].BeginFigure(piece.From, isFilled: false, isClosed: false);
                open[size].LineTo(piece.To, isStroked: true, isSmoothJoin: false);
            }
            foreach (var each in open)
            {
                each.Close();
            }
            foreach (var (light, alpha, wide) in new[] { (0.0, 0.4, 2.6), (0.7, 0.95, 1.0) })
            {
                for (var i = 0; i < sizes.Length; i++)
                {
                    x.DrawGeometry(null, Line(c[alpha, light], 2.6 * sizes[i] * wide, PenLineCap.Round), layers[i]);
                }
            }
        };
    }

    // ----- silk ribbon -----

    private static void RibbonScreen(DrawingContext x, double h, double t, Paint c)
    {
        Wash(x, h, c, 0.65);
        const double wide = 17;
        const int n = 360;
        (Point Outer, Point Inner, double Turn) At(int i)
        {
            var d = (double)i / n;
            var (a, b, g) = Rounded(d, 30, 30, ScreenWidth - 60, h - 60, 60);
            double o = 11 * Math.Sin(d * Tau * 9 - t * 1.6), w = wide * Math.Sin(d * Tau * 11 + t * 1.1);
            return (new Point(a + Math.Cos(g) * (o - w), b + Math.Sin(g) * (o - w)), new Point(a + Math.Cos(g) * (o + w), b + Math.Sin(g) * (o + w)), w / wide);
        }
        var p = At(0);
        for (var i = 1; i <= n; i++)
        {
            var q = At(i);
            var f = (p.Turn + q.Turn) / 2;
            var color = c[0.92, f > 0 ? 0.1 + 0.6 * f * f * f : -0.35 - 0.15 * f];
            var brush = Brush(color);
            Polygon(x, brush, new Pen(brush, wide * 0.04), p.Outer, p.Inner, q.Inner, q.Outer);
            p = q;
        }
    }

    // ----- bloom -----

    private static void BloomScreen(DrawingContext x, double h, double t, Paint c)
    {
        const double w = ScreenWidth;
        Wash(x, h, c, 0.6);
        var open = Ease(t / 0.7) * (1 + 0.05 * Math.Sin(t * 2.4));
        var corners = new[] { (0.0, 0.0), (w, 0.0), (w, h), (0.0, h) };
        for (var k = 0; k < 4; k++)
        {
            x.PushTransform(new TranslateTransform(corners[k].Item1, corners[k].Item2));
            x.PushTransform(new RotateTransform((k % 2 == 1 ? -1 : 1) * t * 0.12 * 360 / Tau));
            foreach (var (radius, count, alpha, light, offset) in new[] { (215.0, 11, 0.5, -0.12, 0.0), (160.0, 11, 0.68, 0.16, 0.5), (98.0, 8, 0.85, 0.5, 0.0) })
            {
                var r = radius * open;
                if (r < 2) continue;
                var petal = Radius(r, radius * 0.25);
                var fill = new RadialGradientBrush
                {
                    MappingMode = BrushMappingMode.Absolute, Center = new Point(0, 0), GradientOrigin = new Point(0, 0), RadiusX = r, RadiusY = r,
                    GradientStops = [new(c[alpha * 0.4, light], 0), new(c[alpha, light], 1)],
                };
                var edge = Line(c[0.75, 0.6], 1.6);
                for (var i = 0; i < count; i++)
                {
                    x.PushTransform(new RotateTransform((i + offset) / count * 360));
                    x.DrawGeometry(fill, edge, petal);
                    x.Pop();
                }
            }
            x.Pop();
            x.Pop();
        }

        static StreamGeometry Radius(double r, double w) => Shape(g =>
        {
            g.BeginFigure(new Point(0, 0), isFilled: true, isClosed: true);
            g.BezierTo(new Point(w, -r * 0.3), new Point(w * 1.05, -r * 0.82), new Point(w * 0.18, -r * 0.95), isStroked: true, isSmoothJoin: true);
            g.LineTo(new Point(0, -r * 0.88), isStroked: true, isSmoothJoin: false);
            g.LineTo(new Point(-w * 0.18, -r * 0.95), isStroked: true, isSmoothJoin: false);
            g.BezierTo(new Point(-w * 1.05, -r * 0.82), new Point(-w, -r * 0.3), new Point(0, 0), isStroked: true, isSmoothJoin: true);
        });
    }

    // ----- sandstorm and mist: soft noise worked out on a small grid and stretched over the screen -----

    private static readonly double[] Grain = MakeGrain();

    private static double[] MakeGrain()
    {
        var r = Rng(77);
        var grain = new double[4096];
        for (var i = 0; i < grain.Length; i++)
        {
            grain[i] = r();
        }
        return grain;
    }

    private static double Noise(double x, double y)
    {
        int a = (int)Math.Floor(x), b = (int)Math.Floor(y);
        double u = x - a, v = y - b;
        u = u * u * (3 - 2 * u);
        v = v * v * (3 - 2 * v);
        int j = (b & 63) << 6, k = ((b + 1) & 63) << 6, i = a & 63, n = (a + 1) & 63;
        double p = Grain[i + j] + (Grain[n + j] - Grain[i + j]) * u, q = Grain[i + k] + (Grain[n + k] - Grain[i + k]) * u;
        return p + (q - p) * v;
    }

    private static double EdgeOf(double a, double b, double h) => Math.Min(Math.Min(a, b), Math.Min(ScreenWidth - a, h - b));

    /// <summary>Fainter over the middle of the game.</summary>
    private static double Clear(double a, double b, double h, double middle) => middle + (1 - middle) * (1 - Soft(30, 190, EdgeOf(a, b, h)));

    /// <summary>A soft picture of the whole screen: <paramref name="at"/> gives a point's opacity and whiteness.</summary>
    private sealed class Veil(Paint c)
    {
        private const int Width = 160, Height = 90;
        private readonly WriteableBitmap _bitmap = new(Width, Height, 96, 96, PixelFormats.Bgra32, null);
        private readonly byte[] _pixels = new byte[Width * Height * 4];

        public void Draw(DrawingContext x, double h, Func<double, double, (double Alpha, double Light)> at)
        {
            for (int j = 0, k = 0; j < Height; j++)
            {
                for (var i = 0; i < Width; i++, k += 4)
                {
                    var (alpha, light) = at((i + 0.5) * ScreenWidth / Width, (j + 0.5) * h / Height);
                    var color = c[alpha, Clamp(light)];
                    (_pixels[k], _pixels[k + 1], _pixels[k + 2], _pixels[k + 3]) = (color.B, color.G, color.R, color.A);
                }
            }
            _bitmap.WritePixels(new Int32Rect(0, 0, Width, Height), _pixels, Width * 4, 0);
            x.DrawImage(_bitmap, new Rect(0, 0, ScreenWidth, h));
        }
    }

    private static Action<DrawingContext, double, double> SandScreen(Paint c)
    {
        var veil = new Veil(c);
        return (x, h, t) =>
        {
            Wash(x, h, c, 0.3, 0.12);
            var gust = 0.8 + 0.2 * Math.Sin(t * 1.3);
            veil.Draw(x, h, (a, b) =>
            {
                var n = Noise(a / 330 - t * 1.5, b / 62 + Noise(a / 260 - t, 3) * 1.6) * 0.7 + Noise(a / 120 - t * 3.2, b / 26) * 0.3;
                return (Soft(0.42, 0.85, n) * 0.3 * gust * Clear(a, b, h, 0.4), 0.3);
            });
            var r = Rng(61);
            for (var i = 0; i < 330; i++)
            {
                double z = r(), v = 380 + z * 620;
                var px = Wrap(r() * 1400 + t * v, ScreenWidth + 80) - 40;
                var py = Wrap(r() * h + px * 0.06 + Math.Sin(px / 170 + i) * 12, h);
                var light = r();
                x.DrawLine(
                    Line(c[(0.22 + z * 0.5) * Clear(px, py, h, 0.42), 0.15 + light * 0.6], 0.8 + z * 1.3, PenLineCap.Round),
                    new Point(px, py), new Point(px - 6 - z * 20, py - 0.4 - z * 1.3));
            }
        };
    }

    private static Action<DrawingContext, double, double> MistScreen(Paint c)
    {
        var veil = new Veil(c);
        return (x, h, t) =>
        {
            Wash(x, h, c, 0.35);
            veil.Draw(x, h, (a, b) =>
            {
                var d = EdgeOf(a, b, h);
                if (d > 250) return (0, 0);
                var warp = Noise(a / 210 + t * 0.3, b / 130 + t * 0.06);
                var n = Noise(a / 150 - t * 0.42 + warp * 1.6, b / 74 + warp) * 0.65 + Noise(a / 62 - t * 0.7, b / 34 + warp * 2) * 0.35;
                var k = 1 - Soft(10, 60 + 190 * n, d);
                return k <= 0 ? (0, 0) : (k * (0.12 + Soft(0.25, 0.8, n) * 0.78), 0.2 + n * 0.55);
            });
        };
    }

    // ----- petal gust -----

    private static void PetalGustScreen(DrawingContext x, double h, double t, Paint c)
    {
        Wash(x, h, c, 0.6);
        var petal = Shape(g =>
        {
            g.BeginFigure(new Point(0, 1), isFilled: true, isClosed: true);
            g.BezierTo(new Point(-0.95, 0.4), new Point(-0.75, -0.75), new Point(-0.18, -0.95), isStroked: false, isSmoothJoin: true);
            g.LineTo(new Point(0, -0.72), isStroked: false, isSmoothJoin: false);
            g.LineTo(new Point(0.18, -0.95), isStroked: false, isSmoothJoin: false);
            g.BezierTo(new Point(0.75, -0.75), new Point(0.95, 0.4), new Point(0, 1), isStroked: false, isSmoothJoin: true);
        });
        var r = Rng(14);
        for (var i = 0; i < 64; i++)
        {
            double z = r(), v = 60 + z * 90;
            var px = Wrap(r() * ScreenWidth * 1.2 + t * v * 1.25, ScreenWidth + 60) - 30;
            var py = Wrap(r() * h + t * v * 0.55 + Math.Sin(t * 1.4 + i * 2) * 22, h + 40) - 20;
            double size = 6 + z * 10, spin = t * (0.6 + z) + i, flip = t * (1.3 + z) + i, alpha = (0.55 + z * 0.4) * Clear(px, py, h, 0.38);
            var light = (i % 3) switch { 0 => 0.05, 1 => 0.3, _ => 0.55 };
            x.PushTransform(new TranslateTransform(px, py));
            x.PushTransform(new RotateTransform(spin * 360 / Tau));
            x.PushTransform(new ScaleTransform(size * (0.3 + 0.7 * Math.Abs(Math.Cos(flip))), size));
            x.DrawGeometry(Brush(c[alpha, light]), null, petal);
            x.DrawLine(Line(c[alpha * 0.8, 0.85], 0.07), new Point(0, 0.85), new Point(0, -0.4));
            x.Pop();
            x.Pop();
            x.Pop();
        }
    }

    // ----- speed lines: redrawn 12 times a second, like ink on paper -----

    private static void SpeedScreen(DrawingContext x, double h, double t, Paint c)
    {
        const double w = ScreenWidth;
        Wash(x, h, c, 0.55);
        var r = Rng((int)Math.Floor(t * 12) * 91 + 3);
        for (var i = 0; i < 130; i++)
        {
            double g = (i + r()) / 130 * Tau, k = 0.8 + r() * 0.32, wide = 0.004 + Math.Pow(r(), 2) * 0.017;
            var box = 1 / Math.Max(Math.Abs(Math.Cos(g)), Math.Abs(Math.Sin(g)));
            Point At(double angle, double out_) => new(w / 2 + Math.Cos(angle) * w * 0.5 * out_, h / 2 + Math.Sin(angle) * h * 0.5 * out_);
            var color = i % 4 == 0 ? c[0.8, -0.65] : c[0.85, (i % 3) switch { 0 => 0.1, 1 => 0.55, _ => 0.9 }];
            Polygon(x, Brush(color), null, At(g, k * (box * 0.72 + 0.28)), At(g - wide, 1.7), At(g + wide, 1.7));
        }
    }

    private static void SpeedIcon(DrawingContext x, double s, double m, double t, Paint c)
    {
        Halo(x, s, m, c, 0.5);
        Ring(x, s, c, 1);
        Outside(x, s, m);
        x.PushTransform(new TranslateTransform(s / 2, s / 2));
        var r = Rng((int)Math.Floor(t * 12) * 57 + 9);
        for (var i = 0; i < 34; i++)
        {
            var g = (i + r() * 0.8) / 34 * Tau;
            var box = 0.5 / Math.Max(Math.Abs(Math.Cos(g)), Math.Abs(Math.Sin(g)));
            double a = s * (box + 0.06 + r() * 0.1), b = s * (box + 0.16) + m * (0.3 + r() * 0.7), wide = 0.03 + r() * 0.035;
            Point At(double angle, double out_) => new(Math.Cos(angle) * out_, Math.Sin(angle) * out_);
            Polygon(x, Brush(c[1, i % 3 != 0 ? 0.75 : -0.3]), null, At(g, b), At(g - wide, a), At(g + wide, a));
        }
        x.Pop();
        x.Pop();
    }
}
