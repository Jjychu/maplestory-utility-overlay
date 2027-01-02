using System.Numerics;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using MapleOverlay.App.Overlay;
using MapleOverlay.Core.Alerts;
using Windows.UI.Composition;
using Point = System.Windows.Point;

namespace MapleOverlay.App.Alerts;

// Sandstorm as Windows plays it (CompositionGlowWindow).
internal static partial class Sketches
{
    /// <summary>One streak of sand: how far along it starts, its height (share of the screen's), how near it is (0-1) and its whiteness.</summary>
    internal readonly record struct Streak(double Start, double Down, double Near, double Light)
    {
        /// <summary>Units of a 1280 wide screen a second.</summary>
        public double Speed => 380 + Near * 620;
    }

    /// <summary>How far a streak goes before it comes round again: the screen and a bit on both sides.</summary>
    private const double StreakTrack = ScreenWidth + 80;

    private static readonly Streak[] Streaks = MakeStreaks();

    private static Streak[] MakeStreaks()
    {
        var r = Rng(61);
        var streaks = new Streak[330];
        for (var i = 0; i < streaks.Length; i++)
        {
            double near = r(), start = r() * 1400, down = r();
            streaks[i] = new Streak(start, down, near, r());
        }
        return streaks;
    }

    /// <summary>How high streak number <paramref name="i"/> is at <paramref name="px"/>, on a screen <paramref name="h"/> high.</summary>
    private static double StreakHeight(int i, double px, double h) => Wrap(StreakRise(i, px, h), h);

    /// <summary>The same before it comes round from the bottom of the screen to its top.</summary>
    private static double StreakRise(int i, double px, double h) => Streaks[i].Down * h + px * 0.06 + Math.Sin(px / 170 + i) * 12;

    private static double StreakStrength(int i, double px, double py, double h) => (0.22 + Streaks[i].Near * 0.5) * Clear(px, py, h, 0.42);

    /// <summary>
    /// Sandstorm from parts that Windows moves. The streaks are as many, as fast and as bright as in <see cref="SandScreen"/>, but fly in clumps of twelve.
    /// Its haze changes shape all the time, which a picture can't: here it is two pictures of such haze, sliding over each other at the speeds
    /// of its two layers of noise.
    /// </summary>
    public static CompositionLook ComposedSand(CompositionStage stage, PixelRect bounds, AlertColor color, double speed, bool edges = false)
    {
        var compositor = stage.Compositor;
        var look = new CompositionLook(compositor.CreateContainerVisual());
        try
        {
            var c = new Paint(color.R, color.G, color.B);
            var k = bounds.Width / ScreenWidth;
            var h = bounds.Height / k;
            var linear = look.Hold(compositor.CreateLinearEasingFunction());
            var jump = look.Hold(compositor.CreateStepEasingFunction(1)); // stays, and is there at once at the end

            var haze = look.Group();
            var clear = look.Hold(compositor.CreateSurfaceBrush(look.Hold(stage.Upload(HazeMask(h, edges)))));
            clear.Stretch = CompositionStretch.Fill;
            for (var layer = 0; layer < HazeLayers.Length; layer++)
            {
                var (pace, _, _) = HazeLayers[layer];
                var picture = look.Hold(compositor.CreateSurfaceBrush(look.Hold(stage.Upload(HazePicture(layer, c, h)))));
                picture.Stretch = CompositionStretch.None;
                picture.HorizontalAlignmentRatio = 0;
                picture.VerticalAlignmentRatio = 0;
                picture.Scale = new Vector2((float)(HazeStep * k), (float)(bounds.Height / (double)HazeRows));
                using (var slide = compositor.CreateScalarKeyFrameAnimation())
                {
                    slide.InsertKeyFrame(0, (float)(-HazeLoop * k));
                    slide.InsertKeyFrame(1, 0, linear);
                    Forever(slide, HazeLoop / pace);
                    picture.StartAnimation("Offset.X", slide);
                }
                var masked = look.Hold(compositor.CreateMaskBrush());
                (masked.Source, masked.Mask) = (picture, clear); // the haze moves, where it is fainter doesn't
                var sheet = look.Hold(compositor.CreateSpriteVisual());
                sheet.Size = new Vector2(bounds.Width, bounds.Height);
                sheet.Brush = masked;
                using (var gust = compositor.CreateScalarKeyFrameAnimation())
                {
                    const int steps = 24;
                    for (var i = 0; i <= steps; i++)
                    {
                        gust.InsertKeyFrame((float)i / steps, (float)(0.8 + 0.2 * Math.Sin(Tau * i / steps)), linear);
                    }
                    Forever(gust, Tau / 1.3);
                    sheet.StartAnimation("Opacity", gust);
                }
                haze.Children.InsertAtTop(sheet);
            }

            var sand = look.Group();
            var high = h + ClumpHeight; // a clump comes round out of sight
            foreach (var clump in edges ? EdgeClumps : Clumps)
            {
                var level = clump.Level(h);
                // Along the edges it stays at its height, so how faint each streak is can be part of the picture.
                var picture = ClumpPicture(clump, c, k, edges ? y => Band(level - ClumpHeight + y, h) : null);
                var flock = look.Hold(compositor.CreateSpriteVisual());
                flock.Brush = look.Hold(compositor.CreateSurfaceBrush(look.Hold(stage.Upload(picture))));
                flock.Size = new Vector2(picture.PixelWidth, picture.PixelHeight);

                using var fly = compositor.CreateVector3KeyFrameAnimation();
                using var fade = edges ? null : compositor.CreateScalarKeyFrameAnimation();
                foreach (var (at, px, py, again) in edges ? clump.LevelPath(h) : clump.Path(high))
                {
                    var easing = again ? (CompositionEasingFunction)jump : linear;
                    fly.InsertKeyFrame((float)at, new Vector3((float)((px - ClumpWidth) * k), (float)((py - ClumpHeight) * k), 0), easing);
                    fade?.InsertKeyFrame((float)at, (float)Clear(px - ClumpWidth / 2, py - ClumpHeight / 2, h, 0.42), easing);
                }
                Forever(fly, ClumpTrack / clump.Speed);
                flock.StartAnimation("Offset", fly);
                if (fade is not null)
                {
                    Forever(fade, ClumpTrack / clump.Speed);
                    flock.StartAnimation("Opacity", fade);
                }
                sand.Children.InsertAtTop(flock);
            }
            return look;

            void Forever(KeyFrameAnimation animation, double seconds)
            {
                animation.Duration = TimeSpan.FromSeconds(seconds / speed);
                animation.IterationBehavior = AnimationIterationBehavior.Forever;
            }
        }
        catch
        {
            look.Dispose();
            throw;
        }
    }

    // ----- clumps of sand -----

    private const double ClumpWidth = 350, ClumpHeight = 190, ClumpTrack = ScreenWidth + ClumpWidth;
    private const int ClumpStreaks = 12;

    /// <summary>
    /// The streaks as Windows moves them, twelve at a time. There are half as many again as in <see cref="Streaks"/>: a clump's way round is longer and
    /// higher than the screen, so about a third of them are out of sight.
    /// </summary>
    internal static readonly Clump[] Clumps = MakeClumps();

    /// <summary>Those that fly along the top and bottom with "Edges": every other one, as far apart there as they are over the whole screen.</summary>
    internal static readonly Clump[] EdgeClumps = [.. Clumps.Where((_, i) => i % 2 == 0)];

    private static Clump[] MakeClumps()
    {
        var r = Rng(62);
        return [.. Streaks.Concat(Streaks.Take(Streaks.Length / 2)).OrderBy(s => s.Near).Chunk(ClumpStreaks).Select((together, i) => new Clump(
            i, r() * ClumpTrack, r(), together.Average(s => s.Near),
            [.. together.Select((s, n) => (s, new Point(
                ClumpWidth - 2 - (n % 4 + r()) * (ClumpWidth - 32) / 4, 3 + (n / 4 + r()) * (ClumpHeight - 6) / 3)))]))];
    }

    /// <summary>
    /// Streaks about as near as each other, that fly together as one picture: what Windows moves costs it about the same each, however small,
    /// so 330 streaks on their own cost as much as WPF's drawing.
    /// </summary>
    internal sealed record Clump(int Number, double Start, double Down, double Near, (Streak Streak, Point At)[] Members)
    {
        public double Speed => 380 + Near * 620;

        /// <summary>How low its bottom is with "Edges", on a screen <paramref name="h"/> high: at the top and at the bottom in turn.</summary>
        public double Level(double h) => Number / 2 % 2 == 0 ? ClumpHeight - Down * 20 : h + Down * 20;

        /// <summary>As <see cref="Path"/>, but level, swaying a little.</summary>
        public IEnumerable<(double At, double Px, double Py, bool Again)> LevelPath(double h)
        {
            foreach (var (at, px, again) in StreakSteps(Start, ClumpTrack))
            {
                yield return (at, px, Level(h) + Math.Sin(px / 170 + Number) * 12, again);
            }
        }

        /// <summary>
        /// Where its bottom right corner is, when (0 to 1), on a field <paramref name="high"/> high: <see cref="StreakSteps"/> with its height, and with
        /// the moments it leaves at the bottom and is back at the top (or the other way). "Again" says it has jumped there.
        /// </summary>
        public IEnumerable<(double At, double Px, double Py, bool Again)> Path(double high)
        {
            const double blink = 0.00001;
            (double At, double Px, double Height)? before = null;
            foreach (var (at, px, round) in StreakSteps(Start, ClumpTrack))
            {
                var again = round;
                var height = Down * high + px * 0.06 + Math.Sin(px / 170 + Number) * 12;
                if (!again && before is { } last && Math.Floor(last.Height / high) != Math.Floor(height / high))
                {
                    var down = height > last.Height;
                    var edge = Math.Max(Math.Floor(last.Height / high), Math.Floor(height / high)) * high;
                    var share = (edge - last.Height) / (height - last.Height);
                    var when = last.At + (at - last.At) * share;
                    if (when > last.At + blink && when < at - 2 * blink)
                    {
                        var across = last.Px + (px - last.Px) * share;
                        yield return (when, across, down ? high : 0, false);
                        yield return (when + blink, across, down ? 0 : high, true);
                    }
                    else
                    {
                        again = true; // right at one of the steps
                    }
                }
                yield return (at, px, Wrap(height, high), again);
                before = (at, px, height);
            }
        }
    }

    private static BitmapSource ClumpPicture(Clump clump, Paint c, double k, Func<double, double>? strength = null)
    {
        var visual = new DrawingVisual();
        using (var x = visual.RenderOpen())
        {
            x.PushTransform(new ScaleTransform(k, k));
            foreach (var ((_, _, near, light), at) in clump.Members)
            {
                x.DrawLine(Line(c[(0.22 + near * 0.5) * (strength?.Invoke(at.Y) ?? 1), 0.15 + light * 0.6], 0.8 + near * 1.3, PenLineCap.Round),
                    at, new Point(at.X - 6 - near * 20, at.Y - 0.4 - near * 1.3));
            }
        }
        var picture = new RenderTargetBitmap((int)Math.Ceiling(ClumpWidth * k), (int)Math.Ceiling(ClumpHeight * k), 96, 96, PixelFormats.Pbgra32);
        picture.Render(visual);
        return picture;
    }

    /// <summary>
    /// The moments of one trip of something that starts <paramref name="start"/> along: when (0 to 1), how far along the track, and whether it has
    /// just come round from the right to the left.
    /// </summary>
    internal static IEnumerable<(double At, double Px, bool Again)> StreakSteps(double start, double track)
    {
        const int parts = 12;
        const double blink = 0.0002;
        var from = Wrap(start, track);
        if (from > track * (1 - 2 * blink))
        {
            from = 0; // as good as round already
        }
        var round = 1 - from / track;
        yield return (0, from, false);
        for (var i = 1; i < parts; i++)
        {
            var at = (i * track / parts - from) / track;
            if (at > blink && at < round - blink)
            {
                yield return (at, i * track / parts, false);
            }
        }
        if (round < 1 - 2 * blink && round > blink)
        {
            yield return (round, track, false);
            yield return (round + blink, 0, true);
            for (var i = 1; i < parts; i++)
            {
                var at = round + (double)i / parts;
                if (at > round + 2 * blink && at < 1 - blink)
                {
                    yield return (at, i * track / parts, false);
                }
            }
            yield return (1, from, false);
        }
        else
        {
            yield return (1, track, false);
        }
    }

    // ----- haze -----

    /// <summary>The haze pictures: their speed (units a second), strength, and where in the noise they are.</summary>
    private static readonly (double Pace, double Strength, double Place)[] HazeLayers = [(495, 0.85, 0), (384, 0.25, 31)];

    /// <summary>After this many units the haze is the same again, so sliding on from the start can't be seen. A whole number of each noise's cells.</summary>
    private const double HazeLoop = 2640;

    /// <summary>Units of the screen to a pixel of haze, as coarse as <see cref="Veil"/>.</summary>
    private const double HazeStep = 8;

    private const int HazeRows = 90;

    /// <summary>One loop of haze and a screen's width more.</summary>
    private static BitmapSource HazePicture(int layer, Paint c, double h)
    {
        var (_, strength, place) = HazeLayers[layer];
        const int loop = (int)(HazeLoop / HazeStep), width = loop + (int)(ScreenWidth / HazeStep) + 1;
        var tint = c[1, 0.3];
        var pixels = new byte[width * HazeRows * 4];
        for (var j = 0; j < HazeRows; j++)
        {
            var b = (j + 0.5) * h / HazeRows + place * 62;
            for (var i = 0; i < width; i++)
            {
                var a = (i % loop + 0.5) * HazeStep;
                var n = Around(a / 330, b / 62 + Around(a / 264, 3 + place, 10) * 1.6, 8) * 0.7 + Around(a / 120, b / 26, 22) * 0.3;
                var alpha = Soft(0.42, 0.85, n) * 0.3 * strength;
                var at = (j * width + i) * 4;
                (pixels[at], pixels[at + 1], pixels[at + 2], pixels[at + 3]) =
                    ((byte)Math.Round(tint.B * alpha), (byte)Math.Round(tint.G * alpha), (byte)Math.Round(tint.R * alpha), (byte)Math.Round(255 * alpha));
            }
        }
        return BitmapSource.Create(width, HazeRows, 96, 96, PixelFormats.Pbgra32, null, pixels, width * 4);

        // Noise that is the same again after a number of cells.
        static double Around(double x, double y, int cells)
        {
            var share = x / cells;
            // Near the end it turns into what came before the start.
            const double blend = 0.25;
            var t = Soft(1 - blend, 1, share);
            return t <= 0 ? Noise(x, y) : Noise(x, y) * (1 - t) + Noise(x - cells + 64, y) * t;
        }
    }

    /// <summary>How much of the haze shows where: fainter over the middle, or only along the top and bottom.</summary>
    private static BitmapSource HazeMask(double h, bool edges)
    {
        const int width = 160;
        var pixels = new byte[width * HazeRows * 4];
        for (var j = 0; j < HazeRows; j++)
        {
            for (var i = 0; i < width; i++)
            {
                var down = (j + 0.5) * h / HazeRows;
                var share = (byte)Math.Round(255 * (edges ? Band(down, h) : Clear((i + 0.5) * ScreenWidth / width, down, h, 0.4)));
                pixels.AsSpan((j * width + i) * 4, 4).Fill(share);
            }
        }
        return BitmapSource.Create(width, HazeRows, 96, 96, PixelFormats.Pbgra32, null, pixels, width * 4);
    }
}
