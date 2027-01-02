using System.Numerics;
using System.Windows;
using System.Windows.Media;
using MapleOverlay.Core.Alerts;
using Point = System.Windows.Point;
using Visual = Windows.UI.Composition.Visual;

namespace MapleOverlay.App.Alerts;

// The sketched looks round a quickslot that Windows moves. Each is a list of pictures and how each moves, in cell units: the icon is (0, 0) to (1, 1).
// Windows plays the list in game (MovedIcon); the settings preview and the fallback draw the same list with WPF (DrawLayers), so they are the same.
internal static partial class Sketches
{
    /// <summary>A picture and how it moves. Layers that show the same picture share its delegate.</summary>
    /// <param name="Draw">Draws it about (0, 0), or in place if it is <paramref name="Still"/>.</param>
    /// <param name="At">Where it is at a moment of the round, between <paramref name="From"/> and <paramref name="To"/>; it isn't seen in the rest.</param>
    /// <param name="Rounds">Changes where it jumps elsewhere (<see cref="CompositionParts.Play"/>).</param>
    /// <param name="Still">It stays where it is drawn and only its strength changes.</param>
    private sealed record IconLayer(Action<DrawingContext> Draw, double Cycle, double From, double To, Func<double, Pose> At, Func<double, int>? Rounds = null, bool Still = false);

    /// <summary>The layers of a look, the lowest first, or null if it is drawn another way.</summary>
    /// <param name="reach">The margin round the cell, in cells.</param>
    /// <param name="once">Whether it ends on its ready glow (<see cref="GlowStyles.CanPlayOnce"/>) instead of fading to start over.</param>
    private static List<IconLayer>? IconLayers(GlowStyle style, Paint c, double reach, bool once = false) => style switch
    {
        GlowStyle.BladeFlurry => FlurryLayers(c, reach),
        GlowStyle.ClashingSteel => ClashLayers(c),
        GlowStyle.Vortex => VortexLayers(c, once),
        GlowStyle.CollapsingStar => StarLayers(c, once),
        GlowStyle.SpellCircle => SpellLayers(c, once),
        _ => null,
    };

    /// <summary>Makes an icon look of a cell this wide with this margin round it, or null if only WPF draws it.</summary>
    public static Action<CompositionParts, double, double>? MovedIcon(GlowStyle style, AlertColor color, bool once = false)
    {
        var c = new Paint(color.R, color.G, color.B);
        if (IconLayers(style, c, 1) is null)
        {
            return null;
        }
        return (parts, s, m) =>
        {
            var pictures = new Dictionary<Action<DrawingContext>, Cut>();
            foreach (var layer in IconLayers(style, c, m / s, once)!)
            {
                void InCell(DrawingContext x)
                {
                    x.PushTransform(new ScaleTransform(s, s));
                    layer.Draw(x);
                }
                if (layer.Still)
                {
                    // The whole window, so it lies exactly on the screen's pixels.
                    var picture = parts.Picture(parts.Width, parts.Height, x =>
                    {
                        x.PushTransform(new TranslateTransform(m, m));
                        InCell(x);
                    });
                    parts.Play(parts.Add(picture, 0, 0, pivot: Vector2.Zero), layer.Cycle, layer.From, layer.To, layer.At, rounds: layer.Rounds);
                    continue;
                }
                if (!pictures.TryGetValue(layer.Draw, out var cut))
                {
                    pictures[layer.Draw] = cut = parts.Drawn(InCell);
                }
                parts.Play(parts.Child(cut), layer.Cycle, layer.From, layer.To, t => layer.At(t) is var at ? at with { X = m + at.X * s, Y = m + at.Y * s } : default, rounds: layer.Rounds);
            }
        };
    }

    /// <summary>One moment of a look by WPF.</summary>
    private static void DrawLayers(DrawingContext x, List<IconLayer> layers, double t)
    {
        foreach (var layer in layers)
        {
            var now = Wrap(t, layer.Cycle);
            if (now < layer.From || now > layer.To) continue;
            var at = layer.At(now);
            if (at.Opacity <= 0.004 || at.ScaleX <= 0 || at.ScaleY <= 0) continue;
            x.PushOpacity(Math.Min(1, at.Opacity));
            x.PushTransform(new TranslateTransform(at.X, at.Y));
            x.PushTransform(new RotateTransform(at.Angle));
            x.PushTransform(new ScaleTransform(at.ScaleX, at.ScaleY));
            layer.Draw(x);
            Back(x, 4);
        }
    }

    /// <summary>A picture that stays in place while its strength changes over a round.</summary>
    private static IconLayer Glow(double cycle, Action<DrawingContext> draw, Func<double, double> opacity, double from = 0, double? to = null, Func<double, int>? jumps = null) =>
        new(draw, cycle, from, to ?? cycle, t => new Pose(0, 0, Opacity: opacity(t)), jumps, Still: true);

    /// <summary>
    /// Plays a part that starts <paramref name="start"/> seconds into each round and lasts <paramref name="life"/>, also past the round's end. It must
    /// end unseen.
    /// </summary>
    private static void Again(CompositionParts parts, Visual part, double cycle, double start, double life, Func<double, Pose> pose, double step = 0.04) =>
        parts.Play(part, cycle, 0, cycle, Ageing(cycle, start, life, pose), step, t => t < start ? 0 : 1);

    private static Func<double, Pose> Ageing(double cycle, double start, double life, Func<double, Pose> pose) => t =>
    {
        var age = Wrap(t - start, cycle);
        return age < life ? pose(age) : pose(life) with { Opacity = 0 };
    };

    /// <summary>Where the picture of a whole cut is as it shoots along its line and thins out (<see cref="Sweep"/>).</summary>
    private static Pose SweepPose(double f, double a, double b, double a2, double b2, double angle, double length, double wide)
    {
        double head = Ease(f / 0.4), tail = Soft(0.25, 1, f) * 0.75;
        return new Pose(a + (a2 - a) * tail, b + (b2 - b) * tail, angle, length * Math.Max(0, head - tail), wide * (1 - f * 0.5), 1 - Soft(0.45, 1, f));
    }

    // ----- blade flurry -----

    private static List<IconLayer> FlurryLayers(Paint c, double m)
    {
        const double rate = 8, life = 0.8;
        const int cuts = 16; // then the same ones again
        const double cycle = cuts / rate;
        List<IconLayer> layers =
        [
            Glow(cycle, x =>
            {
                Halo(x, 1, m, c, 0.6);
                Ring(x, 1, c, 0.75, 0.05);
            }, _ => 1),
        ];
        double o = m * 0.35, e = m * 0.9, length = 1 + 2 * e;
        void Cut(DrawingContext x) => Blade(x, 0, 0, length, 0, 0.15, 1, c);
        Action<DrawingContext> blade = Cut;
        for (var i = 0; i < cuts; i++)
        {
            var start = i / rate;
            var (a, b, a2, b2) = FlurryIconCut(i, 1, o, e);
            double whole = Math.Sqrt((a2 - a) * (a2 - a) + (b2 - b) * (b2 - b)), angle = Degrees(Math.Atan2(b2 - b, a2 - a));
            layers.Add(new(blade, cycle, 0, cycle, Ageing(cycle, start, life, age => SweepPose(age / life, a, b, a2, b2, angle, whole / length, 1)), t => t < start ? 0 : 1));
        }
        return layers;
    }

    /// <summary>Where the <paramref name="i"/>th cut round a cell goes: at most about <paramref name="o"/> from its side, and <paramref name="e"/> past its corners.</summary>
    private static (double A, double B, double A2, double B2) FlurryIconCut(int i, double s, double o, double e)
    {
        var r = Rng(i * 53 + 1);
        double q = o * (0.3 + r()), z = o * (0.3 + r());
        return (i % 4) switch
        {
            0 => (-e, -q, s + e, -z), 1 => (s + q, -e, s + z, s + e), 2 => (s + e, s + q, -e, s + z), _ => (-q, s + e, -z, -e),
        };
    }

    // ----- clashing steel -----

    /// <summary>
    /// Unseen blades strike the frame and throw sparks: three bundles that fly apart at their own pace. After nine strikes they come again.
    /// Three sets of parts take turns, as a strike is over before the third after it: every part that moves costs Windows, seen or not.
    /// </summary>
    private static List<IconLayer> ClashLayers(Paint c)
    {
        const double every = 0.42;
        const int strikes = 9, sets = 3, each = 5;
        const double cycle = strikes * every;
        List<IconLayer> layers =
        [
            Glow(every, x => Halo(x, 1, 0.3, c, 0.75), t => (0.4 + 0.35 * Math.Exp(-t * 6)) / 0.75),
            Glow(cycle, x => Ring(x, 1, c, 0.9, 0.06), _ => 1),
        ];
        double[] lives = [0.42, 0.65, 0.88];
        var bundles = lives.Select((_, k) => (Action<DrawingContext>)(x =>
        {
            var r = Rng(k * 71 + 13);
            for (var i = 0; i < each; i++)
            {
                double g = ((i + r()) / each - 0.5) * 2.7, far = 0.25 + r() * 0.42;
                x.DrawLine(Line(c[1, 0.3 + 0.6 * r()], 0.04, PenLineCap.Round), Polar(g, far * 0.66), Polar(g, far));
            }
        })).ToArray();
        var places = Enumerable.Range(0, strikes).Select(i => Around(i * 0.382 + Rng(i * 71 + 13)() * 0.06, -0.03, -0.03, 1.06, 1.06)).ToArray();
        for (var set = 0; set < sets; set++)
        {
            var first = set;
            int Turn(double t) => (int)Math.Floor((t / every - first) / sets);
            void Strikes(Action<DrawingContext> draw, double life, Func<double, (double X, double Y, double Heading), Pose> pose) => layers.Add(new(draw, cycle, 0, cycle, t =>
            {
                // Before a set's first strike its last one of the round before is over.
                var i = (Turn(t) < 0 ? strikes / sets - 1 : Turn(t)) * sets + first;
                var age = Wrap(t - i * every, cycle);
                var at = pose(Math.Min(age, life), places[i]);
                return age < life ? at : at with { Opacity = 0 };
            }, Turn));
            for (var k = 0; k < lives.Length; k++)
            {
                var life = lives[k];
                Strikes(bundles[k], life, (age, at) =>
                {
                    var u = age / life;
                    return Pose.Sized(at.X, at.Y + u * u * 0.3, Ease(u), 1 - u * u, Degrees(at.Heading - Tau / 4));
                });
            }
            Strikes(x => Star(x, 0, 0, 0.48, c), 0.2, (age, at) => Pose.Sized(at.X, at.Y, (0.42 * (1 - age / 0.2) + 0.06) / 0.48, 1, Degrees(at.Heading + 0.4)));
        }
        return layers;
    }

    // ----- vortex -----

    /// <summary>When the icon lights up if the look plays once, and the last moment of it then.</summary>
    private const double VortexLit = 1.3, VortexEnd = 2.599;

    /// <summary>
    /// Streaks spiral in, then the icon lights up. A streak keeps its bend as it comes in: one picture that turns and shrinks.
    /// If it plays <paramref name="once"/>, each streak comes in once, and the icon lights up as the last ones arrive.
    /// </summary>
    private static List<IconLayer> VortexLayers(Paint c, bool once)
    {
        const double beat = 1.3, round = 0.8, half = 0.6;
        var cycle = once ? 2 * VortexLit : beat;
        // How strong something is that flares up as the icon lights up and then dies down, before that and at its weakest 0.
        Func<double, double> Flare(double pace) => t => once && t < VortexLit ? 0 : Math.Exp(-(once ? t - VortexLit : t) / beat * pace);
        Func<double, int>? jumps = once ? t => t < VortexLit ? 0 : 1 : null;
        var lit = Flare(5);
        var layers = new List<IconLayer> { Glow(cycle, x => Halo(x, 1, 0.3, c, 0.9), t => (0.35 + 0.55 * lit(t)) / 0.9, jumps: jumps) };
        static double Far(double edge, double q) => edge * 0.5 + 0.3 + (1 - q) * 0.42;
        const double middle = 0.57; // about the mean of a square's edge
        Action<DrawingContext> streak = x =>
        {
            var points = Enumerable.Range(0, 10).Select(k => half - 0.36 + k * 0.04).Select(q => Polar((q - half) * 2.1, Far(middle, q))).ToArray();
            Taper(x, points, 0, 0.13, c[0.5, 0]);
            Taper(x, points, 0, 0.065, c[1, 0.75]);
        };
        for (var i = 0; i < 16; i++)
        {
            var r = Rng(i + 3);
            double offset = r(), from = i / 16.0 * Tau + r() * 0.3;
            Pose At(double f)
            {
                var angle = from + f * 2.1;
                return Pose.Sized(0.5, 0.5, Far(SquareEdge(angle), f) / Far(middle, half), Math.Min(1, f / 0.3), Degrees(angle));
            }
            var start = offset * (VortexLit - round);
            layers.Add(once
                ? new(streak, cycle, start, start + round, t => At((t - start) / round))
                : new(streak, round, 0, round, t => At(Wrap(t / round + offset, 1)), t => (int)Math.Floor(t / round + offset)));
        }
        layers.Add(Glow(cycle, x => Ring(x, 1, c, 1, 0.06), _ => 1));
        layers.Add(Glow(cycle, x => Ring(x, 1, c, 1, 0.11), Flare(6), jumps: jumps));
        layers.Add(Glow(cycle, x => Flash(x, c, 0.55, 0.9), Flare(11), jumps: jumps));
        return layers;
    }

    // ----- collapsing star and spell circle: they build up, then burst -----

    /// <summary><see cref="IconEnd"/> is the last moment of a round, just before the next one would begin.</summary>
    private const double IconCycle = 3, IconBang = 2, IconEnd = IconCycle - 0.001;

    /// <summary>
    /// How far from the icon's middle the two looks may reach, in cells: the settings card's preview shows 1.12 and the glow's window 1.2, and what
    /// goes further is cut off in a straight line.
    /// </summary>
    private const double BurstReach = 1.1;

    private static void Edge(DrawingContext x, Paint c, double alpha, double reach = 0.04, double width = 0.05, double light = 0.3) =>
        x.DrawRoundedRectangle(null, Line(c[alpha, light], width), new Rect(-reach, -reach, 1 + 2 * reach, 1 + 2 * reach), 0.13, 0.13);

    /// <summary>The ready glow: as strong as <paramref name="build"/> says (0 to 1) until the burst, which leaves it behind: to fade, or to stay.</summary>
    private static List<IconLayer> Ready(Paint c, Func<double, double> build, bool once)
    {
        double Left(double t) => once ? 1 : 1 - Soft(0.75, 1, t - IconBang);
        static int Burst(double t) => t < IconBang ? 0 : 1;
        return
        [
            Glow(IconCycle, x => Halo(x, 1, 0.3, c, 0.75), t => t < IconBang ? build(t) : Left(t), jumps: Burst),
            Glow(IconCycle, x => Edge(x, c, 1, 0.04, 0.07), t => t < IconBang ? 0 : Left(t), jumps: Burst),
        ];
    }

    /// <summary>The flare, two rings and the sparks, which start at the icon's edge.</summary>
    private static IEnumerable<IconLayer> Bang(Paint c, int count, int seed)
    {
        yield return Glow(IconCycle, x =>
        {
            Outside(x, 1, 2);
            GlowAt(x, 0.5, 0.5, BurstReach, c, 1, 0.65);
            x.Pop();
        }, t => 1 - (t - IconBang) / 0.4, IconBang, IconBang + 0.4);
        const double first = 0.6, last = 1.06;
        Action<DrawingContext> ring = x =>
        {
            foreach (var (k, alpha, light) in new[] { (2.6, 0.3, 0.1), (1.0, 1.0, 0.75) }) x.DrawEllipse(null, Line(c[alpha, light], 0.054 * k), default, last, last);
        };
        foreach (var start in new[] { IconBang, IconBang + 0.08 })
        {
            yield return new(ring, IconCycle, start, start + 0.42, t =>
            {
                var f = (t - start) / 0.42;
                return Pose.Sized(0.5, 0.5, (first + (last - first) * Ease(f)) / last, 1 - f);
            });
        }
        const double life = 0.6, small = 0.72, farthest = 0.935;
        yield return new(x =>
        {
            var r = Rng(seed);
            for (var i = 0; i < count; i++)
            {
                var g = (double)i / count * Tau + r() * 0.5;
                var edge = SquareEdge(g);
                double far = edge + (farthest - edge) * (0.3 + 0.7 * r()), length = 0.03 + 0.06 * r();
                x.DrawLine(Line(c[1, 0.15 + r() * 0.8], 0.075 * (0.4 + r() * 0.6), PenLineCap.Round), Polar(g, far), Polar(g, far + length));
            }
        }, IconCycle, IconBang, IconBang + life, t =>
        {
            double go = t - IconBang, f = go / life;
            return Pose.Sized(0.5, 0.5 + 0.2 * go * go, small + (1 - small) * Ease(f), Soft(0, 0.2, f) * (1 - Soft(0.45, 1, f)));
        });
    }

    /// <summary>Specks of light are pulled in, as swirls of three, then it bursts in four rays.</summary>
    private static List<IconLayer> StarLayers(Paint c, bool once)
    {
        const double bang = IconBang, life = 0.75, half = 0.6, start = 1.06;
        const int swirls = 13;
        var warm = Turn(c, 200);
        static double Hush(double t) => Soft(1.75, 1.95, t);
        static double Bright(double t) => 0.2 + 0.8 * t / bang * (1 - Hush(t) * 0.6);
        var layers = Ready(c, t => t / bang * (1 - Hush(t) * 0.8), once);
        // The edge grows wider as it grows brighter: a thin one and a wide one over it.
        layers.Add(Glow(IconCycle, x => Edge(x, c, 1, 0.04, 0.03), Bright, 0, bang));
        layers.Add(Glow(IconCycle, x => Edge(x, c, 1, 0.04, 0.09), t => t / bang * Bright(t), 0, bang));
        static double Far(double v) => start - (start - 0.55) * Math.Pow(Math.Max(0, v), 1.6);
        static double Round(double v) => 1.5 * v * v;
        // A swirl starts with the ends of its tails at the reach.
        static double Size(double v) => BurstReach / Far(half - 0.3) + (Far(1) / Far(half) - BurstReach / Far(half - 0.3)) * Math.Pow(Math.Max(0, v), 1.6);
        var pictures = Enumerable.Range(0, 3).Select(k => (Action<DrawingContext>)(x =>
        {
            for (var i = 0; i < 3; i++)
            {
                var from = (i + Rng(k * 3 + i)() * 0.6) / 3 * Tau;
                Comet(x, (i != 0 ? c : warm)[1, 0.5], 0.045 + 0.02 * ((i + k) % 3), v => Polar(from + Round(v) - Round(half), Far(v)), half - 0.3, half);
            }
        })).ToArray();
        for (var i = 0; i < swirls; i++)
        {
            double born = 1.15 * i / swirls, from = Rng(i * 5 + 2)() * Tau;
            layers.Add(new(pictures[i % 3], IconCycle, born, born + life, t =>
            {
                var f = (t - born) / life;
                return Pose.Sized(0.5, 0.5, Size(f), Math.Min(1, f * 4) * (1 - Soft(0.85, 1, f)), Degrees(from + Round(f)));
            }));
        }
        const double length = BurstReach - 0.5, wide = 0.12 * length / BurstReach;
        Action<DrawingContext> ray = x => Fill(x, c[1, 0.85], [new(0, -wide), new(length, 0), new(0, wide)]);
        for (var k = 0; k < 4; k++)
        {
            var turn = k * Tau / 4;
            var at = Polar(turn, 0.5);
            layers.Add(new(ray, IconCycle, bang, bang + 0.55, t =>
            {
                var go = t - bang;
                return new Pose(0.5 + at.X, 0.5 + at.Y, Degrees(turn), Math.Max(0, BurstReach * Ease(go / 0.15) - 0.5) / length, 1 - Ease(go / 0.55));
            }));
        }
        layers.AddRange(Bang(c, 22, 12));
        return layers;
    }

    /// <summary>A circle in ten pieces that light up in turn, each with its rune; it closes in, and the runes fly off.</summary>
    private static List<IconLayer> SpellLayers(Paint c, bool once)
    {
        const double bang = IconBang, radius = 1.02, flight = 1.01;
        const int runes = 10;
        static double Near(double t) => Soft(1.65, 1.95, t);
        var layers = Ready(c, t => (0.15 + 0.45 * Clamp(t / 1.6) + 0.3 * Near(t)) / 0.75, once);
        void Written(DrawingContext x, int i, double far, double width, double size)
        {
            x.PushTransform(new RotateTransform(i * 36));
            x.PushTransform(new TranslateTransform(0, -far));
            Rune(x, Line(c[1, 0.8], width, PenLineCap.Round), i, size);
            Back(x);
        }
        for (var i = 0; i < runes; i++)
        {
            var n = i;
            var lit = 1.6 * (0.04 + n * 0.086);
            layers.Add(new(x =>
            {
                foreach (var (r, width) in new[] { (radius, 0.045), (radius * 0.74, 0.03) })
                {
                    var from = (n - 0.5) / runes * Tau - Tau / 4;
                    Arc(x, Line(c[0.3], width * 2.6), r, from, 1.0 / runes);
                    Arc(x, Line(c[1, 0.6], width), r, from, 1.0 / runes);
                }
                Written(x, n, radius * 0.87, 0.035, 0.085);
            }, IconCycle, lit, bang, t => Pose.Sized(0.5, 0.5, 1 - 0.26 / radius * Near(t), Clamp((t - lit) / 0.16), Degrees(t * 0.4 + Math.Pow(Math.Max(0, t - 1.2), 3) * 6))));
        }
        layers.Add(new(x =>
        {
            for (var i = 0; i < runes; i++) Written(x, i, flight, 0.045, 0.11);
        }, IconCycle, bang, bang + 0.65, t =>
        {
            double go = t - bang, past = go / 0.65;
            return Pose.Sized(0.5, 0.5, (0.66 + (flight - 0.66) * Ease(past)) / flight, 1 - past, Degrees(2 + go * 2));
        }));
        layers.AddRange(Bang(c, 16, 15));
        return layers;
    }
}
