using System.Globalization;
using System.Windows;
using System.Windows.Media;
using Point = System.Windows.Point;

namespace MapleOverlay.App.Alerts;

/// <summary>
/// The looks that build slowly and then burst: a collapsing star, a spell circle and a clock reaching twelve (screen), and
/// the star and the circle again round a quickslot. Ported from the "Slow build, sudden burst" canvas previews with the same
/// numbers and random seeds; their edge tints are left out.
/// </summary>
internal static partial class Sketches
{
    /// <summary>One round, and when it goes off, in seconds: on the screen and round an icon.</summary>
    private const double BuildCycle = 3.4, BuildBang = 2.4, IconCycle = 3, IconBang = 2;

    // ----- shared -----

    private static void GlowAt(DrawingContext x, double a, double b, double r, Paint c, double alpha, double light = 0.3)
    {
        if (alpha <= 0 || r <= 0) return;
        var centre = new Point(a, b);
        x.DrawRectangle(new RadialGradientBrush
        {
            MappingMode = BrushMappingMode.Absolute, Center = centre, GradientOrigin = centre, RadiusX = r, RadiusY = r,
            GradientStops = [new(c[alpha, light], 0), new(c[alpha * 0.5], 0.4), new(c[0], 1)],
        }, null, new Rect(a - r, b - r, 2 * r, 2 * r));
    }

    private static void Flare(DrawingContext x, double a, double b, double go, double r, Paint c, double alpha = 0.8)
    {
        if (go is > 0 and < 0.4) GlowAt(x, a, b, r * (1 + go * 1.5), c, alpha * (1 - go / 0.4), 0.65);
    }

    private static void Sparks(DrawingContext x, double a0, double b0, double go, int n, double reach, Paint c, int seed,
        double width = 5, double life = 0.85, double squash = 1, double drop = 120)
    {
        var f = go / life;
        if (f is <= 0 or >= 1) return;
        var e = Ease(f);
        var r = Rng(seed);
        for (var i = 0; i < n; i++)
        {
            var g = (double)i / n * Tau + r() * 0.5;
            var d = reach * (0.3 + r() * 0.8) * e;
            var length = reach * 0.2 * (1 - f) * (0.3 + r());
            double a = Math.Cos(g), b = Math.Sin(g) * squash, y = b0 + drop * go * go;
            var color = c[1 - Soft(0.45, 1, f), 0.15 + r() * 0.8];
            x.DrawLine(Line(color, width * (0.4 + r() * 0.8) * (1 - f * 0.6), PenLineCap.Round),
                new Point(a0 + a * d, y + b * d), new Point(a0 + a * (d + length), y + b * (d + length)));
        }
    }

    private static void Shock(DrawingContext x, double a, double b, double go, double r0, double r1, Paint c, double width, double life = 0.6, double squash = 1)
    {
        var f = go / life;
        if (f is <= 0 or >= 1) return;
        var r = r0 + (r1 - r0) * Ease(f);
        foreach (var (k, alpha, light) in new[] { (2.6, 0.3, 0.1), (1.0, 1.0, 0.75) })
        {
            x.DrawEllipse(null, Line(c[alpha * (1 - f), light], width * k * (1 - f)), new Point(a, b), r, r * squash);
        }
    }

    private static Point Polar(double angle, double radius) => new(Math.Cos(angle) * radius, Math.Sin(angle) * radius);

    private static void Arc(DrawingContext x, Pen pen, double radius, double from, double share)
    {
        if (share <= 0) return;
        share = Math.Min(1, share);
        var steps = Math.Max(2, (int)Math.Ceiling(share * 90));
        Polyline(x, pen, Enumerable.Range(0, steps + 1).Select(i => Polar(from + Tau * share * i / steps, radius)).ToArray());
    }

    /// <summary>
    /// A streak along a curved path: a point at its tail, widening smoothly to a round head, drawn as one filled shape so
    /// the bend shows no corners.
    /// </summary>
    private static void Comet(DrawingContext x, Color color, double width, Func<double, Point> at, double from, double to)
    {
        const int steps = 20;
        var path = Enumerable.Range(0, steps + 1).Select(i => at(from + (to - from) * i / steps)).ToArray();
        var left = new Point[steps + 1];
        var right = new Point[steps + 1];
        for (var i = 0; i <= steps; i++)
        {
            var along = path[Math.Min(steps, i + 1)] - path[Math.Max(0, i - 1)];
            var side = new Vector(-along.Y, along.X);
            if (side.Length > 0) side.Normalize();
            side *= width / 2 * Math.Sin((double)i / steps * Tau / 4);
            (left[i], right[i]) = (path[i] + side, path[i] - side);
        }
        var brush = Brush(color);
        var head = path[steps] - path[steps - 1];
        var round = new Size(width / 2, width / 2);
        x.DrawGeometry(brush, null, Shape(g =>
        {
            g.BeginFigure(left[0], isFilled: true, isClosed: true);
            g.PolyLineTo(left.Skip(1).ToList(), isStroked: false, isSmoothJoin: true);
            if (head.Length > 0)
            {
                g.ArcTo(right[steps], round, 0, isLargeArc: false, SweepDirection.Counterclockwise, isStroked: false, isSmoothJoin: true);
            }
            g.PolyLineTo(right.Reverse().ToList(), isStroked: false, isSmoothJoin: true);
        }));
    }

    // ----- spell circle -----

    private static readonly (Point A, Point B)[][] Runes = Enumerable.Range(0, 16).Select(i =>
    {
        var r = Rng(i * 5 + 3);
        Point[] spots = [new(-0.5, -1), new(0.5, -1), new(-0.5, 0), new(0.5, 0), new(-0.5, 1), new(0.5, 1), new(0, -0.5), new(0, 0.5)];
        var strokes = new List<(Point, Point)> { (new Point(0, -1), new Point(0, 1)) };
        for (var k = 0; k < 3; k++)
        {
            var from = spots[(int)Math.Floor(r() * 8)];
            strokes.Add((from, spots[(int)Math.Floor(r() * 8)]));
        }
        return strokes.ToArray();
    }).ToArray();

    private static void Rune(DrawingContext x, Pen pen, int i, double size)
    {
        foreach (var (a, b) in Runes[i % 16])
        {
            x.DrawLine(pen, new Point(a.X * size, a.Y * size), new Point(b.X * size, b.Y * size));
        }
    }

    private static void Sigil(DrawingContext x, double radius, double p, Paint c, double spin, double runesOut = 0, double opacity = 1)
    {
        void Ring(double r, double share, double width, double from)
        {
            foreach (var (k, alpha, light) in new[] { (4.0, 0.22, 0.0), (1.0, 0.95, 0.55) })
            {
                Arc(x, Line(c[alpha * opacity, light], width * k, PenLineCap.Round), r, from, share);
            }
        }

        Ring(radius, p * 1.7, radius * 0.022, -Tau / 4);
        Ring(radius * 0.8, p * 1.7 - 0.15, radius * 0.009, 1);
        Move(x, 0, 0, spin);
        for (var i = 0; i < 16; i++)
        {
            var f = Clamp(p * 22 - 3 - i);
            if (f <= 0) continue;
            x.PushTransform(new RotateTransform(i * 22.5));
            x.PushTransform(new TranslateTransform(0, -radius * (0.9 + runesOut)));
            Rune(x, Line(c[f * opacity, 0.75], radius * 0.018, PenLineCap.Round), i, radius * 0.052);
            Back(x);
        }
        Back(x);
        foreach (var (offset, delay) in new[] { (0.0, 0.3), (Tau / 6, 0.42) })
        {
            var f = Clamp((p - delay) / 0.4);
            if (f <= 0) continue;
            var corners = Enumerable.Range(0, 4).Select(i => Polar(-Tau / 4 + offset - spin * 0.7 + i * Tau / 3, radius * 0.8)).ToArray();
            var v = f * 3;
            var n = Math.Min(2, (int)Math.Floor(v));
            var tip = corners[n] + (corners[n + 1] - corners[n]) * (v - n);
            Point[] drawn = [.. corners.Take(n + 1), tip];
            foreach (var (k, alpha, light) in new[] { (4.0, 0.2, 0.0), (1.0, 0.9, 0.5) })
            {
                Polyline(x, Line(c[alpha * opacity, light], radius * 0.015 * k, PenLineCap.Round), drawn);
            }
        }
        Ring(radius * 0.4, (p - 0.6) * 2.6, radius * 0.012, 2);
        Ring(radius * 0.33, (p - 0.68) * 3, radius * 0.006, 4);
    }

    private static void SpellScreen(DrawingContext x, double h, double t, Paint c)
    {
        var a = Wrap(t, BuildCycle);
        var go = a - BuildBang;
        const double cx = ScreenWidth / 2;
        var cy = h * 315 / 720;
        if (go < 0)
        {
            double p = Clamp(a / 1.95), k = Soft(2.05, BuildBang, a), z = 1 - 0.82 * Math.Pow(k, 1.5);
            var spin = a * 0.25 + Math.Pow(Math.Max(0, a - 1.5), 3) * 5;
            GlowAt(x, cx, cy, 330 * z + 40, c, 0.3 + 0.3 * p + 0.4 * k, -0.1);
            x.PushTransform(new TranslateTransform(cx, cy));
            x.PushTransform(new ScaleTransform(z, z));
            x.DrawEllipse(Brush(c[0.5 * Soft(0, 0.7, a), -0.86]), null, default, 246, 246);
            Sigil(x, 235, p, c, spin);
            Back(x);
            return;
        }
        var f = go / 0.95;
        if (f >= 1) return;
        Flare(x, cx, cy, go, 560, c, 0.9);
        var size = 0.2 + 2.5 * Ease(go / 0.75);
        x.PushTransform(new TranslateTransform(cx, cy));
        x.PushTransform(new ScaleTransform(size, size));
        Sigil(x, 235, 1, c, 3 + go * 1.4, 0.12 * f, 1 - Soft(0.15, 0.85, f));
        Back(x);
        var centre = new Point(cx, cy);
        for (var i = 0; i < 12; i++)
        {
            var g = i / 12.0 * Tau + 0.13;
            double length = 900 * Ease(go / 0.35), wide = (i % 2 != 0 ? 0.035 : 0.07) * (1 - Soft(0.1, 0.75, f));
            if (wide <= 0.001 || length <= 0) continue;
            var brush = new RadialGradientBrush
            {
                MappingMode = BrushMappingMode.Absolute, Center = centre, GradientOrigin = centre, RadiusX = length, RadiusY = length,
                GradientStops = [new(c[0.85, 0.8], 0), new(c[0, 0.2], 1)],
            };
            x.DrawGeometry(brush, null, Shape(s =>
            {
                s.BeginFigure(centre, isFilled: true, isClosed: true);
                s.LineTo(centre + (Vector)Polar(g - wide, length), isStroked: false, isSmoothJoin: false);
                s.LineTo(centre + (Vector)Polar(g + wide, length), isStroked: false, isSmoothJoin: false);
            }));
        }
        Shock(x, cx, cy, go, 40, 720, c, 13);
        Sparks(x, cx, cy, go, 50, 600, c, 9, 5, 0.9, 1, 30);
    }

    // ----- collapsing star -----

    private static void StarScreen(DrawingContext x, double h, double t, Paint c)
    {
        var a = Wrap(t, BuildCycle);
        var go = a - BuildBang;
        const double cx = ScreenWidth / 2;
        var cy = h * 310 / 720;
        var warm = Turn(c, 200);
        if (go < 0)
        {
            double p = a / BuildBang, hush = Soft(2.12, 2.3, a);
            for (var i = 0; i < 120; i++) // dust spirals in
            {
                var r = Rng(i * 3 + 7);
                var born = r() * 0.95;
                var f = (a - born) / (1.05 + r() * 0.5);
                if (f is <= 0 or >= 1) continue;
                double from = r() * Tau, far = 330 + r() * 420;
                Point At(double v)
                {
                    double d = far * (1 - Math.Pow(Math.Max(0, v), 1.8)), g = from + 2.4 * v * v + 0.5 * v;
                    return new Point(cx + Math.Cos(g) * d, cy + Math.Sin(g) * d * 0.72);
                }
                var color = (i % 3 != 0 ? c : warm)[0.85 * Math.Min(1, f * 4), 0.45];
                Comet(x, color, 2.5 + r() * 3.5, At, Math.Max(0, f - 0.14 - f * 0.08), f);
            }
            var z = (8 + 46 * p) * (1 - 0.9 * hush);
            Move(x, cx, cy, -0.25);
            foreach (var (reach, light) in new[] { (3.4, 0.1), (2.3, 0.4) })
            {
                x.DrawEllipse(null, Line(c[0.6 * (1 - hush) * p, light], 4 * p), default, z * reach, z * reach * 0.32);
            }
            Back(x);
            GlowAt(x, cx, cy, z * 4.5, c, 0.9 * p * (1 - hush * 0.5), 0.35);
            var core = Math.Max(2.5, z * 0.62 * (1 + 0.06 * Math.Sin(a * 40 * p)));
            x.DrawEllipse(Brush(c[1, 0.93]), null, new Point(cx, cy), core, core);
            return;
        }
        var past = go / 0.98;
        if (past >= 1) return;
        var left = 1 - Soft(0.3, 1, past);
        GlowAt(x, cx, cy, 330 + 520 * Ease(go / 0.8), warm, 0.6 * left, 0.1);
        Flare(x, cx, cy, go, 600, c, 0.95);
        foreach (var (turn, reach) in new[] { (0.0, 1150.0), (Tau / 4, 520.0) })
        {
            var wide = 17 * (1 - Ease(go / 0.75));
            if (wide <= 0.3) continue;
            var length = reach * Ease(go / 0.16);
            Move(x, cx, cy, turn - 0.06);
            Fill(x, c[0.95, 0.85], [new(-length, 0), new(0, -wide), new(length, 0), new(0, wide)]);
            Back(x);
        }
        Shock(x, cx, cy, go, 20, 900, c, 20, 0.75, 0.36);
        Shock(x, cx, cy, go - 0.07, 20, 560, warm, 12, 0.7);
        for (var i = 0; i < 110; i++)
        {
            var r = Rng(i * 11 + 5);
            var g = r() * Tau;
            var d = Ease(go / 0.95) * (120 + r() * 620);
            var z = (2 + r() * 5) * left;
            x.DrawEllipse(Brush((i % 3 != 0 ? c : warm)[left, 0.3 + r() * 0.6]), null, new Point(cx + Math.Cos(g) * d, cy + Math.Sin(g) * d * 0.8), z, z);
        }
        Sparks(x, cx, cy, go, 40, 640, c, 21, 5, 0.7, 0.9, 0);
    }

    // ----- the last second -----

    private const double DialRadius = 178;

    private static readonly string[] Numerals = ["XII", "I", "II", "III", "IV", "V", "VI", "VII", "VIII", "IX", "X", "XI"];

    /// <summary>A plain pointed blade, the shape of the light that flies out when the clock breaks.</summary>
    private static void Blade(DrawingContext x, double length, double w, Color color)
    {
        Point[] points =
        [
            new(0, length * 0.13), new(-w * 0.55, 0), new(-w * 0.32, -length * 0.52), new(-w, -length * 0.7), new(0, -length),
            new(w, -length * 0.7), new(w * 0.32, -length * 0.52), new(w * 0.55, 0),
        ];
        Polygon(x, Brush(color), null, points);
    }

    /// <summary>One side of an ornate hand, tail to tip: widths in hand widths, heights in hand lengths.</summary>
    private static readonly Point[] HandSide =
    [
        new(0, 0.24), new(0.7, 0.17), new(0.3, 0.12), new(0.45, 0.05), new(1.15, 0), new(0.45, -0.08), new(0.4, -0.16),
        new(1.25, -0.22), new(1.05, -0.27), new(0.4, -0.3), new(0.35, -0.47), new(0.95, -0.54), new(0.45, -0.6),
        new(2.0, -0.63), new(1.3, -0.7), new(1.45, -0.75), new(0, -1),
    ];

    /// <summary>A slim, barbed arrow of a hand with diamonds cut out of it, lit from round its edge.</summary>
    private static void Hand(DrawingContext x, double length, double w, Paint c)
    {
        w *= 0.45; // the outline is drawn broad, then narrowed
        Point At(double a, double b) => new(a * w, b * length);
        Point[] outline = [.. HandSide.Select(p => At(p.X, p.Y)), .. HandSide.Reverse().Skip(1).SkipLast(1).Select(p => At(-p.X, p.Y))];
        var shape = Shape(g =>
        {
            g.BeginFigure(outline[0], isFilled: true, isClosed: true);
            g.PolyLineTo(outline.Skip(1).ToList(), isStroked: true, isSmoothJoin: false);
            foreach (var (middle, half, wide) in new[] { (-0.77, 0.1, 0.55), (-0.39, 0.07, 0.17), (0.0, 0.045, 0.45) })
            {
                g.BeginFigure(At(0, middle - half), isFilled: true, isClosed: true);
                g.PolyLineTo([At(wide, middle), At(0, middle + half), At(-wide, middle)], isStroked: true, isSmoothJoin: false);
            }
        }, FillRule.EvenOdd);
        x.DrawGeometry(null, Line(c[0.28], 6), shape);
        x.DrawGeometry(null, Line(c[0.9, -0.15], 2.5), shape);
        x.DrawGeometry(new LinearGradientBrush(c[1, 0.6], c[1, 0], 90), Line(c[1, 0.75], 1.2), shape);
    }

    /// <summary>A ring of four thorned crescents in the middle of the face.</summary>
    private static void Emblem(DrawingContext x, Paint c)
    {
        const double r = DialRadius;
        for (var i = 0; i < 4; i++)
        {
            x.PushTransform(new RotateTransform(i * 90));
            var outer = Enumerable.Range(0, 13).Select(k => Polar(Tau * (0.65 + 0.2 * k / 12), r * (k == 6 ? 0.49 : k is 5 or 7 ? 0.39 : 0.36)));
            var inner = Enumerable.Range(0, 13).Select(k => Polar(Tau * (0.85 - 0.2 * k / 12), r * (0.34 - 0.07 * Math.Sin(Tau / 2 * k / 12))));
            Point[] points = [Polar(Tau * 0.62, r * 0.43), .. outer, Polar(Tau * 0.88, r * 0.43), .. inner];
            Polygon(x, Brush(c[0.9, 0.6]), Line(c[0.35, 0.1], 5), points);
            x.Pop();
        }
    }

    /// <summary>The clock face: a glowing, spiked rim round a dark middle; <paramref name="lit"/> says how bright each numeral is.</summary>
    private static void Dial(DrawingContext x, Paint c, Func<int, double> lit)
    {
        const double r = DialRadius;
        x.DrawEllipse(new RadialGradientBrush
        {
            GradientStops = [new(c[0], 0.68), new(c[0.6], 0.82), new(c[0], 1)],
        }, null, default, r * 1.28, r * 1.28);
        x.DrawEllipse(new RadialGradientBrush
        {
            GradientStops = [new(c[0.92, -0.84], 0), new(c[0.92, -0.9], 0.65), new(c[0.95, -0.6], 1)],
        }, null, default, r, r);
        var scratch = Rng(17);
        for (var i = 0; i < 46; i++) // embers cracked into the face
        {
            double g = scratch() * Tau, d = r * (0.4 + scratch() * 0.52);
            x.DrawLine(Line(c[0.15 + scratch() * 0.3, -0.1], 1 + scratch() * 1.5, PenLineCap.Round), Polar(g, d), Polar(g + (scratch() - 0.5) * 0.16, d + 8 + scratch() * 18));
        }
        foreach (var (radius, width, color) in new[] { (r * 0.99, 17.0, c[1, -0.3]), (r * 0.99, 8.0, c[1, 0.15]), (r * 1.03, 2.0, c[1, 0.65]), (r * 0.91, 2.5, c[0.9, 0.3]) })
        {
            x.DrawEllipse(null, Line(color, width), default, radius, radius);
        }
        for (var i = 0; i < 8; i++) // finials, tall at the quarters
        {
            var tall = i % 2 == 0;
            var tip = r * (tall ? 1.2 : 1.12);
            var wide = tall ? 1.0 : 0.6;
            x.PushTransform(new RotateTransform(i * 45));
            Point[] points =
            [
                new(0, -tip), new(7 * wide, -r * 1.07), new(24 * wide, -r * 1.02), new(34 * wide, -r * 0.95), new(10 * wide, -r * 0.97),
                new(0, -r * 0.93), new(-10 * wide, -r * 0.97), new(-34 * wide, -r * 0.95), new(-24 * wide, -r * 1.02), new(-7 * wide, -r * 1.07),
            ];
            Polygon(x, Brush(c[1, 0.05]), Line(c[1, 0.65], 1.5), points);
            x.Pop();
        }
        for (var i = 0; i < 24; i++) // small thorns between
        {
            if (i % 3 == 0) continue;
            x.PushTransform(new RotateTransform(i * 15));
            Polygon(x, Brush(c[0.95, 0.1]), null, new(-7, -r), new(0, -r * 1.09), new(7, -r));
            x.Pop();
        }
        Emblem(x, Turn(c, 180));
        for (var i = 0; i < 12; i++)
        {
            var k = lit(i);
            var spot = Polar(i * Tau / 12 - Tau / 4, r * 0.74); // round the face, each standing upright
            x.PushTransform(new TranslateTransform(spot.X, spot.Y));
            if (k > 0.02) GlowAt(x, 0, 0, 34, c, 0.8 * k);
            Numeral(x, i, k, c);
            x.Pop();
        }
    }

    private static void Numeral(DrawingContext x, int i, double k, Paint c)
    {
        var face = new Typeface(new FontFamily("Georgia, Times New Roman"), FontStyles.Normal, FontWeights.Bold, FontStretches.Normal);
        var text = new FormattedText(Numerals[i], CultureInfo.InvariantCulture, System.Windows.FlowDirection.LeftToRight, face, 29,
            Brush(c[0.65 + 0.35 * k, 0.8 + 0.15 * k]), 1.0);
        x.DrawText(text, new Point(-text.Width / 2, 1 - text.Height / 2));
    }

    private static Action<DrawingContext, double, double> ClockScreen(Paint c)
    {
        return (x, h, t) =>
        {
            var a = Wrap(t, BuildCycle);
            var go = a - BuildBang;
            x.PushTransform(new TranslateTransform(ScreenWidth / 2, h * 318 / 720));
            if (go < 0)
            {
                Winding(x, a, c);
            }
            else if (go / 0.98 < 1)
            {
                Breaking(x, go, c);
            }
            x.Pop();
        };
    }

    /// <summary>The hand creeps up to twelve, faster and faster, and the clock starts to shake.</summary>
    private static void Winding(DrawingContext x, double a, Paint c)
    {
        const double r = DialRadius;
        var u = Clamp(a / (BuildBang - 0.22));
        double v = 0.3 * u + 0.7 * Math.Pow(u, 2.6), g = v * Tau, e = Soft(0, 0.45, a), hold = Soft(BuildBang - 0.22, BuildBang, a);
        var shake = Math.Pow(Soft(BuildBang - 0.6, BuildBang, a), 1.4);
        var z = (0.94 + 0.06 * e) * (1 - 0.07 * hold);
        x.PushOpacity(e);
        x.PushTransform(new TranslateTransform(Math.Sin(a * 97) * 6.5 * shake, Math.Sin(a * 83 + 1) * 5 * shake));
        Move(x, 0, 0, Math.Sin(a * 71) * 0.022 * shake);
        x.PushTransform(new ScaleTransform(z, z));
        Dial(x, c, i => Math.Max(hold, i != 0
            ? Soft(i / 12.0 - 0.035, i / 12.0 + 0.01, v) * (0.45 + 0.55 * Math.Exp(-Math.Max(0, v - i / 12.0) * 5))
            : Soft(0.965, 1, v)));
        var span = Math.Min(g, Tau * 0.3 + 1.6 * u);
        if (span > 0.01) // the trail behind the hand, fading away backwards
        {
            const int slices = 40;
            for (var i = 0; i < slices; i++)
            {
                var from = g - Tau / 4 - span + span * i / slices;
                var share = (i + 0.5) / slices;
                Fill(x, c[(0.6 + 0.3 * u) * share, 0.3 * share], [default, Polar(from, r * 0.7), Polar(from + span / slices, r * 0.7)]);
            }
        }
        if (hold > 0) GlowAt(x, 0, 0, r * 1.25, c, 0.75 * hold, 0.5);
        foreach (var (angle, length, width) in new[] { (-Tau / 12 * (1 - v), r * 0.62, 18.0), (g, r * 0.88, 16.0) })
        {
            Move(x, 0, 0, angle);
            Hand(x, length, width, c);
            Back(x);
        }
        x.DrawEllipse(Brush(c[1, 0.7]), Line(c[1, -0.2], 3), default, 8, 8);
        Back(x, 5);
    }

    /// <summary>The face flashes and fades where it is, and blades of light fan out.</summary>
    private static void Breaking(DrawingContext x, double go, Paint c)
    {
        var f = go / 0.98;
        var left = 1 - Soft(0.35, 0.95, f);
        var cool = Turn(c, 180);
        GlowAt(x, 0, 0, 300 + 340 * Ease(go / 0.3), c, 0.8 * (1 - Soft(0, 0.6, f)), 0.4);
        var fade = 1 - Soft(0, 0.3, go);
        if (fade > 0)
        {
            var z = 1 + 0.12 * Ease(go / 0.3);
            x.PushOpacity(fade);
            x.PushTransform(new ScaleTransform(z, z));
            Dial(x, c, _ => 1);
            Back(x);
        }
        for (var i = 0; i < 36; i++)
        {
            var main = i % 3 == 0;
            var late = main ? 0 : 0.03 + i % 3 * 0.03;
            var q = Clamp((go - late) / 0.62);
            if (q is <= 0 or >= 1) continue;
            var length = (main ? 330 : 190) * (1 - q * 0.45);
            var d = Ease(q) * (main ? 560 : 430) + 30;
            var tone = main ? c : cool;
            Move(x, 0, 0, i / 36.0 * Tau + 0.5 * Ease(q));
            x.PushTransform(new TranslateTransform(0, -d));
            Blade(x, length * 1.3, (main ? 26 : 13) * (1 - q), tone[0.4 * (1 - q), 0.1]);
            Blade(x, length, (main ? 15 : 8) * (1 - q), tone[1 - q * q, 0.75]);
            Back(x, 3);
        }
        for (var i = 0; i < 90; i++)
        {
            var random = Rng(i * 7 + 31);
            var g = random() * Tau;
            var d = Ease(go / (0.6 + random() * 0.4)) * (90 + random() * 560);
            var z = (1.5 + random() * 3.5) * left;
            x.DrawEllipse(Brush(c[left, 0.3 + random() * 0.6]), null, new Point(Math.Cos(g + go * 0.7) * d, Math.Sin(g + go * 0.7) * d * 0.85), z, z);
        }
    }

    // ----- round a quickslot, in cell units -----

    private static void Edge(DrawingContext x, Paint c, double alpha, double reach = 0.04, double width = 0.05, double light = 0.3) =>
        x.DrawRoundedRectangle(null, Line(c[alpha, light], width), new Rect(-reach, -reach, 1 + 2 * reach, 1 + 2 * reach), 0.13, 0.13);

    /// <summary>The ready glow the burst leaves behind.</summary>
    private static void After(DrawingContext x, Paint c, double go)
    {
        if (go <= 0) return;
        var k = 1 - Soft(0.75, 1, go);
        Halo(x, 1, 0.3, c, 0.75 * k);
        Edge(x, c, k, 0.04, 0.07);
    }

    private static void Bang(DrawingContext x, double go, Paint c, int count, int seed)
    {
        if (go <= 0) return;
        Outside(x, 1, 2);
        Flare(x, 0.5, 0.5, go, 1.15, c, 1);
        Shock(x, 0.5, 0.5, go, 0.6, 1.5, c, 0.09, 0.42);
        Shock(x, 0.5, 0.5, go - 0.08, 0.6, 1.5, c, 0.09, 0.42);
        Sparks(x, 0.5, 0.5, go, count, 1.5, c, seed, 0.075, 0.6, 1, 0.2);
        x.Pop();
    }

    private static void StarIcon(DrawingContext x, double t, Paint c)
    {
        var a = Wrap(t, IconCycle);
        var go = a - IconBang;
        var warm = Turn(c, 200);
        if (go < 0)
        {
            double p = a / IconBang, hush = Soft(1.75, 1.95, a);
            Halo(x, 1, 0.3, c, 0.75 * p * (1 - hush * 0.8));
            Edge(x, c, 0.2 + 0.8 * p * (1 - hush * 0.6), 0.04, 0.03 + 0.06 * p);
            Outside(x, 1, 2);
            for (var i = 0; i < 38; i++) // specks of light are pulled in
            {
                var r = Rng(i * 5 + 2);
                var f = (a - r() * 1.15) / 0.75;
                if (f is <= 0 or >= 1) continue;
                var from = r() * Tau;
                Point At(double v)
                {
                    double d = 1.35 - 0.8 * Math.Pow(v, 1.6), g = from + 1.5 * v * v;
                    return new Point(0.5 + Math.Cos(g) * d, 0.5 + Math.Sin(g) * d);
                }
                var color = (i % 3 != 0 ? c : warm)[Math.Min(1, f * 4), 0.5];
                Comet(x, color, 0.045 + r() * 0.04, At, Math.Max(0, f - 0.3), f);
            }
            x.Pop();
            return;
        }
        After(x, c, go);
        Outside(x, 1, 2);
        var wide = 0.12 * (1 - Ease(go / 0.55));
        if (wide > 0.003)
        {
            var length = 1.75 * Ease(go / 0.15);
            foreach (var turn in new[] { 0, Tau / 4 })
            {
                Move(x, 0.5, 0.5, turn);
                Fill(x, c[1, 0.85], [new(-length, 0), new(0, -wide), new(length, 0), new(0, wide)]);
                Back(x);
            }
        }
        x.Pop();
        Bang(x, go, c, 22, 12);
    }

    private static void SpellIcon(DrawingContext x, double t, Paint c)
    {
        var a = Wrap(t, IconCycle);
        var go = a - IconBang;
        if (go < 0)
        {
            double p = Clamp(a / 1.6), k = Soft(1.65, 1.95, a), radius = 1.02 - 0.26 * k;
            Halo(x, 1, 0.3, c, 0.15 + 0.45 * p + 0.3 * k);
            Outside(x, 1, 2);
            x.PushTransform(new TranslateTransform(0.5, 0.5));
            foreach (var (r, width, from) in new[] { (radius, 0.045, 0.0), (radius * 0.74, 0.03, 2.0) })
            {
                Arc(x, Line(c[0.3], width * 2.6, PenLineCap.Round), r, from, p);
                Arc(x, Line(c[1, 0.6], width, PenLineCap.Round), r, from, p);
            }
            Move(x, 0, 0, a * 0.4 + Math.Pow(Math.Max(0, a - 1.2), 3) * 6);
            for (var i = 0; i < 10; i++) // runes are written one by one
            {
                var f = Clamp(p * 12 - 1 - i);
                if (f <= 0) continue;
                x.PushTransform(new RotateTransform(i * 36));
                x.PushTransform(new TranslateTransform(0, -radius * 0.87));
                Rune(x, Line(c[f, 0.8], 0.035, PenLineCap.Round), i, 0.085);
                Back(x);
            }
            Back(x, 4);
            return;
        }
        After(x, c, go);
        var past = go / 0.65;
        if (past < 1)
        {
            Outside(x, 1, 2);
            Move(x, 0.5, 0.5, 2 + go * 2);
            for (var i = 0; i < 10; i++)
            {
                x.PushTransform(new RotateTransform(i * 36));
                x.PushTransform(new TranslateTransform(0, -(0.66 + 0.75 * Ease(past))));
                Rune(x, Line(c[1 - past, 0.8], 0.045, PenLineCap.Round), i, 0.11);
                Back(x);
            }
            Back(x, 3);
        }
        Bang(x, go, c, 16, 15);
    }
}
