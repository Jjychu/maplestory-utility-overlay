using System.Numerics;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Windows.UI.Composition;
using ContainerVisual = Windows.UI.Composition.ContainerVisual;
using Vector = System.Windows.Vector;
using Point = System.Windows.Point;

namespace MapleOverlay.App.Alerts;

// The looks that build slowly and then burst, from parts that Windows moves: each part plays its share of the round.
internal static partial class Sketches
{
    // ----- shared -----

    private const double SoftRadius = 120;

    /// <summary>The light of <see cref="GlowAt"/> at full strength, <see cref="SoftRadius"/> wide: soft, so it can be stretched.</summary>
    private static Cut Light(CompositionParts parts, Paint c, double light) => parts.Drawn(x => GlowAt(x, 0, 0, SoftRadius, c, 1, light));

    private static void MovedFlare(CompositionParts parts, double cycle, double bang, double x, double y, double r, Paint c, double alpha) =>
        parts.Play(parts.Child(Light(parts, c, 0.65)), cycle, bang, bang + 0.4, t =>
            Pose.Sized(x, y, r * (1 + (t - bang) * 1.5) / SoftRadius, alpha * (1 - (t - bang) / 0.4)));

    /// <summary>A ring that grows and fades. One picture, so it gets no thinner as it goes.</summary>
    private static void MovedShock(CompositionParts parts, double cycle, double bang, double x, double y, double r0, double r1, Paint c, double width, double life = 0.6, double squash = 1)
    {
        var ring = parts.Drawn(d =>
        {
            foreach (var (k, alpha, light) in new[] { (2.6, 0.3, 0.1), (1.0, 1.0, 0.75) })
            {
                d.DrawEllipse(null, Line(c[alpha, light], width * k * 0.6), default, r1 * 0.6, r1 * 0.6 * squash);
            }
        }, 0.6);
        parts.Play(parts.Child(ring), cycle, bang, bang + life, t =>
        {
            var f = (t - bang) / life;
            return Pose.Sized(x, y, (r0 + (r1 - r0) * Ease(f)) / (r1 * 0.6), 1 - f);
        });
    }

    /// <summary>Sparks that fly out together, as one picture that grows.</summary>
    private static void MovedSparks(CompositionParts parts, double cycle, double bang, double x, double y, int n, double reach, Paint c, int seed, double width, double life, double squash, double drop)
    {
        var sparks = parts.Drawn(d =>
        {
            var r = Rng(seed);
            for (var i = 0; i < n; i++)
            {
                var g = (double)i / n * Tau + r() * 0.5;
                double far = reach * (0.3 + r() * 0.8), length = reach * 0.1 * (0.3 + r());
                var way = new Vector(Math.Cos(g), Math.Sin(g) * squash);
                var color = c[1, 0.15 + r() * 0.8];
                d.DrawLine(Line(color, width * (0.4 + r() * 0.8), PenLineCap.Round), (Point)(way * far), (Point)(way * (far + length)));
            }
        }, 0.7);
        parts.Play(parts.Child(sparks), cycle, bang, bang + life, t =>
        {
            double go = t - bang, f = go / life;
            return Pose.Sized(x, y + drop * go * go, Ease(f), 1 - Soft(0.45, 1, f));
        });
    }

    // ----- collapsing star -----

    /// <summary>The dust spirals in as 24 swirls of five specks instead of 120 on their own.</summary>
    private static void MovedStar(CompositionParts parts, Paint c)
    {
        const double cycle = BuildCycle, bang = BuildBang, cx = ScreenWidth / 2, far0 = 500, half = 0.6;
        var cy = parts.Height * 310 / 720;
        var warm = Turn(c, 200);
        static double In(double v) => 1 - Math.Pow(Math.Max(0, v), 1.8);
        static double Round(double v) => 2.4 * v * v + 0.5 * v;
        var swirls = Enumerable.Range(0, 4).Select(k => parts.Drawn(x =>
        {
            var r = Rng(k * 3 + 7);
            for (var i = 0; i < 5; i++)
            {
                double from = (i + r() * 0.8) / 5 * Tau, far = far0 * (0.7 + r() * 0.6);
                Comet(x, (i % 3 != 0 ? c : warm)[0.85, 0.45], 2 + r() * 2.5, v => Polar(from + Round(v) - Round(half), far * In(v)), half - 0.19, half);
            }
        })).ToArray();
        for (var i = 0; i < 24; i++)
        {
            var r = Rng(i * 3 + 7);
            double born = i / 24.0 * 0.95, life = 1.05 + r() * 0.5, from = r() * Tau;
            // Flattened after it is turned, which takes a part inside another.
            var node = parts.Node();
            (node.Offset, node.Scale) = (new Vector3((float)cx, (float)cy, 0), new Vector3(1, 0.72f, 1));
            parts.Play(parts.Child(swirls[i % 4], node), cycle, born, Math.Min(bang, born + life), t =>
            {
                var f = Clamp((t - born) / life);
                return Pose.Sized(0, 0, In(f) / In(half), Math.Min(1, f * 2.5) * (1 - Soft(0.92, 1, f)), Degrees(from + Round(f)));
            });
        }
        double Hush(double a) => Soft(2.12, 2.3, a);
        double Size(double a) => (8 + 46 * a / bang) * (1 - 0.9 * Hush(a));
        const double largest = 54;
        var rings = parts.Drawn(x =>
        {
            foreach (var (reach, light) in new[] { (3.4, 0.1), (2.3, 0.4) }) x.DrawEllipse(null, Line(c[0.6, light], 4), default, largest * reach, largest * reach * 0.32);
        });
        parts.Play(parts.Child(rings), cycle, 0, bang, a => Pose.Sized(cx, cy, Size(a) / largest, (1 - Hush(a)) * a / bang, Degrees(-0.25)));
        parts.Play(parts.Child(Light(parts, c, 0.35)), cycle, 0, bang, a => Pose.Sized(cx, cy, Size(a) * 4.5 / SoftRadius, 0.9 * a / bang * (1 - Hush(a) * 0.5)));
        var core = parts.Drawn(x => x.DrawEllipse(Brush(c[1, 0.93]), null, default, 40, 40));
        parts.Play(parts.Child(core), cycle, 0, bang, a => Pose.Sized(cx, cy, Math.Max(2.5, Size(a) * 0.62 * (1 + 0.06 * Math.Sin(a * 40 * a / bang))) / 40, 1), 0.03);

        double Left(double t) => 1 - Soft(0.3, 1, (t - bang) / 0.98);
        parts.Play(parts.Child(Light(parts, warm, 0.1)), cycle, bang, bang + 0.98, t => Pose.Sized(cx, cy, (330 + 520 * Ease((t - bang) / 0.8)) / SoftRadius, 0.6 * Left(t)));
        MovedFlare(parts, cycle, bang, cx, cy, 600, c, 0.95);
        foreach (var (turn, reach) in new[] { (0.0, 1150.0), (Tau / 4, 520.0) })
        {
            var ray = parts.Drawn(x => Fill(x, c[0.95, 0.85], [new(-reach / 2, 0), new(0, -17), new(reach / 2, 0), new(0, 17)]));
            parts.Play(parts.Child(ray), cycle, bang, bang + 0.55, t => new Pose(cx, cy, Degrees(turn - 0.06), 2 * Ease((t - bang) / 0.16), 1 - Ease((t - bang) / 0.75)));
        }
        MovedShock(parts, cycle, bang, cx, cy, 20, 900, c, 20, 0.75, 0.36);
        MovedShock(parts, cycle, bang + 0.07, cx, cy, 20, 560, warm, 12, 0.7);
        var specks = parts.Drawn(x =>
        {
            for (var i = 0; i < 110; i++)
            {
                var r = Rng(i * 11 + 5);
                var at = Polar(r() * Tau, 120 + r() * 620);
                var z = 3 + r() * 7.5; // it is seen mostly before it is full size
                x.DrawEllipse(Brush((i % 3 != 0 ? c : warm)[1, 0.3 + r() * 0.6]), null, new Point(at.X, at.Y * 0.8), z, z);
            }
        }, 0.6);
        parts.Play(parts.Child(specks), cycle, bang, bang + 0.98, t => Pose.Sized(cx, cy, Ease((t - bang) / 0.95), Left(t)));
        MovedSparks(parts, cycle, bang, cx, cy, 40, 640, c, 21, 5, 0.7, 0.9, 0);
    }

    // ----- spell circle -----

    /// <summary>The circle is drawn in sixteen pieces that light up in turn, each with its rune, instead of by a moving tip.</summary>
    private static void MovedSpell(CompositionParts parts, Paint c)
    {
        const double cycle = BuildCycle, bang = BuildBang, cx = ScreenWidth / 2, radius = 235;
        var cy = parts.Height * 315 / 720;
        static double Drawn(double a) => Clamp(a / 1.95);
        static double Zoom(double a) => 1 - 0.82 * Math.Pow(Soft(2.05, BuildBang, a), 1.5);
        static double Spin(double a) => a * 0.25 + Math.Pow(Math.Max(0, a - 1.5), 3) * 5;
        parts.Play(parts.Child(Light(parts, c, -0.1)), cycle, 0, bang, a => Pose.Sized(cx, cy, (330 * Zoom(a) + 40) / SoftRadius, 0.3 + 0.3 * Drawn(a) + 0.4 * Soft(2.05, bang, a)));
        var disc = parts.Drawn(x => x.DrawEllipse(Brush(c[0.5, -0.86]), null, default, 246, 246), 0.7);
        parts.Play(parts.Child(disc), cycle, 0, bang, a => Pose.Sized(cx, cy, Zoom(a), Soft(0, 0.7, a)));

        void Ring(DrawingContext x, double r, double share, double width, double from)
        {
            foreach (var (k, alpha, light) in new[] { (4.0, 0.22, 0.0), (1.0, 0.95, 0.55) }) Arc(x, Line(c[alpha, light], width * k), r, from, share);
        }
        ContainerVisual Turning(double rate)
        {
            var node = parts.Node();
            parts.Play(node, cycle, 0, bang, a => Pose.Sized(cx, cy, Zoom(a), 1, Degrees(rate * Spin(a))));
            return node;
        }
        void Shown(SpriteVisual part, double from, double over) =>
            parts.Play(part, cycle, from * 1.95, bang, a => new Pose(0, 0, Opacity: Clamp((a / 1.95 - from) / over)));

        var wheel = Turning(1);
        for (var i = 0; i < 16; i++)
        {
            var n = i;
            var piece = parts.Drawn(x =>
            {
                Ring(x, radius, 1 / 16.0, radius * 0.022, -Tau / 4 + (n - 0.5) * Tau / 16);
                Ring(x, radius * 0.8, 1 / 16.0, radius * 0.009, -Tau / 4 + (n - 0.5) * Tau / 16);
                x.PushTransform(new RotateTransform(n * 22.5));
                x.PushTransform(new TranslateTransform(0, -radius * 0.9));
                Rune(x, Line(c[1, 0.75], radius * 0.018, PenLineCap.Round), n, radius * 0.052);
                Back(x);
            });
            Shown(parts.Child(piece, wheel), 0.02 + n * 0.042, 0.05);
        }
        var triangles = Turning(-0.7);
        foreach (var (offset, delay) in new[] { (0.0, 0.3), (Tau / 6, 0.42) })
        {
            for (var i = 0; i < 3; i++)
            {
                Point a = Polar(-Tau / 4 + offset + i * Tau / 3, radius * 0.8), b = Polar(-Tau / 4 + offset + (i + 1) * Tau / 3, radius * 0.8);
                var side = parts.Drawn(x =>
                {
                    foreach (var (k, alpha, light) in new[] { (4.0, 0.2, 0.0), (1.0, 0.9, 0.5) }) x.DrawLine(Line(c[alpha, light], radius * 0.015 * k, PenLineCap.Round), a, b);
                });
                Shown(parts.Child(side, triangles), delay + i * 0.133, 0.13);
            }
        }
        Shown(parts.Child(parts.Drawn(x => Ring(x, radius * 0.4, 1, radius * 0.012, 2)), triangles), 0.62, 0.3);
        Shown(parts.Child(parts.Drawn(x => Ring(x, radius * 0.33, 1, radius * 0.006, 4)), triangles), 0.7, 0.28);

        // It goes off.
        MovedFlare(parts, cycle, bang, cx, cy, 560, c, 0.9);
        var whole = parts.Drawn(x => Sigil(x, radius, 1, c, 3, 0.06), 1.4);
        parts.Play(parts.Child(whole), cycle, bang, bang + 0.85, t =>
        {
            var go = t - bang;
            return Pose.Sized(cx, cy, 0.2 + 2.5 * Ease(go / 0.75), 1 - Soft(0.15, 0.85, go / 0.95), Degrees(go * 1.4));
        });
        var rays = parts.Drawn(x =>
        {
            const double length = 450;
            var brush = new RadialGradientBrush
            {
                MappingMode = BrushMappingMode.Absolute, Center = default, GradientOrigin = default, RadiusX = length, RadiusY = length,
                GradientStops = [new(c[0.85, 0.8], 0), new(c[0, 0.2], 1)],
            };
            for (var i = 0; i < 12; i++)
            {
                double g = i / 12.0 * Tau + 0.13, wide = i % 2 != 0 ? 0.03 : 0.06;
                Polygon(x, brush, null, default, Polar(g - wide, length), Polar(g + wide, length));
            }
        });
        parts.Play(parts.Child(rays), cycle, bang, bang + 0.72, t => Pose.Sized(cx, cy, 2 * Ease((t - bang) / 0.35), 1 - Soft(0.1, 0.75, (t - bang) / 0.95)));
        MovedShock(parts, cycle, bang, cx, cy, 40, 720, c, 13);
        MovedSparks(parts, cycle, bang, cx, cy, 50, 600, c, 9, 5, 0.9, 1, 30);
    }

    // ----- the last second -----

    private static void MovedClock(CompositionParts parts, Paint c)
    {
        const double cycle = BuildCycle, bang = BuildBang, r = DialRadius, cx = ScreenWidth / 2;
        var cy = parts.Height * 318 / 720;
        static double Wound(double a)
        {
            var u = Clamp(a / (BuildBang - 0.22));
            return 0.3 * u + 0.7 * Math.Pow(u, 2.6);
        }
        static double Hold(double a) => Soft(BuildBang - 0.22, BuildBang, a);
        var clock = parts.Node();
        parts.Play(clock, cycle, 0, bang, a =>
        {
            double e = Soft(0, 0.45, a), shake = Math.Pow(Soft(bang - 0.6, bang, a), 1.4);
            return Pose.Sized(cx + Math.Sin(a * 97) * 6.5 * shake, cy + Math.Sin(a * 83 + 1) * 5 * shake, (0.94 + 0.06 * e) * (1 - 0.07 * Hold(a)), e, Degrees(Math.Sin(a * 71) * 0.022 * shake));
        }, 0.015);
        parts.Child(parts.Drawn(x => Dial(x, c, _ => 0)), clock);
        for (var i = 0; i < 12; i++)
        {
            var n = i;
            var spot = Polar(i * Tau / 12 - Tau / 4, r * 0.74);
            var lit = parts.Child(parts.Drawn(x =>
            {
                GlowAt(x, 0, 0, 34, c, 0.8);
                Numeral(x, n, 1, c);
            }), clock, spot.X, spot.Y);
            parts.Play(lit, cycle, 0, bang, a =>
            {
                var v = Wound(a);
                var k = Math.Max(Hold(a), n != 0 ? Soft(n / 12.0 - 0.035, n / 12.0 + 0.01, v) * (0.45 + 0.55 * Math.Exp(-Math.Max(0, v - n / 12.0) * 5)) : Soft(0.965, 1, v));
                return new Pose(spot.X, spot.Y, Opacity: k);
            });
        }
        // The trail behind the hand grows: four lengths of it, each fading into the next.
        double[] spans = [0.35, 0.9, 1.9, Tau * 0.3 + 1.6];
        double Span(double a) => Math.Min(Wound(a) * Tau, Tau * 0.3 + 1.6 * Clamp(a / (bang - 0.22)));
        for (var i = 0; i < spans.Length; i++)
        {
            var n = i;
            var trail = parts.Child(parts.Drawn(x =>
            {
                const int slices = 40;
                for (var k = 0; k < slices; k++)
                {
                    double from = -Tau / 4 - spans[n] + spans[n] * k / slices, share = (k + 0.5) / slices;
                    Fill(x, c[0.9 * share, 0.3 * share], [default, Polar(from, r * 0.7), Polar(from + spans[n] / slices, r * 0.7)]);
                }
            }), clock);
            parts.Play(trail, cycle, 0, bang, a =>
            {
                var span = Span(a);
                double before = n == 0 ? 0 : spans[n - 1], after = n == spans.Length - 1 ? double.MaxValue : spans[n + 1];
                var seen = span < spans[n] ? Clamp((span - before) / (spans[n] - before)) : Clamp((after - span) / (after - spans[n]));
                return new Pose(0, 0, Degrees(Wound(a) * Tau), Opacity: seen * (0.67 + 0.33 * Clamp(a / (bang - 0.22))));
            });
        }
        parts.Play(parts.Child(Light(parts, c, 0.5), clock), cycle, bang - 0.22, bang, a => Pose.Sized(0, 0, r * 1.25 / SoftRadius, 0.75 * Hold(a)));
        parts.Play(parts.Child(parts.Drawn(x => Hand(x, r * 0.62, 18, c)), clock), cycle, 0, bang, a => new Pose(0, 0, Degrees(-Tau / 12 * (1 - Wound(a)))));
        parts.Play(parts.Child(parts.Drawn(x => Hand(x, r * 0.88, 16, c)), clock), cycle, 0, bang, a => new Pose(0, 0, Degrees(Wound(a) * Tau)));
        parts.Child(parts.Drawn(x => x.DrawEllipse(Brush(c[1, 0.7]), Line(c[1, -0.2], 3), default, 8, 8)), clock);

        // It breaks.
        parts.Play(parts.Child(Light(parts, c, 0.4)), cycle, bang, bang + 0.6, t => Pose.Sized(cx, cy, (300 + 340 * Ease((t - bang) / 0.3)) / SoftRadius, 0.8 * (1 - Soft(0, 0.6, (t - bang) / 0.98))));
        parts.Play(parts.Child(parts.Drawn(x => Dial(x, c, _ => 1))), cycle, bang, bang + 0.3, t => Pose.Sized(cx, cy, 1 + 0.12 * Ease((t - bang) / 0.3), 1 - Soft(0, 0.3, t - bang)));
        var cool = Turn(c, 180);
        var blades = new[] { (330.0, 26.0, 15.0, c), (190.0, 13.0, 8.0, cool) }.Select(b => parts.Drawn(x =>
        {
            Blade(x, b.Item1 * 1.3, b.Item2, b.Item4[0.4, 0.1]);
            Blade(x, b.Item1, b.Item3, b.Item4[1, 0.75]);
        })).ToArray();
        for (var i = 0; i < 36; i++)
        {
            var main = i % 3 == 0;
            double late = bang + (main ? 0 : 0.03 + i % 3 * 0.03), g = i / 36.0 * Tau;
            parts.Play(parts.Child(blades[main ? 0 : 1]), cycle, late, late + 0.62, t =>
            {
                var q = Clamp((t - late) / 0.62);
                double d = Ease(q) * (main ? 560 : 430) + 30, angle = g + 0.5 * Ease(q);
                return new Pose(cx + Math.Sin(angle) * d, cy - Math.Cos(angle) * d, Degrees(angle), 1 - q, 1 - q * 0.45, 1 - q * q);
            });
        }
        var specks = parts.Drawn(x =>
        {
            for (var i = 0; i < 90; i++)
            {
                var random = Rng(i * 7 + 31);
                var g = random() * Tau;
                random();
                var at = Polar(g, 90 + random() * 560);
                var z = 1.5 + random() * 3.5;
                x.DrawEllipse(Brush(c[1, 0.3 + random() * 0.6]), null, new Point(at.X, at.Y * 0.85), z, z);
            }
        }, 0.7);
        parts.Play(parts.Child(specks), cycle, bang, bang + 0.95, t => Pose.Sized(cx, cy, Ease((t - bang) / 0.8), 1 - Soft(0.35, 0.95, (t - bang) / 0.98), Degrees((t - bang) * 0.5)));
    }

    // ----- talisman -----

    /// <summary>
    /// The star's strokes are painted one after another as before; the frame, wave and ring fade in. It breaks into half as many, larger shards. The
    /// burning hole keeps its shape as it grows.
    /// </summary>
    private static void MovedTalisman(CompositionParts parts, Paint c, bool burn)
    {
        const double w = PaperWidth, h = PaperHeight, y0 = StarY, landed = 0.14, charged = landed + PaintSeconds, bang = charged + ChargeSeconds;
        var cycle = burn ? TalismanBurnCycle : TalismanBurstCycle;
        var fire = Turn(c, 30);
        // Everything is on paper that lies a little askew.
        const double lean = -0.045;
        double px = ScreenWidth / 2, py = parts.Height * 0.46;
        Point On(double x, double y) => new(px + x * Math.Cos(lean) - y * Math.Sin(lean), py + x * Math.Sin(lean) + y * Math.Cos(lean));
        Pose At(double x, double y, double angle, double sx, double sy, double opacity)
        {
            var at = On(x, y);
            return new Pose(at.X, at.Y, Degrees(angle + lean), sx, sy, opacity);
        }
        double Full(double t) => Clamp((t - charged) / ChargeSeconds);
        double Part(double t) => Clamp((t - landed) / PaintSeconds);

        var light = parts.Drawn(x => x.DrawRectangle(new RadialGradientBrush { GradientStops = [new(fire[1, 0.3], 0), new(c[0.5], 0.35), new(c[0], 1)] }, null, new Rect(-SoftRadius, -SoftRadius, 2 * SoftRadius, 2 * SoftRadius)));
        parts.Play(parts.Child(light), cycle, charged, bang, t => At(0, y0, 0, w * (1 + (t - charged) * 2) / SoftRadius, w * (1 + (t - charged) * 2) / SoftRadius, 0.75 * Full(t)));

        var paper = parts.Node();
        parts.Play(paper, cycle, 0, bang, t =>
        {
            var z = 1 + (1 - Ease(t / 0.16)) * 0.7;
            return At(t > charged ? Math.Sin(t * 95) * 3 * Full(t) : 0, 0, 0, z, z, Clamp(t / 0.08));
        }, 0.02);
        parts.Child(parts.Drawn(x =>
        {
            x.DrawRectangle(Brush(Color.FromArgb(89, 0, 0, 0)), null, new Rect(-w / 2 + 9, -h / 2 + 11, w, h));
            Paper(x);
        }), paper);
        var star = StarPoints(StarRadius, StarY);
        for (var i = 0; i <= 12; i++)
        {
            var piece = i;
            var (from, to) = i switch { 0 => (0, 0.14), <= 5 => (0.03 + (i - 1) * 0.025, 0.1 + (i - 1) * 0.025), 6 => (0.1, 0.24), 12 => (0.82, 1.0), _ => (0.22 + (i - 7) * 0.115, 0.33 + (i - 7) * 0.115) };
            double Done(double t) => Clamp((Part(t) - from) / (to - from));
            // A stroke is uncovered along its own direction.
            var turn = i is >= 7 and <= 11 ? Math.Atan2(star[i - 6].Y - star[i - 7].Y, star[i - 6].X - star[i - 7].X) : 0;
            var ink = parts.Child(parts.Drawn(x =>
            {
                x.PushTransform(new RotateTransform(Degrees(-turn)));
                Ink(x, 1, c, piece);
                x.Pop();
            }), paper);
            ink.RotationAngleInDegrees = (float)Degrees(turn);
            if (i is 0 or 6 or 12) parts.Play(ink, cycle, landed, bang, t => new Pose(0, 0, Opacity: Done(t)));
            else parts.Reveal(ink, cycle, t => t < landed ? 0 : Ease(Done(t)));
        }
        var lit = parts.Child(parts.Drawn(x =>
        {
            foreach (var (width, alpha, bright) in new[] { (30.0, 0.35, 0.0), (13.0, 0.8, 0.3), (5.0, 1.0, 0.95) }) StarLines(x, StarRadius, y0, width, fire[alpha, bright]);
        }), paper);
        parts.Play(lit, cycle, charged, bang, t => new Pose(0, 0, Opacity: Full(t)));

        var painted = Painted(c);
        if (burn) MovedBurn(parts, c, fire, painted, light, cycle, bang, At);
        else MovedBreak(parts, c, fire, painted, light, cycle, bang, At);
    }

    private static void MovedBreak(CompositionParts parts, Paint c, Paint fire, BitmapSource painted, Cut light, double cycle, double bang, Func<double, double, double, double, double, double, Pose> at)
    {
        const double w = PaperWidth, y0 = StarY, r0 = StarRadius, life = 0.95;
        parts.Play(parts.Child(light), cycle, bang, bang + 0.35, t => at(0, y0, 0, w * (1.6 + (t - bang) * 3) / SoftRadius, w * (1.6 + (t - bang) * 3) / SoftRadius, 0.9 * (1 - (t - bang) / 0.35)));
        foreach (var (delay, strength) in new[] { (0.0, 1.0), (0.07, 0.5) })
        {
            const double size = 2.5;
            var ring = parts.Drawn(x =>
            {
                StarLines(x, r0 * size, 0, 20 * strength, c[0.75, 0.1]);
                StarLines(x, r0 * size, 0, 7 * strength, fire[1, 0.85]);
                x.DrawEllipse(null, Line(fire[0.9, 0.5], 11 * strength), default, r0 * size * 1.13, r0 * size * 1.13);
            });
            parts.Play(parts.Child(ring), cycle, bang + delay, bang + delay + 0.5, t =>
            {
                var u = (t - bang - delay) / 0.5;
                var z = (1 + Ease(u) * 3.6) / size;
                return at(0, y0, 0, z, z, 1 - u);
            });
        }
        var sparks = parts.Drawn(x =>
        {
            var r = Rng(6);
            for (var i = 0; i < 54; i++)
            {
                var way = (Vector)Polar(r() * Tau, 1);
                double d = w * (0.25 + 0.5 + r() * 2.1), length = w * 0.14 * (0.4 + r());
                x.DrawLine(Line(fire[1, r() * 0.9], w * 0.016 * (1 + r()), PenLineCap.Round), (Point)(way * d), (Point)(way * (d + length)));
            }
        });
        double Left(double t) => 1 - Soft(0.45, 1, (t - bang) / life);
        parts.Play(parts.Child(sparks), cycle, bang, bang + life, t =>
        {
            var z = 0.2 + 0.8 * Ease((t - bang) / 0.7);
            return at(0, y0, 0, z, z, Left(t));
        });
        foreach (var pair in Shards.Chunk(2)) // the two halves of a square
        {
            var corners = pair.SelectMany(s => s.Corners).ToArray();
            double mx = corners.Average(p => p.X), my = corners.Average(p => p.Y);
            var shard = pair[0];
            var piece = parts.Drawn(x =>
            {
                x.PushTransform(new TranslateTransform(-mx, -my));
                var shape = Shape(s =>
                {
                    foreach (var half in pair)
                    {
                        s.BeginFigure(half.Corners[0], isFilled: true, isClosed: true);
                        s.PolyLineTo([.. half.Corners.Skip(1)], isStroked: true, isSmoothJoin: false);
                    }
                });
                x.PushClip(shape);
                x.DrawImage(painted, PaperPicture);
                x.Pop();
                x.DrawGeometry(null, Line(fire[shard.Hot * 0.8, 0.5], w * 0.01), shape);
                x.Pop();
            });
            var g = Math.Atan2(my - y0, mx) + shard.Turn;
            parts.Play(parts.Child(piece), cycle, bang, bang + life, t =>
            {
                double go = t - bang, f = go / life, d = Ease(go / 0.7) * shard.Speed * w * 1.75, z = 1 - f * 0.45;
                return at(mx + Math.Cos(g) * d, my + Math.Sin(g) * d + go * go * w * 0.9, shard.Spin * go, z * Math.Max(0.2, Math.Abs(Math.Cos(shard.Spin * go * 0.8))), z, Left(t));
            });
        }
    }

    private static void MovedBurn(CompositionParts parts, Paint c, Paint fire, BitmapSource painted, Cut light, double cycle, double bang, Func<double, double, double, double, double, double, Pose> at)
    {
        const double w = PaperWidth, h = PaperHeight, y0 = StarY, length = 1.35;
        parts.Play(parts.Child(light), cycle, bang, Math.Min(cycle, bang + length * length), t =>
        {
            var z = w * (1.05 + 0.06 * Math.Sin(t * 23)) / SoftRadius;
            return at(0, y0, 0, z, z, 0.32 * (1 - Soft(0.8, 1.3, (t - bang) / length)));
        }, 0.05);
        var far = Math.Sqrt(w * w / 4 + h * h / 4) * 1.12;
        double Size(double t) => far * (0.06 + 0.94 * Math.Pow(Clamp((t - bang) / length), 1.25));
        // The hole's edge would get thick if its picture grew, so there is one for every step of its size, about as often as WPF draws it.
        const int stages = 18;
        for (var i = 0; i < stages; i++)
        {
            double from = bang + length * i / stages, to = bang + length * (i + 1) / stages, size = Size((from + to) / 2);
            var hole = Shape(s =>
            {
                Point Rim(int k)
                {
                    var g = k / 72.0 * Tau;
                    var n = Math.Sin(g * 5 + 1) * 0.1 + Math.Sin(g * 9) * 0.06 + Math.Sin(g * 17 + 4) * 0.045 + Math.Sin(g * 29) * 0.025;
                    var d = size * (1 + n) * (Math.Sin(g) < 0 ? 1.12 : 0.95);
                    return new Point(Math.Cos(g) * d, y0 + Math.Sin(g) * d);
                }
                s.BeginFigure(Rim(0), isFilled: true, isClosed: true);
                s.PolyLineTo([.. Enumerable.Range(1, 72).Select(Rim)], isStroked: true, isSmoothJoin: true);
            });
            var sheet = Shape(s =>
            {
                s.BeginFigure(PaperEdge[0], isFilled: true, isClosed: true);
                s.PolyLineTo([.. PaperEdge.Skip(1)], isStroked: true, isSmoothJoin: false);
            });
            var rest = Geometry.Combine(sheet, hole, GeometryCombineMode.Exclude, null);
            var piece = parts.Drawn(x =>
            {
                x.DrawRectangle(Brushes.Transparent, null, new Rect(-w / 2, -h / 2, w, h));
                x.PushClip(rest);
                x.DrawImage(painted, PaperPicture);
                foreach (var (width, color) in new[]
                {
                    (44.0, Color.FromArgb(120, 60, 26, 6)), (24.0, Color.FromArgb(235, 22, 10, 5)),
                    (16.0, fire[0.45, 0]), (8.0, fire[1, 0.15]), (3.0, fire[1, 0.8]),
                })
                {
                    x.DrawGeometry(null, Line(color, width), hole);
                }
                x.Pop();
            }, 0.6);
            parts.Play(parts.Child(piece), cycle, from, to, _ => at(0, 0, 0, 1, 1, 1));
        }
    }
}
