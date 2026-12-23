using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Point = System.Windows.Point;

namespace MapleOverlay.App.Alerts;

/// <summary>
/// The brush looks: a paper talisman painted with a star that blows apart or burns away (screen), and a Zen circle
/// (quickslot). Ported from the canvas previews with the same numbers and random seeds. The talisman is drawn in its own
/// units, centred on 0, 0.
/// </summary>
internal static partial class Sketches
{
    private const double PaperWidth = 250, PaperHeight = 440, PaperPad = 14;

    /// <summary>How long the star takes to paint, and the pause before the talisman goes off, in seconds.</summary>
    private const double PaintSeconds = 1.15, ChargeSeconds = 0.28;

    /// <summary>Pixels per unit of the kept picture of the finished talisman.</summary>
    private const double PaperScale = 2;

    /// <summary>How long one round of each talisman takes, from the slap to the next one.</summary>
    private const double TalismanBurstCycle = 3, TalismanBurnCycle = 3.5;

    // ----- the brush: a wet body with a ragged edge, then many bristles that each run dry at their own point -----

    private static void Brush(DrawingContext x, IReadOnlyList<Point> points, double w, double p, Paint c, int seed,
        int hairs = 46, double dry = 0.5, double body = -0.9, double rim = 0)
    {
        if (p <= 0) return;
        var n = points.Count - 1;
        var last = (int)Math.Floor(Math.Min(1, p) * n);
        if (last < 1) return;
        var normals = new Vector[points.Count];
        for (var i = 0; i <= n; i++)
        {
            Point a = points[Math.Max(0, i - 1)], b = points[Math.Min(n, i + 1)];
            var g = Math.Atan2(b.Y - a.Y, b.X - a.X) + Tau / 4;
            normals[i] = new Vector(Math.Cos(g), Math.Sin(g));
        }
        var r = Rng(seed);
        double wave0 = r() * 9, wave1 = r() * 9;
        double Wide(double f) => w / 2 * (Soft(-0.05, 0.05, f) * (0.88 + 0.14 * Math.Sin(f * 7 + wave0) + 0.06 * Math.Sin(f * 17 + wave1)) * (1 - 0.5 * Soft(0.55, 1.05, f)));
        Point At(int i, double u)
        {
            var j = Math.Min(n, i);
            return points[j] + normals[j] * (Wide((double)j / n) * u);
        }

        var wet = 1 - dry * 0.62;
        Mass(wet + 0.04, -1.1, 1.1, c[1, rim]); // a coloured edge round dark ink
        Mass(wet, -0.93, 0.95, c[1, body]);

        for (var h = 0; h < hairs; h++) // each hair of the brush runs dry at its own point
        {
            var u = (h + r() * 0.8) / hairs * 2 - 1;
            var b = r();
            var stop = Math.Min(last, (int)Math.Round(n * (1 - dry * 0.62 * Math.Pow(r(), 1.7))));
            var from = (int)Math.Round(n * Math.Max(0, wet - 0.3 - r() * 0.3));
            double skip = r() * 40, gap = 0.12 + r() * 0.2;
            var color = b > 0.93 ? c[0.95, 0.6] : b > 0.62 ? c[1, rim] : c[1, body];
            var pen = Line(color, w / hairs * (0.9 + r() * 1.7), PenLineCap.Round);
            x.DrawGeometry(null, pen, Shape(g =>
            {
                var on = false;
                for (var i = from; i <= stop; i++)
                {
                    var drag = Soft(wet - 0.05, 1, (double)i / n) * 0.8;
                    if (Math.Sin(i * gap + skip) * 0.5 + 0.5 < drag)
                    {
                        on = false;
                        continue;
                    }
                    if (on) g.LineTo(At(i, u), isStroked: true, isSmoothJoin: true);
                    else g.BeginFigure(At(i, u), isFilled: false, isClosed: false);
                    on = true;
                }
            }));
        }

        if (w <= 1) return;
        for (var h = 0; h < 7; h++) // faint streaks in the wet ink
        {
            var u = r() * 1.5 - 0.75;
            var from = (int)Math.Round(n * r() * 0.5);
            var to = Math.Min(last, from + (int)Math.Round(n * (0.08 + r() * 0.25)));
            if (to - from < 3) continue;
            Polyline(x, Line(c[0.55, h % 3 != 0 ? -0.35 : 0.35], w * 0.022, PenLineCap.Round), Enumerable.Range(from, to - from).Select(i => At(i, u)).ToArray());
        }

        void Mass(double reach, double u0, double u1, Color color)
        {
            var q = Rng(seed + 5);
            var to = Math.Min(last, (int)Math.Round(n * reach));
            var left = new Point[to + 1];
            var right = new Point[to + 1];
            double e = 0, f = 0;
            for (var i = 0; i <= to; i++)
            {
                e = e * 0.7 + (q() - 0.5) * 0.09;
                f = f * 0.7 + (q() - 0.5) * 0.09;
                var thin = to == last && reach > p ? 1 : 1 - Soft(0.72, 1, (double)i / Math.Max(1, to)) * 0.8;
                left[i] = At(i, u1 * thin + e);
                right[to - i] = At(i, u0 * thin + f);
            }
            Fill(x, color, [.. left, .. right]);
        }
    }

    /// <summary>Drops thrown off the brush.</summary>
    private static void Splat(DrawingContext x, double a, double b, double size, int count, Paint c, int seed, double aim, double fan, double p)
    {
        var r = Rng(seed);
        for (var i = 0; i < count; i++)
        {
            var g = aim + (r() - 0.5) * fan;
            var d = size * (0.25 + Math.Pow(r(), 1.6) * 1.7) * Ease(p);
            var z = Math.Min(size * (0.018 + Math.Pow(r(), 4) * 0.1), size * 0.055);
            var length = 1 + r() * 2.2;
            var fill = r() > 0.4 ? c[1, -0.85] : c[1, 0.1];
            Move(x, a + Math.Cos(g) * d, b + Math.Sin(g) * d, g);
            x.DrawEllipse(null, Line(c[1, 0.1], z * 0.5), new Point(0, 0), z * length, z);
            x.DrawEllipse(Brush(fill), null, new Point(0, 0), z * length, z);
            Back(x);
        }
    }

    private static Point[] Bend(double a, double b, double a2, double b2, double sag, int n)
    {
        var g = Math.Atan2(b2 - b, a2 - a) + Tau / 4;
        return Enumerable.Range(0, n + 1).Select(i =>
        {
            var f = (double)i / n;
            var k = Math.Sin(f * Math.PI) * sag + Math.Sin(f * 11) * sag * 0.12;
            return new Point(a + (a2 - a) * f + Math.Cos(g) * k, b + (b2 - b) * f + Math.Sin(g) * k);
        }).ToArray();
    }

    // ----- ink circle -----

    private static void EnsoIcon(DrawingContext x, double t, Paint c)
    {
        const double radius = 0.655;
        Halo(x, 1, 0.3, c, 0.75);
        Rounds(t, 2.8, 2.9, (n, age, r) =>
        {
            var from = r() * Tau;
            double fade = 1 - Soft(2.45, 2.85, age), p = Ease(age / 0.75);
            if (fade <= 0) return;
            var points = Enumerable.Range(0, 73).Select(i =>
            {
                var g = from + i / 72.0 * Tau * 0.94;
                var k = radius * (1 + 0.045 * Math.Sin(i / 72.0 * 5));
                return new Point(0.5 + Math.Cos(g) * k, 0.5 + Math.Sin(g) * k);
            }).ToArray();
            x.PushOpacity(fade);
            Brush(x, points, 0.27, p, c, 20 + n % 5, hairs: 17, dry: 0.6);
            if (age > 0.55)
            {
                Splat(x, 0.5 + Math.Cos(from + 5.7) * 0.68, 0.5 + Math.Sin(from + 5.7) * 0.68, 0.24, 8, c, n % 5 + 2,
                    aim: from + 5.9 + Tau / 4, fan: 1.6, p: (age - 0.55) * 4);
            }
            x.Pop();
        });
    }

    // ----- talisman -----

    /// <summary>The same colour with its hue turned.</summary>
    private static Paint Turn(Paint c, double degrees)
    {
        var (h, s, l) = ScreenBorder.ToHsl(Color.FromRgb(c.R, c.G, c.B));
        var turned = ScreenBorder.FromHsl((h + degrees + 360) % 360, s, l);
        return new Paint(turned.R, turned.G, turned.B);
    }

    private static readonly Point[] PaperEdge = MakePaperEdge();

    private static Point[] MakePaperEdge()
    {
        const double w = PaperWidth / 2, h = PaperHeight / 2;
        var r = Rng(3);
        var points = new List<Point>();
        foreach (var (a, b, a2, b2, n) in new[] { (-w, -h, w, -h, 16), (w, -h, w, h, 26), (w, h, -w, h, 16), (-w, h, -w, -h, 26) })
        {
            for (var i = 0; i < n; i++)
            {
                var x = a + (a2 - a) * i / n + (r() - 0.5) * 3;
                points.Add(new Point(x, b + (b2 - b) * i / n + (r() - 0.5) * 3));
            }
        }
        return [.. points];
    }

    private static void Paper(DrawingContext y)
    {
        const double w = PaperWidth, h = PaperHeight;
        var fill = new LinearGradientBrush
        {
            MappingMode = BrushMappingMode.Absolute, StartPoint = new Point(-w / 2, -h / 2), EndPoint = new Point(w / 2, h / 2),
            GradientStops = [new(Color.FromRgb(0xFB, 0xEE, 0xC4), 0), new(Color.FromRgb(0xF1, 0xDC, 0xA2), 0.55), new(Color.FromRgb(0xDC, 0xBD, 0x78), 1)],
        };
        var outline = Shape(g =>
        {
            g.BeginFigure(PaperEdge[0], isFilled: true, isClosed: true);
            g.PolyLineTo(PaperEdge.Skip(1).ToList(), isStroked: true, isSmoothJoin: false);
        });
        y.DrawGeometry(fill, null, outline);
        y.PushClip(outline);
        var r = Rng(3);
        for (var i = 0; i < PaperEdge.Length * 2; i++)
        {
            r(); // the previews drew the edge and the fibres from one series
        }
        Pen dark = Line(Color.FromArgb(33, 140, 96, 36), 1), light = Line(Color.FromArgb(76, 255, 255, 255), 1);
        for (var i = 0; i < 70; i++)
        {
            var pen = (i % 2 != 0 ? dark : light).Clone();
            pen.Thickness = 0.8 + r();
            double a = (r() - 0.5) * w, b = (r() - 0.5) * h, z = (r() - 0.5) * 40;
            y.DrawLine(pen, new Point(a, b), new Point(a + z, b + (r() - 0.5) * 14));
        }
        y.Pop();
        y.DrawGeometry(null, Line(Color.FromArgb(191, 96, 58, 18), 2.5), outline);
    }

    private static Point[] StarPoints(double radius, double y0) =>
        new[] { 0, 2, 4, 1, 3, 0 }.Select(i => new Point(Math.Sin(i * Tau / 5) * radius, y0 - Math.Cos(i * Tau / 5) * radius)).ToArray();

    private static void StarLines(DrawingContext x, double radius, double y0, double width, Color color) => Polyline(x, Line(color, width), StarPoints(radius, y0));

    private const double StarRadius = PaperWidth * 0.37, StarY = PaperHeight * 0.02;

    /// <summary><paramref name="q"/> runs 0 to 1: the frame and marks, the star's five strokes, then the ring.</summary>
    private static void Ink(DrawingContext y, double q, Paint c)
    {
        const double w = PaperWidth, h = PaperHeight, body = -0.05, rim = -0.62;
        double Part(double a, double b) => Clamp((q - a) / (b - a));

        var f = Part(0, 0.14);
        if (f > 0)
        {
            foreach (var (d, width) in new[] { (11.0, 3.0), (17.0, 1.2) })
            {
                var pen = Line(c[0.9, -0.15], width);
                double a = w / 2 - d, b = h / 2 - d;
                y.DrawLine(pen, new Point(-a * f, -b), new Point(a * f, -b));
                y.DrawLine(pen, new Point(-a * f, b), new Point(a * f, b));
                y.DrawLine(pen, new Point(-a, -b * f), new Point(-a, b * f));
                y.DrawLine(pen, new Point(a, -b * f), new Point(a, b * f));
            }
        }
        var marks = new (double A, double B, double A2, double B2, double Width, double Sag)[]
        {
            (-34, -178, 34, -182, 13, 2), (0, -198, 2, -130, 12, 3), (-46, -150, 46, -154, 11, -3), (-30, -136, -48, -118, 9, 2), (30, -138, 50, -120, 9, -2),
        };
        for (var i = 0; i < marks.Length; i++)
        {
            var (a, b, a2, b2, width, sag) = marks[i];
            Brush(y, Bend(a, b, a2, b2, sag, 30), width, Ease(Part(0.03 + i * 0.025, 0.1 + i * 0.025)), c, 60 + i, hairs: 9, dry: 0.4, body, rim);
        }
        var wave = Enumerable.Range(0, 61).Select(i => new Point(Math.Sin(i / 60.0 * Tau * 2.5) * 40 * (1 - i / 60.0 * 0.55), 128 + i / 60.0 * 66)).ToArray();
        Brush(y, wave, 11, Ease(Part(0.1, 0.24)), c, 70, hairs: 9, dry: 0.35, body, rim);

        var star = StarPoints(StarRadius, StarY);
        for (var i = 0; i < 5; i++)
        {
            var part = Part(0.22 + i * 0.115, 0.22 + i * 0.115 + 0.11);
            if (part <= 0) break;
            Point from = star[i], to = star[i + 1];
            var over = (to - from) * 0.05;
            from -= over;
            to += over;
            Brush(y, Bend(from.X, from.Y, to.X, to.Y, i % 2 != 0 ? 4 : -4, 50), 19, Ease(part), c, 80 + i, hairs: 22, dry: 0.42, body, rim);
        }
        var last = Part(0.82, 1);
        if (last <= 0) return;
        var ring = Enumerable.Range(0, 81).Select(i =>
        {
            var g = -1.2 + i / 80.0 * Tau * 0.97;
            return new Point(Math.Cos(g) * StarRadius * 1.13, StarY + Math.Sin(g) * StarRadius * 1.13);
        }).ToArray();
        Brush(y, ring, 13, Ease(last), c, 88, hairs: 14, dry: 0.4, body, rim);
    }

    private static readonly Rect PaperPicture = new(-PaperWidth / 2 - PaperPad, -PaperHeight / 2 - PaperPad, PaperWidth + 2 * PaperPad, PaperHeight + 2 * PaperPad);

    /// <summary>The finished talisman as one picture, which the shards and the burning are cut from.</summary>
    private static BitmapSource Painted(Paint c)
    {
        var visual = new DrawingVisual();
        using (var y = visual.RenderOpen())
        {
            y.PushTransform(new ScaleTransform(PaperScale, PaperScale));
            y.PushTransform(new TranslateTransform(-PaperPicture.X, -PaperPicture.Y));
            Paper(y);
            Ink(y, 1, c);
            Back(y);
        }
        var picture = new RenderTargetBitmap((int)(PaperPicture.Width * PaperScale), (int)(PaperPicture.Height * PaperScale), 96, 96, PixelFormats.Pbgra32);
        picture.Render(visual);
        picture.Freeze();
        return picture;
    }

    private sealed record Shard(Point[] Corners, double Speed, double Spin, double Turn, double Hot);

    private static readonly Shard[] Shards = MakeShards();

    private static Shard[] MakeShards()
    {
        const int nx = 5, ny = 8;
        var r = Rng(12);
        var grid = new Point[ny + 1, nx + 1];
        for (var j = 0; j <= ny; j++)
        {
            for (var i = 0; i <= nx; i++)
            {
                var u = (i + (i % nx != 0 ? (r() - 0.5) * 0.75 : 0)) / nx - 0.5;
                grid[j, i] = new Point(u * PaperWidth, ((j + (j % ny != 0 ? (r() - 0.5) * 0.75 : 0)) / ny - 0.5) * PaperHeight);
            }
        }
        var triangles = new List<Point[]>();
        for (var j = 0; j < ny; j++)
        {
            for (var i = 0; i < nx; i++)
            {
                Point a = grid[j, i], b = grid[j, i + 1], d = grid[j + 1, i], e = grid[j + 1, i + 1];
                triangles.AddRange((i + j) % 2 != 0 ? [[a, b, d], [b, e, d]] : [[a, b, e], [a, e, d]]);
            }
        }
        return triangles.Select(p =>
        {
            double speed = 0.6 + r() * 0.9, spin = (r() - 0.5) * 13, turn = (r() - 0.5) * 0.8;
            return new Shard(p, speed, spin, turn, r());
        }).ToArray();
    }

    /// <summary>A talisman slapped down, painted, charged and then blown apart (or burnt).</summary>
    private static Action<DrawingContext, double, double> TalismanScreen(Paint c, bool burn)
    {
        var cycle = burn ? TalismanBurnCycle : TalismanBurstCycle;
        var picture = new Lazy<BitmapSource>(() => Painted(c));
        return (x, h, t) =>
        {
            Move(x, ScreenWidth / 2, h * 0.46, -0.045);
            Talisman(x, Wrap(t, cycle), burn, c, picture);
            Back(x);
        };
    }

    private static void Talisman(DrawingContext x, double age, bool burn, Paint c, Lazy<BitmapSource> picture)
    {
        const double w = PaperWidth, h = PaperHeight, y0 = StarY;
        var fire = Turn(c, 30);
        double slap = Ease(age / 0.16), charge = age - 0.14 - PaintSeconds, go = charge - ChargeSeconds, q = Clamp((age - 0.14) / PaintSeconds);

        void Glow(double r, double a, double light)
        {
            var brush = new RadialGradientBrush
            {
                MappingMode = BrushMappingMode.Absolute, Center = new Point(0, y0), GradientOrigin = new Point(0, y0), RadiusX = r, RadiusY = r,
                GradientStops = [new(fire[a, light], 0), new(c[a * 0.5], 0.35), new(c[0], 1)],
            };
            x.DrawRectangle(brush, null, new Rect(-r, y0 - r, 2 * r, 2 * r));
        }

        if (go < 0) // whole: it lands, the brush paints it, it charges up
        {
            var z = 1 + (1 - slap) * 0.7;
            var full = Math.Max(0, charge / ChargeSeconds);
            var jolt = charge > 0 ? Math.Sin(age * 95) * 3 * full : 0;
            if (charge > 0) Glow(w * (1 + charge * 2), 0.75 * full, 0.3);
            x.PushOpacity(Clamp(age / 0.08));
            x.PushTransform(new ScaleTransform(z, z));
            x.PushTransform(new TranslateTransform(jolt, 0));
            x.DrawRectangle(Brush(Color.FromArgb(89, 0, 0, 0)), null, new Rect(-w / 2 + 9, -h / 2 + 11, w, h));
            if (q < 1)
            {
                Paper(x);
                Ink(x, q, c);
            }
            else
            {
                x.DrawImage(picture.Value, PaperPicture);
            }
            if (charge > 0)
            {
                foreach (var (width, alpha, light) in new[] { (30.0, 0.35, 0.0), (13.0, 0.8, 0.3), (5.0, 1.0, 0.95) })
                {
                    StarLines(x, StarRadius, y0, width * full, fire[alpha * full, light]);
                }
            }
            Back(x, 3);
            return;
        }

        if (!burn)
        {
            Burst(x, go, c, fire, picture, Glow);
        }
        else
        {
            Burn(x, age, go, c, fire, picture, Glow);
        }
    }

    private static void Burst(DrawingContext x, double go, Paint c, Paint fire, Lazy<BitmapSource> picture, Action<double, double, double> glow)
    {
        const double w = PaperWidth, y0 = StarY, r0 = StarRadius;
        var f = go / 0.95;
        if (f >= 1) return;
        double e = Ease(go / 0.7), left = 1 - Soft(0.45, 1, f);
        if (go < 0.35) glow(w * (1.6 + go * 3), 0.9 * (1 - go / 0.35), 0.6);
        foreach (var (delay, strength) in new[] { (0.0, 1.0), (0.07, 0.5) })
        {
            var u = Clamp((go - delay) / 0.5);
            if (u is <= 0 or >= 1) continue;
            var radius = r0 * (1 + Ease(u) * 3.6);
            StarLines(x, radius, y0, 26 * (1 - u) * strength, c[0.75 * (1 - u), 0.1]);
            StarLines(x, radius, y0, 9 * (1 - u) * strength, fire[1 - u, 0.85]);
            x.DrawEllipse(null, Line(fire[0.9 * (1 - u), 0.5], 14 * (1 - u) * strength), new Point(0, y0), radius * 1.13, radius * 1.13);
        }
        var r = Rng(6);
        for (var i = 0; i < 54; i++)
        {
            var g = r() * Tau;
            var d = w * (0.25 + (0.5 + r() * 2.1) * e);
            var length = w * 0.24 * (1 - f) * (0.4 + r());
            double a = Math.Cos(g), b = Math.Sin(g);
            var color = fire[left, r() * 0.9];
            x.DrawLine(Line(color, w * 0.016 * (1 + r()), PenLineCap.Round),
                new Point(a * d, y0 + b * d), new Point(a * (d + length), y0 + b * (d + length)));
        }
        foreach (var shard in Shards)
        {
            var p = shard.Corners;
            double mx = (p[0].X + p[1].X + p[2].X) / 3, my = (p[0].Y + p[1].Y + p[2].Y) / 3;
            var g = Math.Atan2(my - y0, mx) + shard.Turn;
            double d = e * shard.Speed * w * 1.75, z = 1 - f * 0.45;
            var shape = Shape(s =>
            {
                s.BeginFigure(new Point(p[0].X - mx, p[0].Y - my), isFilled: true, isClosed: true);
                s.LineTo(new Point(p[1].X - mx, p[1].Y - my), isStroked: true, isSmoothJoin: false);
                s.LineTo(new Point(p[2].X - mx, p[2].Y - my), isStroked: true, isSmoothJoin: false);
            });
            x.PushOpacity(left);
            Move(x, mx + Math.Cos(g) * d, my + Math.Sin(g) * d + go * go * w * 0.9, shard.Spin * go);
            x.PushTransform(new ScaleTransform(z * Math.Max(0.2, Math.Abs(Math.Cos(shard.Spin * go * 0.8))), z));
            x.PushClip(shape);
            x.DrawImage(picture.Value, new Rect(PaperPicture.X - mx, PaperPicture.Y - my, PaperPicture.Width, PaperPicture.Height));
            x.Pop();
            x.DrawGeometry(null, Line(fire[shard.Hot * (1 - f), 0.5], w * 0.014), shape);
            Back(x, 4);
        }
    }

    /// <summary>A ragged hole opens at the star and eats outwards.</summary>
    private static void Burn(DrawingContext x, double age, double go, Paint c, Paint fire, Lazy<BitmapSource> picture, Action<double, double, double> glow)
    {
        const double w = PaperWidth, h = PaperHeight, y0 = StarY, length = 1.35;
        var f = go / length;
        if (f >= length) return;
        var far = Math.Sqrt(w * w / 4 + h * h / 4) * 1.12;
        var size = far * (0.06 + 0.94 * Math.Pow(Clamp(f), 1.25));
        var hole = Enumerable.Range(0, 73).Select(i =>
        {
            var g = i / 72.0 * Tau;
            var n = Math.Sin(g * 5 + 1) * 0.1 + Math.Sin(g * 9 + go * 2) * 0.06 + Math.Sin(g * 17 + 4) * 0.045 + Math.Sin(g * 29) * 0.025;
            var d = size * (1 + n) * (Math.Sin(g) < 0 ? 1.12 : 0.95);
            return new Point(Math.Cos(g) * d, y0 + Math.Sin(g) * d);
        }).ToArray();
        glow(w * (1.05 + 0.06 * Math.Sin(age * 23)), 0.32 * (1 - Soft(0.8, 1.3, f)), 0.1);

        if (f < 1)
        {
            static StreamGeometry Loop(Point[] points) => Shape(s =>
            {
                s.BeginFigure(points[0], isFilled: true, isClosed: true);
                s.PolyLineTo(points.Skip(1).ToList(), isStroked: true, isSmoothJoin: true);
            });
            var edge = Loop(hole);
            x.PushClip(Geometry.Combine(Loop(PaperEdge), edge, GeometryCombineMode.Exclude, null));
            x.DrawImage(picture.Value, PaperPicture);
            foreach (var (width, color) in new[]
            {
                (74.0, Color.FromArgb(89, 110, 58, 14)), (48.0, Color.FromArgb(153, 60, 26, 6)), (28.0, Color.FromArgb(242, 16, 8, 4)),
                (14.0, fire[1, 0.05]), (6.0, fire[1, 0.75]),
            })
            {
                x.DrawGeometry(null, Line(color, width), edge);
            }
            x.Pop();
        }

        var hot = Turn(c, 46);
        var die = 1 - Soft(0.88, 1.12, f);
        const int tongues = 40;
        if (die > 0)
        {
            foreach (var (z, color) in new[] { (1.0, fire[0.8, -0.02]), (0.7, hot[0.9, 0.05]), (0.4, hot[0.95, 0.7]) })
            {
                x.DrawGeometry(Brush(color), null, Shape(s =>
                {
                    for (var i = 0; i < tongues; i++) // flames stand on the burning edge and flicker
                    {
                        var r = Rng(i * 7 + 1);
                        var e = hole[(int)Math.Floor((i + r() * 0.7) / tongues * 72)];
                        double a = Clamp(e.X, -w / 2, w / 2), b = Clamp(e.Y, -h / 2, h / 2);
                        var beat = 0.62 + 0.38 * Math.Sin(age * (13 + r() * 9) + i * 2.4);
                        var tall = w * (0.13 + r() * 0.2) * beat * die * z * Soft(0, 0.12, f);
                        var wide = w * (0.034 + r() * 0.03) * z * die;
                        var lean = Math.Sin(age * 7 + i * 1.3) * wide * 1.3;
                        s.BeginFigure(new Point(a - wide, b + wide * 0.3), isFilled: true, isClosed: true);
                        s.BezierTo(new Point(a - wide * 1.25, b - tall * 0.35), new Point(a - wide * 0.1 + lean * 0.2, b - tall * 0.5), new Point(a + lean, b - tall), isStroked: false, isSmoothJoin: false);
                        s.BezierTo(new Point(a + wide * 0.55 + lean * 0.4, b - tall * 0.55), new Point(a + wide * 1.3, b - tall * 0.3), new Point(a + wide, b + wide * 0.3), isStroked: false, isSmoothJoin: false);
                        s.QuadraticBezierTo(new Point(a, b + wide * 1.1), new Point(a - wide, b + wide * 0.3), isStroked: false, isSmoothJoin: false);
                    }
                }));
            }
        }

        for (var i = 0; i < 60; i++) // sparks and ash rising
        {
            var r = Rng(i * 11 + 2);
            var born = r() * 0.9;
            var a = (f - born) * length / (0.7 + r() * 0.5);
            if (a is <= 0 or >= 1) continue;
            double g = r() * Tau, reach = far * 0.8 * born;
            var px = Clamp(Math.Cos(g) * reach, -w / 2, w / 2) + Math.Sin(a * 6 + i) * w * 0.08;
            var py = y0 + Clamp(Math.Sin(g) * reach, -h / 2, h / 2) - a * w * (0.6 + r() * 0.9);
            var z = w * (0.008 + r() * 0.013);
            var color = i % 3 != 0 ? fire[1 - a, 0.4 + r() * 0.5] : Color.FromArgb((byte)Math.Round(230 * (1 - a)), 24, 16, 12);
            Move(x, px, py, a * 7 + i);
            x.DrawRectangle(Brush(color), null, new Rect(-z, -z * 0.6, z * 2, z * 1.2));
            Back(x);
        }
    }
}
