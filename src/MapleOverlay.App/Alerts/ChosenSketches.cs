using System.Windows;
using System.Windows.Media;
using MapleOverlay.Core.Alerts;
using Point = System.Windows.Point;

namespace MapleOverlay.App.Alerts;

/// <summary>
/// The second set of drawn looks the maintainer picked: four frames that draw in and hold (branch, thorns, bamboo,
/// deco), five screen effects (three chaos slashes, diamond dust, ravens) and five quickslot looks. Ported from the
/// canvas previews with the same numbers and random seeds. A screen is 1280 wide and <c>h</c> high; a quickslot look
/// is drawn in cell units, the icon being the square from 0 to 1.
/// </summary>
internal static partial class Sketches
{
    /// <summary>How far past the cell these quickslot looks reach (share of the cell): their slashes, sparks and shards fly well out.</summary>
    public const double ReachShare = 0.7;

    // ----- helpers -----

    private static void Polyline(DrawingContext x, Pen pen, IReadOnlyList<Point> points) => x.DrawGeometry(null, pen, Shape(g =>
    {
        g.BeginFigure(points[0], isFilled: false, isClosed: false);
        g.PolyLineTo(points.Skip(1).ToList(), isStroked: true, isSmoothJoin: false);
    }));

    private static void Fill(DrawingContext x, Color color, IReadOnlyList<Point> points) => x.DrawGeometry(Brush(color), null, Shape(g =>
    {
        g.BeginFigure(points[0], isFilled: true, isClosed: true);
        g.PolyLineTo(points.Skip(1).ToList(), isStroked: false, isSmoothJoin: false);
    }));

    private static void Move(DrawingContext x, double a, double b, double angle = 0)
    {
        x.PushTransform(new TranslateTransform(a, b));
        x.PushTransform(new RotateTransform(angle * 360 / Tau));
    }

    private static void Back(DrawingContext x, int pushes = 2)
    {
        for (var i = 0; i < pushes; i++)
        {
            x.Pop();
        }
    }

    /// <summary>The last <paramref name="n"/> of a steady series: index, age and its own random numbers.</summary>
    private static void Burst(double t, double rate, int n, Action<int, double, Func<double>> draw)
    {
        for (var j = n - 1; j >= 0; j--)
        {
            var i = (int)Math.Floor(t * rate) - j;
            if (i >= 0) draw(i, t - i / rate, Rng(i * 71 + 13));
        }
    }

    /// <summary>Every round of length <paramref name="cycle"/> still showing: its number, age and random numbers.</summary>
    private static void Rounds(double t, double cycle, double life, Action<int, double, Func<double>> draw)
    {
        var now = t + 0.02;
        for (var n = (int)Math.Max(0, Math.Floor((now - life) / cycle)); n * cycle <= now; n++)
        {
            draw(n, now - n * cycle, Rng(n * 31 + 8));
        }
    }

    // ----- frames: each draws in once, then holds still -----

    private static void Petal(DrawingContext x, Color color, double r, double w) => x.DrawGeometry(Brush(color), null, Shape(g =>
    {
        g.BeginFigure(new Point(0, 0), isFilled: true, isClosed: true);
        g.BezierTo(new Point(w, -r * 0.3), new Point(w * 1.05, -r * 0.82), new Point(w * 0.18, -r * 0.95), isStroked: false, isSmoothJoin: true);
        g.LineTo(new Point(0, -r * 0.88), isStroked: false, isSmoothJoin: false);
        g.LineTo(new Point(-w * 0.18, -r * 0.95), isStroked: false, isSmoothJoin: false);
        g.BezierTo(new Point(-w * 1.05, -r * 0.82), new Point(-w, -r * 0.3), new Point(0, 0), isStroked: false, isSmoothJoin: true);
    }));

    /// <summary>A line that thins (or thickens) from <paramref name="w0"/> to <paramref name="w1"/>.</summary>
    private static void Taper(DrawingContext y, IReadOnlyList<Point> points, double w0, double w1, Color color)
    {
        var n = points.Count - 1;
        var left = new Point[points.Count];
        var right = new Point[points.Count];
        for (var i = 0; i <= n; i++)
        {
            Point p = points[i], q = points[Math.Min(n, i + 1)], o = points[Math.Max(0, i - 1)];
            var g = Math.Atan2(q.Y - o.Y, q.X - o.X) + Tau / 4;
            var w = (w0 + (w1 - w0) * i / n) / 2;
            left[i] = new Point(p.X + Math.Cos(g) * w, p.Y + Math.Sin(g) * w);
            right[n - i] = new Point(p.X - Math.Cos(g) * w, p.Y - Math.Sin(g) * w);
        }
        Fill(y, color, [.. left, .. right]);
    }

    private static void BranchScreen(DrawingContext y, double h, double p, Paint c)
    {
        const double seed = 12, step = 21, reach = 84, sway = 13, swayRate = 0.016;
        double x0 = 12, y0 = 12, w = ScreenWidth - 24, height = h - 24;
        var r = Rng((int)seed);
        var wood = new List<(List<Point> Points, double From, double To, double Width)>();
        var buds = new List<(double X, double Y, double Size, double When)>();
        foreach (var (from, to) in new[] { (-0.03, 0.24), (-0.02, -0.13), (0.47, 0.73), (0.48, 0.37) })
        {
            var n = (int)Math.Round(Math.Abs(to - from) * 2 * (w + height) / step);
            var main = new List<Point>();
            for (var i = 0; i <= n; i++)
            {
                var (a, b, g) = Around(from + (to - from) * i / n, x0, y0, w, height);
                var k = Math.Sin(i * step * swayRate + seed) * sway + Math.Sin(i * step * swayRate * 2.3) * sway * 0.45;
                main.Add(new Point(a + Math.Cos(g + Tau / 4) * k, b + Math.Sin(g + Tau / 4) * k));
                if (i == 0 || i >= n || !(r() < 0.3)) continue;
                var u = (double)i / n;
                var way = g + (to > from ? 0 : Math.PI);
                var side = r() < 0.8 ? 1 : -1;
                var q = way + (to > from ? 1 : -1) * side * (0.45 + r() * 0.5);
                double e = main[i].X, f = main[i].Y;
                var twig = new List<Point> { new(e, f) };
                var length = reach * (0.5 + r() * 0.7) * (1 - u * 0.4);
                for (var j = 0; j < 4; j++)
                {
                    q += (r() - 0.5) * 0.7;
                    e += Math.Cos(q) * length / 4;
                    f += Math.Sin(q) * length / 4;
                    twig.Add(new Point(e, f));
                    if (r() < 0.5) buds.Add((e, f, 0.6 + r() * 0.6, 0.15 + u * 0.6 + j * 0.04));
                }
                wood.Add((twig, u * 0.7, u * 0.7 + 0.2, 0.45 * (1 - u * 0.6)));
                buds.Add((e, f, 0.8 + r() * 0.5, 0.3 + u * 0.6));
            }
            wood.Add((main, 0, 0.8, 1));
        }

        const double wide = 13, flower = 12;
        foreach (var (k, light) in new[] { (1.5, 0.55), (1.0, -0.72) })
        {
            foreach (var (points, from, to, q) in wood)
            {
                var f = Clamp((p - from) / (to - from));
                if (f <= 0) continue;
                var n = (int)Math.Max(1, Math.Round((points.Count - 1) * f));
                Taper(y, points.GetRange(0, n + 1), wide * q * (k > 1 ? 1.25 : 1) + (k > 1 ? wide * 0.25 : 0), wide * q * 0.3 * k, c[k > 1 ? 0.7 : 1, light]);
            }
        }
        for (var i = 0; i < buds.Count; i++)
        {
            var (a, b, size, when) = buds[i];
            var f = Ease((p - when) / 0.12);
            if (f <= 0) continue;
            Move(y, a, b, i * 1.3);
            y.PushTransform(new ScaleTransform(flower * size * f, flower * size * f));
            for (var k = 0; k < 5; k++)
            {
                y.PushTransform(new RotateTransform((k + 1) * 72));
                Petal(y, c[0.97, i % 3 != 0 ? 0.62 : 0.35], 1, 0.42);
                y.Pop();
            }
            y.DrawEllipse(Brush(c[1, -0.25]), null, new Point(0, 0), 0.2, 0.2);
            Back(y, 3);
        }
    }

    /// <summary>A point d of the way round a rounded box, and the outward angle there.</summary>
    private static (double X, double Y, double Out) Rounded(double d, double x0, double y0, double w, double h, double r)
    {
        double a = w - 2 * r, b = h - 2 * r, q = r * Tau / 4;
        var v = Wrap(d, 1) * (2 * (a + b) + 4 * q);
        foreach (var (length, cx, cy, tx, ty, g) in new[]
        {
            (a, x0 + r, y0, 1.0, 0.0, -Tau / 4), (b, x0 + w, y0 + r, 0.0, 1.0, 0.0),
            (a, x0 + w - r, y0 + h, -1.0, 0.0, Tau / 4), (b, x0, y0 + h - r, 0.0, -1.0, Tau / 2),
        })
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

    private static void ThornScreen(DrawingContext y, double h, double p, Paint c)
    {
        const double w = ScreenWidth;
        const int count = 150;
        for (var v = 0; v < 3; v++)
        {
            for (var q = 0; q < 4; q++)
            {
                if (p * 1.15 - v * 0.07 <= 0) continue;
                var points = new Point[count + 1];
                for (var i = 0; i <= count; i++)
                {
                    var d = (double)i / count * 0.25 + q * 0.25;
                    var (a, b, g) = Rounded(d, 21, 21, w - 42, h - 42, 46);
                    var o = Math.Sin(d * Tau * (17 + v * 2) + v * 2.1) * (9 + v * 2) + Math.Sin(d * Tau * 5 + v) * 5;
                    points[i] = new Point(a + Math.Cos(g) * o, b + Math.Sin(g) * o);
                }
                var n = (int)Math.Max(2, Math.Round(count * Ease(p * 1.15 - v * 0.07)));
                var cut = points[..(n + 1)];
                double width = v switch { 0 => 9, 1 => 7, _ => 5 };
                foreach (var (k, color) in new[] { (1.7, c[0.5, 0.15]), (1.15, c[1, -0.35]), (0.85, c[1, -0.82]) })
                {
                    for (var i = 7 + v * 2; i < n; i += 9)
                    {
                        var (a, b) = (cut[i].X, cut[i].Y);
                        var next = cut[Math.Min(i + 1, cut.Length - 1)];
                        var g = Math.Atan2(next.Y - b, next.X - a);
                        var turn = g + (i / 9 % 2 != 0 ? 1 : -1) * 1.15;
                        var length = (13 + i * 7 % 5 * 2.2) * (k > 1.5 ? 1.12 : k > 1 ? 1.04 : 1);
                        var z = width * 0.55 * k;
                        Fill(y, color, [new(a - Math.Cos(g) * z, b - Math.Sin(g) * z), new(a + Math.Cos(turn) * length, b + Math.Sin(turn) * length), new(a + Math.Cos(g) * z, b + Math.Sin(g) * z)]);
                    }
                    Polyline(y, Line(color, width * k, PenLineCap.Round), cut);
                }
                Polyline(y, Line(c[0.7, 0.35], 1.3, PenLineCap.Round), cut.Select(pt => new Point(pt.X - width * 0.2, pt.Y - width * 0.22)).ToArray());
            }
        }
    }

    private static void BambooScreen(DrawingContext y, double h, double p, Paint c)
    {
        const double w = ScreenWidth;

        void Leaf(double a, double b, double g, double l, Color color)
        {
            if (l <= 0) return;
            Move(y, a, b, g);
            y.DrawGeometry(Brush(color), null, Shape(s =>
            {
                s.BeginFigure(new Point(0, 0), isFilled: true, isClosed: true);
                s.BezierTo(new Point(l * 0.25, -l * 0.15), new Point(l * 0.7, -l * 0.1), new Point(l, 0), isStroked: false, isSmoothJoin: false);
                s.BezierTo(new Point(l * 0.7, l * 0.06), new Point(l * 0.25, l * 0.12), new Point(0, 0), isStroked: false, isSmoothJoin: false);
            }));
            y.DrawLine(Line(c[0.6, 0.6], 0.8, PenLineCap.Round), new Point(l * 0.05, 0), new Point(l * 0.9, 0));
            Back(y);
        }

        var later = new List<(double A, double B, double G, double U, double V, double Z)>();
        foreach (var (a, wide, k, tilt) in new[]
        {
            (12.0, 17.0, 0, 0.05), (40.0, 13.0, 1, 0.02), (66.0, 8.0, 2, 0.035), (w - 12, 16.0, 3, -0.045), (w - 38, 11.0, 4, -0.02), (w - 60, 7.0, 5, -0.03),
        })
        {
            var r = Rng(k + 21);
            double top = h + 20 - (h + 40) * Ease(p * 1.3 - k % 3 * 0.12), segment = 74 + r() * 26;
            if (p * 1.3 <= k % 3 * 0.12) continue;
            double At(double b) => a + (h - b) * tilt * 0.35 + Math.Sin(b / 260 + k) * 4;
            for (var b = h + 30 - r() * 40; b > top; b -= segment)
            {
                var b2 = Math.Max(top, b - segment + 3);
                var fill = new LinearGradientBrush
                {
                    MappingMode = BrushMappingMode.Absolute, StartPoint = new Point(At(b) - wide / 2, 0), EndPoint = new Point(At(b) + wide / 2, 0),
                    GradientStops = [new(c[0.96, -0.5], 0), new(c[0.96, 0.3], 0.3), new(c[0.96, -0.02], 0.55), new(c[0.96, -0.62], 1)],
                };
                Polygon(y, fill, null, new(At(b) - wide / 2, b), new(At(b2) - wide / 2, b2), new(At(b2) + wide / 2, b2), new(At(b) + wide / 2, b));
                y.DrawRoundedRectangle(Brush(c[1, 0.5]), null, new Rect(At(b) - wide * 0.6, b - 2, wide * 1.2, 4), 2, 2);
                if (r() < 0.62 && b < h - 20) later.Add((At(b), b, a < w / 2 ? 0 : Math.PI, r(), r(), r()));
            }
        }
        var grown = Ease(p * 3 - 1.7);
        foreach (var (a, b, g, u, v, z) in later)
        {
            for (var i = 0; i < 4 && grown > 0; i++)
            {
                var light = ((int)(i + z * 4) % 4) switch { 0 => -0.3, 1 => -0.05, 2 => 0.2, _ => -0.45 };
                Leaf(a, b, g + (g != 0 ? -1 : 1) * (0.75 - i * 0.42 + u * 0.4), (34 + v * 26 - Math.Abs(i - 1.5) * 6) * grown, c[0.94, light]);
            }
        }
        var top2 = Ease(p * 2 - 0.9);
        if (top2 <= 0) return;
        foreach (var (a, d) in new[] { (0.0, 1), (w, -1) })
        {
            var r = Rng((int)a + 5);
            for (var i = 0; i < 17; i++)
            {
                var u = r() * 210;
                Leaf(a + d * u, -6 + r() * 10, d > 0 ? 0.5 + r() * 0.9 : Math.PI - 0.5 - r() * 0.9, (44 + r() * 34) * (1 - u / 420) * top2,
                    c[0.93, (i % 3) switch { 0 => -0.35, 1 => 0, _ => 0.22 }]);
            }
        }
    }

    private static void DecoScreen(DrawingContext y, double h, double p, Paint c)
    {
        const double w = ScreenWidth;
        var e = Ease(p * 1.3);
        Pen Gold(double width, double light, double a = 1) => Line(c[a, light], width, PenLineCap.Round);
        static Geometry QuarterArc(double r, bool filled) => Shape(g =>
        {
            g.BeginFigure(filled ? new Point(0, 0) : new Point(r, 0), isFilled: filled, isClosed: filled);
            if (filled) g.LineTo(new Point(r, 0), isStroked: false, isSmoothJoin: false);
            g.ArcTo(new Point(0, r), new System.Windows.Size(r, r), 0, isLargeArc: false, SweepDirection.Clockwise, isStroked: !filled, isSmoothJoin: false);
        });

        foreach (var (a, b, u, v, k) in new[] { (0.0, 0.0, 1, 1, 1.0), (w, 0.0, -1, 1, 0.82), (w, h, -1, -1, 0.78), (0.0, h, 1, -1, 1.0) })
        {
            y.PushTransform(new TranslateTransform(a, b));
            y.PushTransform(new ScaleTransform(u * k, v * k));
            if (e > 0)
            {
                y.DrawGeometry(Brush(c[0.62, -0.85]), null, QuarterArc(118 * e, filled: true));
                foreach (var (radius, width) in new[] { (118.0, 4.0), (108.0, 1.6), (70.0, 2.6), (38.0, 2.6) })
                {
                    y.DrawGeometry(null, Gold(width, radius == 108 ? 0.7 : 0.25), QuarterArc(radius * e, filled: false));
                }
            }
            for (var i = 0; i < 9; i++)
            {
                double g = (i + 0.5) / 9 * Tau / 4, r0 = 38 * e, r1 = (i % 2 != 0 ? 104 : 70) * e;
                y.DrawLine(Gold(i % 2 != 0 ? 2.4 : 1.4, 0.45), new Point(Math.Cos(g) * r0, Math.Sin(g) * r0), new Point(Math.Cos(g) * r1, Math.Sin(g) * r1));
            }
            for (var i = 0; i < 5; i++)
            {
                double g = (i + 0.5) / 5 * Tau / 4, radius = 88 * e;
                Point At(double m, double n) => new(Math.Cos(g) * (radius + m) - Math.Sin(g) * n, Math.Sin(g) * (radius + m) + Math.Cos(g) * n);
                Fill(y, c[1, 0.7], [At(-7, 0), At(0, -4), At(7, 0), At(0, 4)]);
            }
            Back(y);
        }
        foreach (var (o, width, light) in new[] { (9.0, 4.0, 0.2), (17.0, 1.6, 0.7), (25.0, 1.6, 0.3) })
        {
            foreach (var s in new[] { 1, -1 })
            {
                Point[] top = [new(w / 2 + s * (w / 2 - 122) * (1 - e), o), new(w / 2 + s * (w / 2 - 122), o)];
                Point[] side = [new(o, h / 2 + s * (h / 2 - 122) * (1 - e)), new(o, h / 2 + s * (h / 2 - 122))];
                Point[] Mirror(Point[] m) => m.Select(pt => new Point(w - pt.X, h - pt.Y)).ToArray();
                foreach (var pen in new[] { Gold(width * 1.9, -0.85, 0.55), Gold(width, light) })
                {
                    foreach (var line in new[] { top, Mirror(top), side, Mirror(side) })
                    {
                        y.DrawLine(pen, line[0], line[1]);
                    }
                }
            }
        }
        var mid = Ease(p * 2 - 1);
        if (mid <= 0) return;
        foreach (var (a, b, g) in new[] { (w / 2, 17.0, 0.0), (w - 17, h / 2, Tau / 4), (w / 2, h - 17, Tau / 2), (17.0, h / 2, -Tau / 4) })
        {
            Move(y, a, b, g);
            y.PushTransform(new ScaleTransform(mid, mid));
            for (var k = 3; k >= 1; k--)
            {
                Fill(y, k % 2 != 0 ? c[1, k > 1 ? 0.05 : 0.75] : c[1, -0.8], [new(-15 * k, 0), new(0, -12 - k * 2), new(15 * k, 0), new(0, 7 * k + 4)]);
            }
            Back(y, 3);
        }
    }

    // ----- chaos slashes -----

    private sealed record Gash(
        Point[] Mass, Point[][] Tongues, Point[][] Dark, Point[][] Pale, Point[] Core,
        (double V, double Length, Point[] Points)[] Arms, Point[][] Shreds, (double U, double V, double Z, double L)[] Specks);

    private static readonly Gash[] Gashes = Enumerable.Range(0, 6).Select(i => MakeGash(i * 19 + 7)).ToArray();

    /// <summary>One slash in its own units: length 1 along x, half width 1 across.</summary>
    private static Gash MakeGash(int seed)
    {
        var r = Rng(seed);
        List<(double U, double E)> Side(double n, double pow, double wild)
        {
            var outline = new List<(double U, double E)> { (-0.5, 0) };
            var u = -0.5;
            while ((u += (0.35 + r() * 1.3) / n) < 0.47)
            {
                var e = Math.Pow(Math.Sin(Math.PI * Math.Pow(u + 0.5, 0.85)), pow) * (1 - wild + r() * wild);
                outline.Add((u, e));
                if (r() < 0.4)
                {
                    outline.Add((u + 0.012 + r() * 0.02, e * (1.25 + r() * 0.5)));
                    outline.Add((u + 0.02 + r() * 0.012, e * 0.8));
                }
            }
            outline.Add((0.5, 0));
            return outline.OrderBy(q => q.U).ToList();
        }
        Point[] Shard(double mid, double w, double n, double pow, double wild, double bend)
        {
            Point At(double u, double v) => new(u, mid + bend * (u * u * 4 - 1) + v * w);
            var upper = Side(n, pow, wild);
            var lower = Side(n, pow, wild);
            lower.Reverse();
            return [.. upper.Select(q => At(q.U, -q.E)), .. lower.Select(q => At(q.U, q.E))];
        }
        Point[] Sliver(double u, double v, double l, double z) =>
            [new(u - l / 2, v), new(u - l * 0.1, v - z), new(u + l / 2, v + (r() - 0.5) * 0.04), new(u + l * 0.05, v + z * 0.8)];
        static T[] Many<T>(int n, Func<int, T> make) => Enumerable.Range(0, n).Select(make).ToArray();

        var mass = Shard(0, 0.8, 15, 0.5, 0.45, 0.12);
        var tongues = Many(11, i =>
        {
            double v = -0.9 + i * 0.18, l = 0.3 + r() * 0.45 * (1.2 - Math.Abs(v) * 0.6);
            return Sliver(0.28 + r() * 0.14, v, l, 0.05 + r() * 0.06);
        });
        var dark = Many(13, _ => Sliver((r() - 0.5) * 0.6, (r() - 0.5) * 1.25, 0.18 + r() * 0.4, 0.025 + r() * 0.035));
        var pale = Many(9, _ => Sliver((r() - 0.6) * 0.5, (r() - 0.5) * 0.8, 0.15 + r() * 0.4, 0.02 + r() * 0.03));
        var core = Shard(0.02, 0.3, 9, 1.1, 0.5, 0.1);
        double[] rows = [-0.7, -0.22, 0.28, 0.74], lengths = [0.78, 1.08, 1, 0.7], widths = [0.17, 0.23, 0.2, 0.14];
        var arms = Many(4, i => (rows[i], lengths[i], Shard(rows[i], widths[i], 17, 0.75, 0.55, 0.1)));
        var shreds = Many(16, _ =>
        {
            double u = r() - 0.5, v = (r() - 0.5) * 2, z = 0.02 + r() * 0.035;
            return new Point[] { new(u - z, v), new(u + z * 0.3, v - z * (2 + r() * 4)), new(u + z * 1.4, v + z), new(u, v + z * 3) };
        });
        var specks = Many(22, _ => ((r() - 0.5) * 1.25, (r() - 0.5) * 2.6, 0.3 + r(), r()));
        return new Gash(mass, tongues, dark, pale, core, arms, shreds, specks);
    }

    /// <summary>The hottest part of a slash: a red glow gets a hot yellow core, as in the preview.</summary>
    private static Color Hot(Paint c, double al, double l = 0.72) => c.R >= 0xE0 && c.G <= 0x50 && c.B <= 0x50
        ? Color.FromArgb((byte)Math.Round(Clamp(al) * 255), 255, (byte)Math.Round(150 + l * 105), (byte)Math.Round(40 + l * 150))
        : c[al, l];

    private static void SlashPiece(DrawingContext x, Point[] points, double length, double w, Color color, double sx = 1, double sy = 1, double mid = 0) =>
        Fill(x, color, points.Select(p => new Point(p.X * length * sx, (mid + (p.Y - mid) * sy) * w)).ToArray());

    private static void SlashSmear(DrawingContext x, Gash q, double length, double w, double smear, bool flash, Paint c)
    {
        void Put(Point[] points, Color color, double sx = 1) => SlashPiece(x, points, length, w, color, sx);
        x.DrawGeometry(Brush(c[1, -0.94]), null, Shape(s =>
        {
            // the dark hook behind the claw
            s.BeginFigure(new Point(-length * 0.3, -w * 0.5), isFilled: true, isClosed: true);
            s.QuadraticBezierTo(new Point(-length * 0.62, -w * 0.9), new Point(-length * 0.56, w * 0.5), isStroked: false, isSmoothJoin: false);
            s.QuadraticBezierTo(new Point(-length * 0.47, w * 0.1), new Point(-length * 0.28, w * 0.55), isStroked: false, isSmoothJoin: false);
        }));
        foreach (var f in q.Tongues) Put(f, flash ? Hot(c, 1, 0.6) : c[1, 0]);
        Put(q.Mass, flash ? Hot(c, 1, 0.55) : c[0.96, -0.12]);
        if (!flash)
        {
            foreach (var f in q.Dark) Put(f, c[0.8, -0.8]);
            foreach (var f in q.Pale) Put(f, Hot(c, 0.9, 0.5));
        }
        Put(q.Core, Hot(c, 1, 0.55 + 0.4 * smear), 0.45 + 0.3 * smear);
    }

    private static void SlashArms(DrawingContext x, Gash q, double length, double w, double burn, double dark, Paint c)
    {
        foreach (var (v, len, points) in q.Arms)
        {
            var thin = 1 - burn * 0.6;
            SlashPiece(x, points, length, w, c[0.94, -0.95], len, 1.25 * thin, v);
            if (burn < 1) SlashPiece(x, points, length, w, Hot(c, 1 - burn, 0.45), len * 0.965, 0.92 * thin, v);
            SlashPiece(x, points, length, w, c[1, -0.04 - 0.55 * dark], len * 0.95, 0.72 * thin * (1 - burn * 0.35), v);
        }
    }

    private static void SlashShreds(DrawingContext x, Gash q, double length, double w, double d, Paint c)
    {
        foreach (var f in q.Shreds) SlashPiece(x, f, length, w, c[1, -0.95], d, d);
    }

    private static void SlashSpecks(DrawingContext x, Gash q, double length, double w, double fly, Paint c)
    {
        foreach (var (u, v, z, l) in q.Specks)
        {
            var e = z * w * 0.055;
            x.DrawRectangle(Brush(l > 0.6 ? Hot(c, 1, 0.8) : c[1, l > 0.3 ? 0 : -0.5]), null, new Rect(u * length * (0.7 + 0.5 * fly), v * w * (0.5 + 0.7 * fly), e * 1.6, e));
        }
    }

    /// <summary>A slash that lands at once, is a thick smear until about 0.3 s, scratches until about 1 s and black shreds after.</summary>
    private static void ChaosSlash(DrawingContext x, double a, double b, double g, double length, double w, double age, int k, Paint c)
    {
        if (age is < 0 or > 1.45) return;
        var q = Gashes[k % 6];
        Move(x, a, b, g);
        x.PushTransform(new ScaleTransform(1, k % 2 != 0 ? -1 : 1));
        double reach = 0.35 + 0.65 * Ease(age / 0.07), smear = 1 - Soft(0.16, 0.42, age), burn = Soft(0.45, 1.15, age);
        if (smear > 0)
        {
            x.PushTransform(new ScaleTransform(reach, 0.75 + 0.25 * smear));
            var flash = age < 0.05;
            x.PushOpacity(smear * 0.9);
            SlashSmear(x, q, length, w, smear, flash, c);
            Back(x);
        }
        double arms = Soft(0.06, 0.25, age), fade = 1 - Soft(0.95, 1.45, age);
        if (arms > 0)
        {
            x.PushOpacity(arms * fade);
            SlashArms(x, q, length, w, burn, Soft(0.75, 1.4, age), c);
            x.Pop();
        }
        if (age > 0.12)
        {
            x.PushOpacity(Math.Min(1, (age - 0.12) * 6) * fade * 0.9);
            var d = 1 + (age - 0.12) * 0.3;
            SlashShreds(x, q, length, w, d, c);
            x.Pop();
        }
        var fly = Ease(age / 0.9);
        x.PushOpacity((1 - Soft(0.5, 1.3, age)) * 0.95);
        SlashSpecks(x, q, length, w, fly, c);
        Back(x, 4);
    }

    private static readonly (double X, double Y, double Angle)[] ChaosHits =
    [
        (120, 88, -0.62), (1165, 640, -0.55), (1168, 92, 0.6), (112, 636, 0.58), (250, 40, -0.1), (1240, 505, 1.4),
        (1030, 684, 0.1), (38, 232, 1.66), (1010, 38, 0.12), (44, 480, 1.45), (262, 684, -0.12), (1240, 235, 1.72),
    ];

    /// <summary>The five or six strokes of a Chaos burst: angle, then offset as a share of the length.</summary>
    private static readonly (double Angle, double U, double V)[] Burst6 =
        [(-0.42, 0, 0.1), (0.44, 0, 0.1), (-0.05, 0, -0.13), (0.5, 0.02, -0.02), (-0.36, 0.02, 0), (1.5, -0.02, -0.04)];

    private static void ChaosScreen(DrawingContext x, double h, double t, Paint c)
    {
        const double cycle = 2.4;
        var now = t + 0.02;
        for (var n = (int)Math.Max(0, Math.Floor(now / cycle) - 1); n * cycle <= now; n++) // each round: twelve slashes, 0.09 s apart
        {
            var r = Rng(n * 31 + 8);
            for (var i = 0; i < ChaosHits.Length; i++)
            {
                var (a, b, g) = ChaosHits[i];
                double j = r(), z = r(), y = r();
                ChaosSlash(x, a + (j - 0.5) * 36, b * h / 720 + (z - 0.5) * 16, g + (y - 0.5) * 0.16 + (i % 3 == 1 ? Math.PI : 0), 310 + z * 60, 46 + j * 10, now - n * cycle - i * 0.09, i + n, c);
            }
        }
    }

    private static void BurstScreen(DrawingContext x, double h, double t, Paint c)
    {
        Rounds(t, 3, 2.1, (n, now, r) =>
        {
            for (var i = 0; i < Burst6.Length; i++)
            {
                var (g, u, v) = Burst6[i];
                ChaosSlash(x, ScreenWidth * 0.5 + u * 640, h * 0.5 + v * 640, g + (r() - 0.5) * 0.14 + (i % 2 != 0 ? Math.PI : 0), i == 5 ? 540 : 660, 88, now - i * 0.12, i + n, c);
            }
        });
    }

    // ----- ravens and diamond dust -----

    private static void Raven(DrawingContext x, double z, double flap, Color body, Color rim, bool wings = true, bool trunk = true)
    {
        var u = Math.Sin(flap);
        Geometry Wing(double s) => Shape(g =>
        {
            g.BeginFigure(new Point(0.3, -0.02), isFilled: true, isClosed: true);
            g.QuadraticBezierTo(new Point(0.2 + s * 0.1, -0.5 * u - 0.15), new Point(-0.05 + s * 0.12, -1.02 * u - 0.06), isStroked: true, isSmoothJoin: false);
            g.PolyLineTo(
                [
                    new(-0.24 + s * 0.1, -0.86 * u + 0.02), new(-0.3 + s * 0.1, -0.72 * u - 0.02), new(-0.42 + s * 0.08, -0.6 * u + 0.06),
                    new(-0.4 + s * 0.06, -0.4 * u), new(-0.48, -0.24 * u + 0.08), new(-0.28, 0.06),
                ], isStroked: true, isSmoothJoin: false);
        });
        var middle = Shape(g =>
        {
            g.BeginFigure(new Point(0.86, 0), isFilled: true, isClosed: true);
            g.LineTo(new Point(0.64, -0.05), isStroked: true, isSmoothJoin: false);
            g.QuadraticBezierTo(new Point(0.5, -0.17), new Point(0.3, -0.08), isStroked: true, isSmoothJoin: false);
            g.QuadraticBezierTo(new Point(-0.2, -0.1), new Point(-0.5, 0.02), isStroked: true, isSmoothJoin: false);
            g.PolyLineTo([new(-0.92, -0.03), new(-0.84, 0.06), new(-0.94, 0.13), new(-0.45, 0.13)], isStroked: true, isSmoothJoin: false);
            g.QuadraticBezierTo(new Point(0.1, 0.22), new Point(0.5, 0.08), isStroked: true, isSmoothJoin: false);
        });
        Geometry[] parts = [.. wings ? [Wing(1.6), Wing(0)] : Array.Empty<Geometry>(), .. trunk ? [middle] : Array.Empty<Geometry>()];
        x.PushTransform(new ScaleTransform(z, z));
        foreach (var (color, width) in new[] { (rim, 0.09), (body, 0.0) })
        {
            var fill = Brush(color);
            var pen = width > 0 ? Line(color, width) : null;
            foreach (var part in parts)
            {
                x.DrawGeometry(fill, pen, part);
            }
        }
        x.Pop();
    }

    private static void Feather(DrawingContext x, double l, double w, Paint c, double light)
    {
        var edge = Line(c[0.9, 0.75], w * 0.09, PenLineCap.Round);
        x.DrawGeometry(Brush(c[0.8, light]), edge, Shape(g =>
        {
            g.BeginFigure(new Point(0, 0), isFilled: true, isClosed: false);
            g.BezierTo(new Point(-w, -l * 0.3), new Point(-w * 0.9, -l * 0.85), new Point(w * 0.15, -l), isStroked: true, isSmoothJoin: false);
            g.BezierTo(new Point(w * 0.8, -l * 0.75), new Point(w * 0.75, -l * 0.25), new Point(0, 0), isStroked: true, isSmoothJoin: false);
        }));
        x.DrawLine(edge, new Point(0, -l * 0.06), new Point(w * 0.05, -l * 0.82));
    }

    private static void RavenScreen(DrawingContext x, double h, double t, Paint c, bool edges)
    {
        const double w = ScreenWidth;
        for (var i = 0; i < 22; i++)
        {
            var r = Rng(i * 23 + 4);
            double z = 17 + Math.Pow(r(), 2) * 34, speed = 120 + z * 4.2;
            var a = Wrap(r() * (w + 240) + t * speed, w + 240) - 120;
            var down = r();
            var b = 40 + down * (h - 150) + Math.Sin(t * 1.3 + i) * 20 - a / w * 40;
            if (edges)
            {
                // Level, along the top and the bottom in turn.
                b = (i % 2 == 0 ? 35 + down * 75 : h - 110 + down * 75) + Math.Sin(t * 1.3 + i) * 12;
            }
            x.PushOpacity(edges ? 1 : 0.42 + 0.58 * Soft(160, 470, Math.Abs(a - w / 2)));
            Move(x, a, b, (-0.1 + Math.Cos(t * 1.3 + i) * 0.13));
            Raven(x, z, t * (8 + r() * 4) + i * 2, c[1, -0.9], c[0.8, 0.15]);
            Back(x, 3);
        }
        for (var i = 0; i < 16; i++)
        {
            var r = Rng(i * 7 + 60);
            var a = ScreenBorder.Across(r(), w, edges) + Math.Sin(t * 1.5 + i) * 26;
            var b = Wrap(r() * h + t * (34 + r() * 30), h + 40) - 20;
            x.PushOpacity(0.75 * Clear(a, b, h, 0.4));
            Move(x, a, b, (Math.Sin(t * 1.5 + i) + i));
            Feather(x, 17 + r() * 13, 4.5, c, -0.8);
            Back(x, 3);
        }
    }

    private static void DustScreen(DrawingContext x, double h, double t, Paint c, bool edges)
    {
        const double w = ScreenWidth;
        for (var i = 0; i < 170; i++)
        {
            var r = Rng(i * 13 + 5);
            var a = Wrap(r() * w + t * (12 + r() * 26) + Math.Sin(t + i) * 10, w);
            var b = Wrap(r() * h + t * (16 + r() * 34), h);
            var twinkle = Math.Pow(Math.Max(0, Math.Sin(t * (2 + r() * 2.4) + r() * Tau)), 5);
            // They drift as ever, but with "Edges" they are only seen near one.
            var k = edges ? 1 - Soft(70, 180, EdgeOf(a, b, h)) : 0.38 + 0.62 * Soft(130, 450, Math.Abs(a - w / 2));
            if (k < 0.01)
            {
                continue;
            }
            // Faint by its colour: a PushOpacity for each speck took the graphics card 81% of its time.
            var strength = k * (0.35 + 0.65 * twinkle);
            if (twinkle > 0.12) Star(x, a, b, (5 + r() * 15) * twinkle, c, strength);
            else x.DrawEllipse(Brush(c[0.8 * strength, 0.6]), null, new Point(a, b), 1.6, 1.6);
        }
    }

    // ----- quickslot looks, in cell units -----

    private static void Flash(DrawingContext x, Paint c, double a, double light = 0.85)
    {
        if (a > 0) x.DrawRoundedRectangle(Brush(c[Math.Min(1, a), light]), null, new Rect(0, 0, 1, 1), 0.1, 0.1);
    }

    private static void Base(DrawingContext x, Paint c, double a)
    {
        Halo(x, 1, 0.3, c, a);
        Ring(x, 1, c, 0.9, 0.06);
    }

    private static double SquareEdge(double g) => 0.5 / Math.Max(Math.Abs(Math.Cos(g)), Math.Abs(Math.Sin(g)));

    private static readonly (Point[] Points, double Light, double Far, double Angle)[] Ice = MakeIce();

    private static (Point[] Points, double Light, double Far, double Angle)[] MakeIce()
    {
        var r = Rng(14);
        const int n = 10;
        Point At(double g, double k)
        {
            var radius = SquareEdge(g) * k;
            return new Point(0.5 + Math.Cos(g) * radius, 0.5 + Math.Sin(g) * radius);
        }
        var around = new (double Angle, double K)[n];
        for (var i = 0; i < n; i++)
        {
            var g = (i + r() * 0.6) / n * Tau;
            around[i] = (g, 0.42 + r() * 0.24);
        }
        var pieces = new List<(Point[], double, double, double)>();
        for (var i = 0; i < n; i++)
        {
            var (g, k) = around[i];
            var (h0, q) = around[(i + 1) % n];
            var h = h0 < g ? h0 + Tau : h0;
            var corner = new[] { 1, 3, 5, 7, 9 }.Select(j => j * Tau / 8).Where(z => z > g + 0.02 && z < h - 0.02).Take(1);
            Point[] rim = [At(g, 1), .. corner.Select(z => At(z, 1)), At(h, 1)];
            pieces.Add(([new Point(0.5, 0.5), At(g, k), At(h, q)], r(), 0.3, (g + h) / 2));
            var light = r();
            pieces.Add(([At(g, k), .. rim, At(h, q)], light, 0.8 + r() * 0.2, (g + h) / 2));
        }
        return [.. pieces];
    }

    /// <summary>Ices over from the rim, holds, then shatters.</summary>
    private static void FrozenIcon(DrawingContext x, double t, Paint c)
    {
        Base(x, c, 0.6);
        var age = Wrap(t, 2.8);
        var hit = age - 1.45;
        var edge = Line(c[0.95, 0.9], 0.022, PenLineCap.Round);
        foreach (var (points, light, far, angle) in Ice)
        {
            var seen = hit > 0 ? 1 - Soft(0.15, 0.75, hit) : Soft(0, 0.18, age - (1 - far) * 0.75);
            if (seen <= 0) continue;
            x.PushOpacity(seen);
            var pushes = 1;
            if (hit > 0)
            {
                double mx = points.Average(p => p.X), my = points.Average(p => p.Y), d = Ease(hit / 0.8) * (0.25 + far * 0.4);
                var k = 1 - 0.4 * Clamp(hit);
                Move(x, mx + Math.Cos(angle) * d, my + Math.Sin(angle) * d + hit * hit * 0.35, (light - 0.5) * hit * 7);
                x.PushTransform(new ScaleTransform(k, k));
                x.PushTransform(new TranslateTransform(-mx, -my));
                pushes += 4;
            }
            Polygon(x, Brush(c[0.42 + light * 0.25, 0.25 + light * 0.6]), edge, points);
            var corner = points[1];
            Fill(x, Color.FromArgb(56, 255, 255, 255), points.Take(3).Select(p => new Point(p.X * 0.8 + corner.X * 0.2, p.Y * 0.8 + corner.Y * 0.2)).ToArray());
            Back(x, pushes);
        }
        if (hit > 0) Flash(x, c, 0.8 * (1 - hit / 0.16), 0.95);
    }

    /// <summary>Unseen blades strike the frame and throw sparks.</summary>
    private static void ClashIcon(DrawingContext x, double t, Paint c)
    {
        Base(x, c, 0.4 + 0.35 * Math.Exp(-Wrap(t, 0.42) * 6));
        Burst(t + 0.01, 1 / 0.42, 4, (i, age, r) =>
        {
            var (a, b, heading) = Around(i * 0.382 + r() * 0.06, -0.03, -0.03, 1.06, 1.06);
            var away = heading - Tau / 4;
            if (age >= 1) return;
            for (var k = 0; k < 15; k++)
            {
                double g = away + (r() - 0.5) * 2.7, speed = 0.25 + r() * 0.42, z = 0.3 + r() * 0.7;
                Point At(double v) => new(a + Math.Cos(g) * speed * Ease(v), b + Math.Sin(g) * speed * Ease(v) + v * v * 0.3);
                var u = age / z;
                if (u >= 1) continue;
                x.DrawLine(Line(c[1 - u * u, 0.3 + 0.6 * r()], 0.05 * (1 - u * 0.7), PenLineCap.Round), At(Math.Max(0, u - 0.22)), At(u));
            }
            var spark = 1 - age / 0.2;
            if (spark <= 0) return;
            Move(x, a, b, (heading + 0.4));
            Star(x, 0, 0, 0.42 * spark + 0.06, c);
            Back(x);
        });
    }

    /// <summary>Streaks spiral in, then the icon lights up.</summary>
    private static void VortexIcon(DrawingContext x, double t, Paint c)
    {
        const double cycle = 1.3;
        var u = Wrap(t, cycle) / cycle;
        Halo(x, 1, 0.3, c, 0.35 + 0.55 * Math.Exp(-u * 5));
        Outside(x, 1, ReachShare);
        for (var i = 0; i < 16; i++)
        {
            var r = Rng(i + 3);
            var f = Wrap(t / 0.8 + r(), 1);
            var g0 = i / 16.0 * Tau + r() * 0.3;
            Point At(double q)
            {
                var g = g0 + q * 2.1;
                var radius = SquareEdge(g) * 0.5 + 0.3 + (1 - q) * 0.42;
                return new Point(0.5 + Math.Cos(g) * radius, 0.5 + Math.Sin(g) * radius);
            }
            var streak = Enumerable.Range(0, 10).Select(k => At(Math.Max(0, f - 0.36 + k * 0.04))).ToArray();
            x.PushOpacity(Math.Min(1, f * 5));
            Taper(x, streak, 0, 0.13, c[0.5, 0]);
            Taper(x, streak, 0, 0.065, c[1, 0.75]);
            x.Pop();
        }
        x.Pop();
        Ring(x, 1, c, 1, 0.06 + 0.05 * Math.Exp(-u * 6));
        Flash(x, c, 0.55 * Math.Exp(-u * 11), 0.9);
    }

    /// <summary>Six slashes tear across the icon, then clear.</summary>
    private static void BurstIcon(DrawingContext x, double t, Paint c)
    {
        Halo(x, 1, 0.3, c, 0.5 + 0.4 * Math.Exp(-Wrap(t, 2.2) * 2));
        Ring(x, 1, c, 1, 0.06);
        Rounds(t, 2.2, 2, (n, now, r) =>
        {
            for (var i = 0; i < Burst6.Length; i++)
            {
                var (g, u, v) = Burst6[i];
                ChaosSlash(x, 0.5 + u, 0.5 + v, g + (r() - 0.5) * 0.14 + (i % 2 != 0 ? Math.PI : 0), 1.45, 0.2, now - i * 0.1, i + n, c);
            }
        });
    }

    /// <summary>Draws a look made in cell units on a cell of side <paramref name="s"/>.</summary>
    private static Action<DrawingContext, double> InCells(double s, Action<DrawingContext, double> draw) => (x, t) =>
    {
        x.PushTransform(new ScaleTransform(s, s));
        draw(x, t);
        x.Pop();
    };
}
