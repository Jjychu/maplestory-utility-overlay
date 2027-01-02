using System.Numerics;
using System.Windows;
using System.Windows.Media;
using MapleOverlay.Core.Alerts;
using Windows.UI.Composition;
using ContainerVisual = Windows.UI.Composition.ContainerVisual;
using Point = System.Windows.Point;

namespace MapleOverlay.App.Alerts;

// The sketched screen looks that go on for as long as the glow is up, from parts that Windows moves. Their numbers are those of the WPF looks; where
// a look changes shape in a way that pictures can't, the summary says what it does instead.
internal static partial class Sketches
{
    /// <summary>Adds the parts of <paramref name="pattern"/> on a screen <see cref="ScreenWidth"/> units wide, or null for a look that only WPF draws.</summary>
    public static Action<CompositionParts>? Moved(AlertColor color, ScreenGlowPattern pattern, int shownCorners, bool edges = false)
    {
        var c = new Paint(color.R, color.G, color.B);
        return pattern switch
        {
            ScreenGlowPattern.Bloom => parts => MovedBloom(parts, c, shownCorners),
            ScreenGlowPattern.ConstellationDrift => parts => MovedDrift(parts, c),
            ScreenGlowPattern.PetalGust => parts => MovedGust(parts, c, edges),
            ScreenGlowPattern.Mist => parts => MovedMist(parts, c),
            ScreenGlowPattern.BladeFlurry => parts => MovedFlurry(parts, c),
            ScreenGlowPattern.ChaosClaws => parts => MovedClaws(parts, c),
            ScreenGlowPattern.ChaosBurst => parts => MovedChaosBurst(parts, c),
            ScreenGlowPattern.DiamondDust => parts => MovedDust(parts, c, edges),
            ScreenGlowPattern.RavenFlock => parts => MovedRavens(parts, c, edges),
            ScreenGlowPattern.TalismanBurst => parts => MovedTalisman(parts, c, burn: false),
            ScreenGlowPattern.TalismanBurn => parts => MovedTalisman(parts, c, burn: true),
            ScreenGlowPattern.CollapsingStar => parts => MovedStar(parts, c),
            ScreenGlowPattern.SpellCircle => parts => MovedSpell(parts, c),
            ScreenGlowPattern.LastSecond => parts => MovedClock(parts, c),
            _ => null,
        };
    }

    private static double Degrees(double angle) => angle * 360 / Tau;

    /// <summary>The speed nearest to <paramref name="rate"/> (radians a second) that is back where it began after <paramref name="seconds"/>.</summary>
    private static double Whole(double rate, double seconds) => Math.Max(1, Math.Round(rate * seconds / Tau)) * Tau / seconds;

    // ----- bloom -----

    private static void MovedBloom(CompositionParts parts, Paint c, int shownCorners)
    {
        var flower = parts.Drawn(x => Flower(x, 1, c));
        var corners = new[] { (0.0, 0.0), (parts.Width, 0.0), (parts.Width, parts.Height), (0.0, parts.Height) };
        for (var k = 0; k < 4; k++)
        {
            if ((shownCorners & (1 << k)) == 0) continue;
            var (a, b) = corners[k];
            var node = parts.Node();
            node.Offset = new Vector3((float)a, (float)b, 0);
            parts.Open(node, 0.7, t => Pose.Sized(0, 0, Ease(t / 0.7), 1));
            var part = parts.Child(flower, node);
            var way = k % 2 == 1 ? -1 : 1;
            parts.Loop(part, "RotationAngleInDegrees", Tau / 0.12, 0, p => way * 360 * p, 1);
            parts.Loop(part, "Scale", Tau / 2.4, 0, p => Same(1 + 0.05 * Math.Sin(p * Tau)), 24);
        }
    }

    private static Vector3 Same(double scale) => new((float)scale, (float)scale, 1);

    // ----- constellation drift -----

    /// <summary>The stars twinkle and light up in turn as before, but the chain sways as one: links between stars that each go their own way would need a part each.</summary>
    private static void MovedDrift(CompositionParts parts, Paint c)
    {
        const double deep = 170, round = 46.0 / 14; // the bright patch's way round
        double w = parts.Width, h = parts.Height;
        var stars = ScreenStars(h);
        var n = stars.Count;
        static Vector3 Sway(double p) => new((float)(9 * Math.Sin(p * Tau)), (float)(9 * Math.Cos(p * Tau)), 0);
        void Swaying(Windows.UI.Composition.Visual part)
        {
            var at = part.Offset;
            parts.Loop(part, "Offset", Tau / 0.8, 0, p => at + Sway(p), 24);
        }

        // The chain in four strips, as most of the screen has none of it.
        foreach (var strip in new[] { new Rect(0, 0, w, deep), new Rect(0, h - deep, w, deep), new Rect(0, deep, deep, h - 2 * deep), new Rect(w - deep, deep, deep, h - 2 * deep) })
        {
            var links = parts.Picture(strip.Width, strip.Height, x =>
            {
                x.PushClip(new RectangleGeometry(new Rect(strip.Size)));
                x.PushTransform(new TranslateTransform(-strip.X, -strip.Y));
                StarLinks(x, stars, n, 2, c);
                Back(x);
            });
            var part = parts.Add(links, strip.X, strip.Y);
            Swaying(part);
            parts.Open(part, 0.9, t => new Pose(0, 0, Opacity: Clamp(t / 0.9)));
        }
        const double size = 24;
        var star = parts.Drawn(x =>
        {
            x.DrawEllipse(new RadialGradientBrush { GradientStops = [new(c[0.75], 0), new(c[0], 1)] }, null, default, size * 1.7, size * 1.7);
            Star(x, 0, 0, size, c);
        }, 1.4);
        for (var i = 0; i < n; i++)
        {
            var (a, b, r) = stars[i];
            var number = i;
            var part = parts.Child(star, null, a, b);
            Swaying(part);
            parts.Loop(part, "Scale", 2 * round, 0, p =>
            {
                var near = Math.Max(0, 1 - Wrap(p * 2 * n - number, n) / 6);
                return Same(r / size * (0.85 + 0.2 * Math.Sin(3 * p * Tau + number * 1.9) + 0.6 * near));
            }, 60);
            parts.Open(part.Parent, 0.9, t => new Pose(0, 0, Opacity: Clamp((t / 0.9 * n - number) * 2)));
        }
    }

    // ----- petal gust -----

    private static void MovedGust(CompositionParts parts, Paint c, bool edges)
    {
        var h = parts.Height;
        const double size = 16;
        var petals = new[] { 0.05, 0.3, 0.55 }.Select(light => parts.Drawn(x =>
        {
            x.PushTransform(new ScaleTransform(size, size));
            GustPetal(x, c, 1, light);
            x.Pop();
        })).ToArray();
        var r = Rng(14);
        for (var i = 0; i < (edges ? 44 : 64); i++)
        {
            double z = r(), v = 60 + z * 90, x0 = r() * ScreenWidth * 1.2, down = r(), y0 = down * h, own = 6 + z * 10;
            // Three times round across in the time it falls twice (it fell 1.8 times), so its way repeats.
            double seconds = 3 * (ScreenWidth + 60) / (v * 1.25), fall = 2 * (h + 40) / seconds, sway = Whole(1.4, seconds);
            var n = i;
            double Across(double t) => x0 + t * v * 1.25;
            double Down(double t) => y0 + t * fall + Math.Sin(t * sway + n * 2) * 22;
            var part = parts.Child(petals[i % 3]);
            parts.Play(part, seconds, 0, seconds, t =>
            {
                double px = Wrap(Across(t), ScreenWidth + 60) - 30, py = Wrap(Down(t), h + 40) - 20;
                if (!edges) return new Pose(px, py, Opacity: (0.55 + z * 0.4) * Clear(px, py, h, 0.38));
                var deep = 12 + Math.Pow(down, 1.3) * 120 + Math.Sin(t * sway + n * 2) * 10;
                py = n % 2 == 0 ? deep : h - deep;
                return new Pose(px, py, Opacity: (0.55 + z * 0.4) * Band(py, h));
            }, 0.2, t => (int)Math.Floor(Across(t) / (ScreenWidth + 60)) * 100 + (edges ? 0 : (int)Math.Floor(Down(t) / (h + 40))));
            parts.Loop(part, "RotationAngleInDegrees", Tau / (0.6 + z), 0, p => 360 * p + Degrees(n), 1);
            parts.Loop(part, "Scale", Tau / 2 / (1.3 + z), 0, p => new Vector3((float)(own / size * (0.3 + 0.7 * Math.Abs(Math.Cos(p * Tau / 2 + n)))), (float)(own / size), 1), 14);
        }
    }

    // ----- mist -----

    /// <summary>Two sheets of mist that slide along the edges at the speeds of its two layers of noise. WPF's changes shape as it goes.</summary>
    private static void MovedMist(CompositionParts parts, Paint c)
    {
        const double deep = 250, step = 8, loop = 2400;
        double w = parts.Width, h = parts.Height;
        foreach (var (pace, wide, high, place, reach, strength) in new[] { (63.0, 150.0, 74.0, 0.0, 165.0, 0.85), (-38.0, 100.0, 50.0, 31.0, 200.0, 0.6) })
        {
            var cells = (int)(loop / wide);
            var sheet = parts.Pixels((int)((loop + w) / step) + 1, (int)Math.Ceiling(h / step), step, (i, j) =>
            {
                double a = i * step % loop, b = j * step;
                var n = Repeating(a / wide + Repeating(a / 200, b / 130 + place, 12) * 1.6, b / high + place, cells) * 0.65 + Repeating(a / 60, b / 34 + place, 40) * 0.35;
                return c[strength * (0.08 + Soft(0.3, 0.75, n) * 0.85), 0.2 + n * 0.55];
            });
            var mask = parts.Pixels((int)(w / step), (int)Math.Ceiling(h / step), step, (i, j) =>
                Color.FromArgb((byte)(255 * (1 - Soft(10, reach, EdgeOf((i + 0.5) * step, (j + 0.5) * step, h)))), 255, 255, 255));
            foreach (var strip in new[] { new Rect(0, 0, w, deep), new Rect(0, h - deep, w, deep), new Rect(0, deep, deep, h - 2 * deep), new Rect(w - deep, deep, deep, h - 2 * deep) })
            {
                parts.Slide(sheet, mask, strip, loop, pace);
            }
        }
    }

    /// <summary><see cref="Noise"/> that is the same again after a number of cells.</summary>
    private static double Repeating(double x, double y, int cells)
    {
        x = Wrap(x, cells);
        var t = Soft(0.75, 1, x / cells);
        return t <= 0 ? Noise(x, y) : Noise(x, y) * (1 - t) + Noise(x - cells + 64, y) * t;
    }

    // ----- blade flurry -----

    private static void MovedFlurry(CompositionParts parts, Paint c)
    {
        const double rate = 7.5, life = 0.85, length = 700, thick = 14;
        const int cuts = 28; // then the same ones again
        var h = parts.Height;
        var blade = parts.Drawn(x => Blade(x, 0, 0, length, 0, thick, 1, c));
        for (var i = 0; i < cuts; i++)
        {
            var (a, b, a2, b2, wide) = FlurryCut(i, h);
            double whole = Math.Sqrt((a2 - a) * (a2 - a) + (b2 - b) * (b2 - b)), angle = Degrees(Math.Atan2(b2 - b, a2 - a)), start = i / rate;
            parts.Play(parts.Child(blade), cuts / rate, start, start + life, t =>
            {
                var f = (t - start) / life;
                double head = Ease(f / 0.4), tail = Soft(0.25, 1, f) * 0.75;
                return new Pose(a + (a2 - a) * tail, b + (b2 - b) * tail, angle, whole * Math.Max(0, head - tail) / length, wide * (1 - f * 0.5) / thick, 1 - Soft(0.45, 1, f));
            });
        }
    }

    // ----- chaos claws and chaos burst -----

    /// <summary>A slash's three pictures (smear, scratches hot and burnt, shreds) at one size. Left out: the single bright picture as it lands.</summary>
    private sealed record SlashCuts(Cut Smear, Cut Hot, Cut Burnt, Cut Shreds);

    private static SlashCuts SlashPictures(CompositionParts parts, int k, double length, double w, Paint c) => new(
        parts.Drawn(x => SlashSmear(x, Gashes[k % 6], length, w, 1, false, c)),
        parts.Drawn(x => SlashArms(x, Gashes[k % 6], length, w, 0, 0, c)),
        parts.Drawn(x => SlashArms(x, Gashes[k % 6], length, w, 1, 0.6, c)),
        parts.Drawn(x =>
        {
            SlashShreds(x, Gashes[k % 6], length, w, 1, c);
            SlashSpecks(x, Gashes[k % 6], length, w, 0.7, c);
        }));

    private static void MovedSlash(CompositionParts parts, SlashCuts cuts, double cycle, double start, double a, double b, double g, double scale, double scaleY, int k)
    {
        const double life = 1.45;
        var flip = k % 2 != 0 ? -1 : 1;
        var angle = Degrees(g);
        double Seen(double age) => Soft(0.06, 0.25, age) * (1 - Soft(0.95, 1.45, age));
        // What goes on past the end of the round is at the start of the next.
        void Put(Cut cut, double from, double to, Func<double, (double X, double Y, double Opacity)> at)
        {
            Pose At(double age)
            {
                var (x, y, opacity) = at(age);
                return new Pose(a, b, angle, x * scale, y * scale * scaleY * flip, opacity);
            }
            var end = start + to;
            parts.Play(parts.Child(cut), cycle, start + from, Math.Min(cycle, end), t => At(t - start));
            if (end > cycle + 0.05 && start + from < cycle) parts.Play(parts.Child(cut), cycle, 0, end - cycle, t => At(t + cycle - start));
        }
        Put(cuts.Smear, 0, 0.42, age => (0.35 + 0.65 * Ease(age / 0.07), 0.75 + 0.25 * (1 - Soft(0.16, 0.42, age)), (1 - Soft(0.16, 0.42, age)) * 0.9));
        Put(cuts.Burnt, 0.45, life, age => (1, 1, Seen(age)));
        Put(cuts.Hot, 0.06, 1.25, age => (1, 1, Seen(age) * (1 - Soft(0.75, 1.25, age))));
        Put(cuts.Shreds, 0.12, life, age => (1 + (age - 0.12) * 0.3, 1 + (age - 0.12) * 0.3, Math.Min(1, (age - 0.12) * 6) * (1 - Soft(0.95, 1.45, age)) * 0.9));
    }

    private static void MovedClaws(CompositionParts parts, Paint c)
    {
        const double cycle = 2.4, length = 340, wide = 51;
        var h = parts.Height;
        var cuts = Enumerable.Range(0, 6).Select(k => SlashPictures(parts, k, length, wide, c)).ToArray();
        var r = Rng(8);
        for (var i = 0; i < ChaosHits.Length; i++)
        {
            var (a, b, g) = ChaosHits[i];
            double j = r(), z = r(), y = r();
            MovedSlash(parts, cuts[i % 6], cycle, i * 0.09, a + (j - 0.5) * 36, b * h / 720 + (z - 0.5) * 16, g + (y - 0.5) * 0.16 + (i % 3 == 1 ? Math.PI : 0),
                (310 + z * 60) / length, (46 + j * 10) / wide * length / (310 + z * 60), i);
        }
    }

    private static void MovedChaosBurst(CompositionParts parts, Paint c)
    {
        var r = Rng(8);
        for (var i = 0; i < Burst6.Length; i++)
        {
            var (g, u, v) = Burst6[i];
            var cuts = SlashPictures(parts, i, i == 5 ? 540 : 660, 88, c);
            MovedSlash(parts, cuts, 3, i * 0.12, ScreenWidth * 0.5 + u * 640, parts.Height * 0.5 + v * 640, g + (r() - 0.5) * 0.14 + (i % 2 != 0 ? Math.PI : 0), 1, 1, i);
        }
    }

    // ----- diamond dust and ravens -----

    /// <summary>
    /// The specks drift in clumps of eight, and 72 stars that twinkle longer and more often stand for the 170 that each were either: as many parts as that would cost too much.
    /// Nothing here is a group that fades as one, which took the graphics card seven times as long as single parts.
    /// </summary>
    private static void MovedDust(CompositionParts parts, Paint c, bool edges)
    {
        const double size = 20;
        var h = parts.Height;
        void Drift(SpriteVisual part, Func<double> r, double wide, double high)
        {
            double w = ScreenWidth + wide, tall = h + high, x0 = r() * w, y0 = r() * tall, across = 12 + r() * 26, down = 16 + r() * 34;
            // Its way repeats: twice across, and as many times down as comes nearest.
            var seconds = 2 * w / across;
            var falls = Math.Max(1, Math.Round(seconds * down / tall));
            double Across(double t) => x0 + 2 * w * t / seconds;
            double Down(double t) => y0 + falls * tall * t / seconds;
            parts.Play(part, seconds, 0, seconds, t =>
            {
                double px = Wrap(Across(t), w) - wide / 2, py = Wrap(Down(t), tall) - high / 2;
                return new Pose(px, py, Opacity: edges ? 1 - Soft(50, 180, EdgeOf(px, py, h)) : 0.38 + 0.62 * Soft(130, 450, Math.Abs(px - ScreenWidth / 2)));
            }, 1, t => (int)Math.Floor(Across(t) / w) * 100 + (int)Math.Floor(Down(t) / tall));
        }
        for (var i = 0; i < 24; i++)
        {
            const double wide = 150, high = 110;
            var r = Rng(i * 13 + 5);
            var specks = parts.Drawn(x =>
            {
                for (var k = 0; k < 8; k++) x.DrawEllipse(Brush(c[0.8 * 0.35, 0.6]), null, new Point((r() - 0.5) * wide, (r() - 0.5) * high), 1.6, 1.6);
            });
            Drift(parts.Child(specks), r, wide, high);
        }
        var star = parts.Drawn(x => Star(x, 0, 0, size, c));
        for (var i = 0; i < 72; i++)
        {
            var r = Rng(i * 17 + 9);
            var part = parts.Child(star);
            Drift(part, r, 40, 40);
            var largest = (5 + r() * 15) / size;
            parts.Loop(part, "Scale", Tau / 2 / (2 + r() * 2.4), r(), p => Same(largest * Math.Pow(Math.Sin(p * Tau / 2), 2.5)), 16);
        }
    }

    private static void MovedRavens(CompositionParts parts, Paint c, bool edges)
    {
        const double w = ScreenWidth, size = 51;
        var h = parts.Height;
        Color body = c[1, -0.9], rim = c[0.8, 0.15];
        var trunk = parts.Drawn(x => Raven(x, size, 0, body, rim, wings: false));
        var wings = parts.Drawn(x => Raven(x, size, Tau / 4, body, rim, trunk: false));
        for (var i = 0; i < 22; i++)
        {
            var r = Rng(i * 23 + 4);
            double z = 17 + Math.Pow(r(), 2) * 34, seconds = (w + 240) / (120 + z * 4.2), x0 = r() * (w + 240), down = r(), y0 = 40 + down * (h - 150), sway = Whole(1.3, seconds), flap = 8 + r() * 4;
            var n = i;
            double Across(double t) => x0 + t * (w + 240) / seconds;
            var node = parts.Node();
            parts.Play(node, seconds, 0, seconds, t =>
            {
                var a = Wrap(Across(t), w + 240) - 120;
                var b = y0 + Math.Sin(t * sway + n) * 20 - a / w * 40;
                if (edges) b = (n % 2 == 0 ? 35 + down * 75 : h - 110 + down * 75) + Math.Sin(t * sway + n) * 12;
                return Pose.Sized(a, b, z / size, edges ? 1 : 0.42 + 0.58 * Soft(160, 470, Math.Abs(a - w / 2)), Degrees(-0.1 + Math.Cos(t * sway + n) * 0.13));
            }, 0.15, t => (int)Math.Floor(Across(t) / (w + 240)));
            // A wing beat is the spread wings squeezed flat and turned over.
            parts.Loop(parts.Child(wings, node), "Scale", Tau / flap, 0, p => new Vector3(1, (float)Math.Sin(p * Tau + n * 2), 1), 16);
            parts.Child(trunk, node);
        }
        var feather = parts.Drawn(x => Feather(x, 30, 4.5, c, -0.8));
        for (var i = 0; i < 16; i++)
        {
            var r = Rng(i * 7 + 60);
            double x0 = ScreenBorder.Across(r(), w, edges), y0 = r() * h, seconds = (h + 40) / (34 + r() * 30), sway = Whole(1.5, seconds), length = 17 + r() * 13;
            var n = i;
            double Down(double t) => y0 + t * (h + 40) / seconds;
            parts.Play(parts.Child(feather), seconds, 0, seconds, t =>
            {
                double a = x0 + Math.Sin(t * sway + n) * 26, b = Wrap(Down(t), h + 40) - 20;
                return new Pose(a, b, Degrees(Math.Sin(t * sway + n) + n), 1, length / 30, 0.75 * Clear(a, b, h, 0.4));
            }, 0.2, t => (int)Math.Floor(Down(t) / (h + 40)));
        }
    }
}
