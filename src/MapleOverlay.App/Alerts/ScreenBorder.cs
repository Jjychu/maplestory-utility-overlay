using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Shapes;
using MapleOverlay.Core.Alerts;

namespace MapleOverlay.App.Alerts;

/// <summary>The screen border flash: colour coming in from all four edges, like the game's own skip effect.</summary>
internal static class ScreenBorder
{
    /// <summary>How far the colour reaches in, as a share of the screen's height (top and bottom) or width (sides).</summary>
    public const double TopShare = 0.18;
    public const double SideShare = 0.13;

    /// <summary>
    /// A game-sized transparent window is redrawn on the CPU every frame, and what it costs follows the frame rate
    /// (measured with the orbit: about 20% of a core at 60, 10% at 30, 6% at 20, 5% at 15), not the layers or the
    /// window's size. 20 a second still moves the orbit smoothly (60 steps a lap).
    /// </summary>
    public const int FrameRate = 20;

    /// <summary>The orbit is the one glow that visibly travels, so it may run faster than <see cref="FrameRate"/> (the maintainer's choice, about 4 points of a core dearer than 20).</summary>
    public const int OrbitFrameRate = 30;

    public static readonly TimeSpan FadeIn = TimeSpan.FromMilliseconds(60);

    /// <summary>Whether nothing in <paramref name="pattern"/> moves (its motion is only its strength), so it is one picture for as long as it is up.</summary>
    public static bool IsStill(ScreenGlowPattern pattern) => pattern is not (
        ScreenGlowPattern.Orbit or ScreenGlowPattern.OrbitTwin or ScreenGlowPattern.Rain or ScreenGlowPattern.Embers
        or ScreenGlowPattern.Aurora or ScreenGlowPattern.SparkleEdge or ScreenGlowPattern.Scanline
        or ScreenGlowPattern.PetalSides or ScreenGlowPattern.PetalFall
        or ScreenGlowPattern.Fireflies or ScreenGlowPattern.Fireworks or ScreenGlowPattern.CinemaBars);

    /// <summary>The look at full strength, without its fade.</summary>
    public static Grid Build(AlertColor color, ScreenGlowPattern pattern = ScreenGlowPattern.Edges) => pattern switch
    {
        ScreenGlowPattern.Vignette => Vignette(color),
        ScreenGlowPattern.Orbit => Orbit(color, 1),
        ScreenGlowPattern.OrbitTwin => Orbit(color, 2),
        ScreenGlowPattern.Rain => Rain(color),
        ScreenGlowPattern.Embers => Embers(color),
        ScreenGlowPattern.Aurora => Aurora(color),
        ScreenGlowPattern.SparkleEdge => SparkleEdge(color),
        ScreenGlowPattern.Scanline => Scanline(color),
        ScreenGlowPattern.PetalSides => Petals(color, sidesOnly: true),
        ScreenGlowPattern.PetalFall => Petals(color, sidesOnly: false),
        ScreenGlowPattern.Fireflies => Fireflies(color),
        ScreenGlowPattern.Fireworks => Fireworks(color),
        ScreenGlowPattern.CinemaBars => CinemaBars(color),
        _ => Edges(color),
    };

    /// <summary>Washes in from the four edges; they overlap, so the corners are strongest.</summary>
    private static Grid Edges(AlertColor color)
    {
        var full = Color.FromRgb(color.R, color.G, color.B);
        var root = new Grid();
        root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(TopShare, GridUnitType.Star) });
        root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1 - 2 * TopShare, GridUnitType.Star) });
        root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(TopShare, GridUnitType.Star) });
        root.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(SideShare, GridUnitType.Star) });
        root.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1 - 2 * SideShare, GridUnitType.Star) });
        root.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(SideShare, GridUnitType.Star) });
        Add(row: 0, column: 0, rows: 1, columns: 3, from: new Point(0, 0), to: new Point(0, 1));
        Add(row: 2, column: 0, rows: 1, columns: 3, from: new Point(0, 1), to: new Point(0, 0));
        Add(row: 0, column: 0, rows: 3, columns: 1, from: new Point(0, 0), to: new Point(1, 0));
        Add(row: 0, column: 2, rows: 3, columns: 1, from: new Point(1, 0), to: new Point(0, 0));
        return root;

        void Add(int row, int column, int rows, int columns, Point from, Point to)
        {
            var brush = new LinearGradientBrush { StartPoint = from, EndPoint = to };
            brush.GradientStops.Add(new GradientStop(full, 0));
            brush.GradientStops.Add(new GradientStop(Color.FromArgb(70, color.R, color.G, color.B), 0.4));
            brush.GradientStops.Add(new GradientStop(Color.FromArgb(0, color.R, color.G, color.B), 1));
            var wash = new Rectangle { Fill = brush };
            Grid.SetRow(wash, row);
            Grid.SetColumn(wash, column);
            Grid.SetRowSpan(wash, rows);
            Grid.SetColumnSpan(wash, columns);
            root.Children.Add(wash);
        }
    }

    /// <summary>A soft wash all round, the middle clear.</summary>
    private static Grid Vignette(AlertColor color)
    {
        var brush = new RadialGradientBrush { Center = new Point(0.5, 0.5), GradientOrigin = new Point(0.5, 0.5), RadiusX = 0.75, RadiusY = 0.78 };
        brush.GradientStops.Add(new GradientStop(Color.FromArgb(0, color.R, color.G, color.B), 0.45));
        brush.GradientStops.Add(new GradientStop(Color.FromArgb(90, color.R, color.G, color.B), 0.75));
        brush.GradientStops.Add(new GradientStop(Color.FromRgb(color.R, color.G, color.B), 1));
        return new Grid { Children = { new Rectangle { Fill = brush } } };
    }

    /// <summary>How long an orb takes to go once round the screen.</summary>
    public static readonly TimeSpan OrbitLap = TimeSpan.FromSeconds(3);

    /// <summary>The orb's tail as a share of the way round.</summary>
    private const double TailShare = 0.16;

    /// <summary>How many outlines, each a little longer than the last, are stacked into the tail.</summary>
    private const int TailLayers = 18;

    /// <summary>
    /// Like the quickslot glow's Orbit, but smooth: a faint ring round the screen and one or two orbs going round it. An
    /// orb is a tail made of rounded outline segments that all end at the same point (the head) and
    /// differ in length, so their overlap builds up the fade without any steps. Laid out once the size is known.
    /// </summary>
    private static Grid Orbit(AlertColor color, int orbs)
    {
        var c = Color.FromRgb(color.R, color.G, color.B);
        var holder = new Grid { IsHitTestVisible = false };
        var root = new Grid { Children = { holder } };
        root.SizeChanged += (_, _) =>
        {
            AlertAnimations.Stop(holder); // the old outlines' loops would otherwise keep running
            holder.Children.Clear();
            var width = root.ActualWidth;
            var height = root.ActualHeight;
            if (width < 50 || height < 50)
            {
                return;
            }
            var thickness = Math.Max(5, Math.Min(width, height) * 0.011);
            var inset = thickness * 2.5;
            var radius = thickness * 4;
            Rectangle Outline(Color colour, double opacity, double thick) => new()
            {
                Margin = new Thickness(inset), RadiusX = radius, RadiusY = radius, Stroke = new SolidColorBrush(colour),
                StrokeThickness = thick, Opacity = opacity, StrokeDashCap = PenLineCap.Round,
            };
            holder.Children.Add(Outline(c, 0.3, thickness));

            // The outline's length, in stroke widths (dash lengths count in them).
            var path = new RoundedRectPath(0, 0, width - 2 * inset - thickness, height - 2 * inset - thickness, radius);
            var lap = path.Perimeter / thickness;
            var glow = new Grid { Effect = new DropShadowEffect { Color = c, ShadowDepth = 0, BlurRadius = thickness * 3, Opacity = 1 } };
            holder.Children.Add(glow);
            for (var orb = 0; orb < orbs; orb++)
            {
                var ahead = orb * lap / orbs;
                for (var layer = 0; layer < TailLayers; layer++)
                {
                    var length = lap * TailShare * (layer + 1) / TailLayers;
                    var outline = Outline(c, 0.13, thickness);
                    outline.StrokeDashArray = [length, lap];
                    glow.Children.Add(outline);
                    // The segment's end is the head: it starts `length` behind it and goes once round per lap.
                    var from = length - ahead;
                    var run = new DoubleAnimation { From = from, To = from - lap, Duration = OrbitLap, RepeatBehavior = RepeatBehavior.Forever };
                    Timeline.SetDesiredFrameRate(run, OrbitFrameRate);
                    outline.BeginAnimation(Shape.StrokeDashOffsetProperty, run);
                }
            }
        };
        return root;
    }

    /// <summary>
    /// Streaks of colour falling over the whole screen, which also takes a faint tint of the colour, well under the
    /// streaks. The streaks are laid out once the size is known and each falls on its own animation, starting part way
    /// down so the screen is never empty.
    /// </summary>
    private static Grid Rain(AlertColor color)
    {
        var canvas = new Canvas { ClipToBounds = true, IsHitTestVisible = false };
        var tint = new Rectangle { Fill = new SolidColorBrush(Color.FromArgb(34, color.R, color.G, color.B)), IsHitTestVisible = false };
        var root = new Grid { Children = { tint, canvas } };
        root.SizeChanged += (_, _) =>
        {
            AlertAnimations.Stop(canvas);
            canvas.Children.Clear();
            var random = new Random(7);
            var width = root.ActualWidth;
            var height = root.ActualHeight;
            for (var i = 0; i < 70; i++)
            {
                var x = random.NextDouble() * width;
                var length = height * (0.06 + random.NextDouble() * 0.1);
                var brush = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(0, 1) };
                brush.GradientStops.Add(new GradientStop(Color.FromArgb(0, color.R, color.G, color.B), 0));
                brush.GradientStops.Add(new GradientStop(Color.FromRgb(color.R, color.G, color.B), 1));
                var fall = new TranslateTransform();
                var streak = new Rectangle { Width = 2, Height = length, Fill = brush, Opacity = 0.6, RenderTransform = fall };
                Canvas.SetLeft(streak, x);
                Canvas.SetTop(streak, 0);
                canvas.Children.Add(streak);
                var seconds = 1.1 + random.NextDouble() * 1.5;
                var drop = new DoubleAnimation
                {
                    From = -length, To = height, Duration = TimeSpan.FromSeconds(seconds), RepeatBehavior = RepeatBehavior.Forever,
                    BeginTime = TimeSpan.FromSeconds(-random.NextDouble() * seconds),
                };
                Timeline.SetDesiredFrameRate(drop, FrameRate);
                fall.BeginAnimation(TranslateTransform.YProperty, drop);
            }
        };
        return root;
    }

    /// <summary>A warm wash along the bottom (and a little at the sides) with sparks drifting up the screen.</summary>
    private static Grid Embers(AlertColor color)
    {
        var c = Color.FromRgb(color.R, color.G, color.B);
        var spark = GlowVisuals.Lighten(c, 0.5);
        var canvas = new Canvas { ClipToBounds = true, IsHitTestVisible = false, Effect = new DropShadowEffect { Color = c, ShadowDepth = 0, BlurRadius = 8, Opacity = 1 } };
        var wash = new Rectangle { VerticalAlignment = VerticalAlignment.Stretch, IsHitTestVisible = false };
        var root = new Grid { Children = { wash, canvas } };
        root.SizeChanged += (_, _) =>
        {
            AlertAnimations.Stop(canvas);
            canvas.Children.Clear();
            for (var k = root.Children.Count - 1; k >= 0; k--)
            {
                if (root.Children[k] is Rectangle { Tag: "side" })
                {
                    root.Children.RemoveAt(k);
                }
            }
            var width = root.ActualWidth;
            var height = root.ActualHeight;
            if (width < 50 || height < 50)
            {
                return;
            }
            // One rectangle with a vertical gradient is the bottom glow; the sides get a thin one each.
            var brush = new LinearGradientBrush { StartPoint = new Point(0, 1), EndPoint = new Point(0, EmberMiddleTop) };
            brush.GradientStops.Add(new GradientStop(Color.FromArgb(190, c.R, c.G, c.B), 0));
            brush.GradientStops.Add(new GradientStop(Color.FromArgb(0, c.R, c.G, c.B), 1));
            wash.Fill = brush;
            // The sides reach higher than the middle, so the glow frames the screen: a strip down each side, fading inward and upward.
            foreach (var left in new[] { true, false })
            {
                var side = new Rectangle
                {
                    Tag = "side", Width = width * EmberSideWidth, Height = height * (1 - EmberSideTop), IsHitTestVisible = false,
                    HorizontalAlignment = left ? HorizontalAlignment.Left : HorizontalAlignment.Right,
                    VerticalAlignment = VerticalAlignment.Bottom,
                    Fill = new LinearGradientBrush(Color.FromArgb(150, c.R, c.G, c.B), Color.FromArgb(0, c.R, c.G, c.B), new Point(left ? 0 : 1, 0), new Point(left ? 1 : 0, 0)),
                    OpacityMask = new LinearGradientBrush(Colors.Black, Colors.Transparent, new Point(0, 1), new Point(0, 0)),
                };
                root.Children.Insert(1, side); // in the grid, not the canvas, so its alignment puts it at the screen's side
            }
            var random = new Random(5);
            for (var i = 0; i < EmberCount; i++)
            {
                var size = EmberMinSize + random.NextDouble() * EmberSizeRange;
                var seconds = (3.2 + random.NextDouble() * 3.2);
                var rise = new TranslateTransform();
                var ember = new Ellipse { Width = size, Height = size, Fill = new SolidColorBrush(spark), RenderTransform = rise, Opacity = 0 };
                Canvas.SetLeft(ember, random.NextDouble() * width);
                Canvas.SetTop(ember, height);
                canvas.Children.Add(ember);
                var begin = TimeSpan.FromSeconds(-random.NextDouble() * seconds);
                var up = new DoubleAnimation { From = 0, To = -height * 0.85, Duration = TimeSpan.FromSeconds(seconds), RepeatBehavior = RepeatBehavior.Forever, BeginTime = begin };
                Timeline.SetDesiredFrameRate(up, FrameRate);
                rise.BeginAnimation(TranslateTransform.YProperty, up);
                var fade = new DoubleAnimationUsingKeyFrames { Duration = TimeSpan.FromSeconds(seconds), RepeatBehavior = RepeatBehavior.Forever, BeginTime = begin };
                fade.KeyFrames.Add(new LinearDoubleKeyFrame(0, KeyTime.FromPercent(0)));
                fade.KeyFrames.Add(new LinearDoubleKeyFrame(0.9, KeyTime.FromPercent(0.08)));
                fade.KeyFrames.Add(new LinearDoubleKeyFrame(0, KeyTime.FromPercent(1)));
                Timeline.SetDesiredFrameRate(fade, FrameRate);
                ember.BeginAnimation(UIElement.OpacityProperty, fade);
            }
        };
        return root;
    }

    /// <summary>The smallest a spark of the Embers pattern is, in pixels, and how much bigger the biggest can be.</summary>
    internal const double EmberMinSize = 3.5, EmberSizeRange = 4.5;

    /// <summary>How far up (as a share of the screen's height, from the top) the Embers glow reaches in the middle (lower) and at the sides (higher), and how wide each side strip is as a share of the width.</summary>
    internal const double EmberMiddleTop = 0.78, EmberSideTop = 0.4, EmberSideWidth = 0.14;

    /// <summary>How many sparks the Embers pattern has on screen.</summary>
    internal const int EmberCount = 45;

    /// <summary>Below this saturation a colour counts as grey: shifting its hue would show nothing (or a colour that was not picked).</summary>
    internal const double GreySaturation = 0.12;

    /// <summary>
    /// The colour of Aurora band <paramref name="band"/>: the chosen colour with its hue shifted by up to 30 degrees
    /// either way (bands go -30, 0, +30, and again). A nearly grey colour has no hue to shift, so its bands keep the
    /// colour and differ in brightness instead.
    /// </summary>
    internal static Color AuroraBand(Color c, int band)
    {
        var step = band % 3 - 1;
        var (h, s, l) = ToHsl(c);
        return s < GreySaturation
            ? FromHsl(h, s, Math.Clamp(l + step * 0.18, 0, 1))
            : FromHsl((h + step * 30 + 360) % 360, s, l);
    }

    /// <summary>Slow colour bands drifting sideways along the top and bottom edges.</summary>
    private static Grid Aurora(AlertColor color)
    {
        var c = Color.FromRgb(color.R, color.G, color.B);
        var canvas = new Canvas { ClipToBounds = true, IsHitTestVisible = false };
        var root = new Grid { Children = { canvas } };
        root.SizeChanged += (_, _) =>
        {
            AlertAnimations.Stop(canvas);
            canvas.Children.Clear();
            var width = root.ActualWidth;
            var height = root.ActualHeight;
            if (width < 50 || height < 50)
            {
                return;
            }
            var random = new Random(3);
            var blobWidth = width * 0.4;
            var blobHeight = height * 0.62;
            for (var edge = 0; edge < 2; edge++)
            for (var i = 0; i < 6; i++)
            {
                var band = AuroraBand(c, i);
                var brush = new RadialGradientBrush(Color.FromArgb(150, band.R, band.G, band.B), Color.FromArgb(0, band.R, band.G, band.B));
                var drift = new TranslateTransform();
                var blob = new Ellipse { Width = blobWidth, Height = blobHeight, Fill = brush, RenderTransform = drift };
                Canvas.SetLeft(blob, width * i / 5 - blobWidth / 2);
                Canvas.SetTop(blob, edge == 0 ? -blobHeight / 2 : height - blobHeight / 2);
                canvas.Children.Add(blob);
                var sway = new DoubleAnimation
                {
                    From = -width * 0.08, To = width * 0.08, Duration = TimeSpan.FromSeconds(3.5 + random.NextDouble() * 3), AutoReverse = true,
                    RepeatBehavior = RepeatBehavior.Forever, EasingFunction = new SineEase { EasingMode = EasingMode.EaseInOut },
                    BeginTime = TimeSpan.FromSeconds(-random.NextDouble() * 4),
                };
                Timeline.SetDesiredFrameRate(sway, FrameRate);
                drift.BeginAnimation(TranslateTransform.XProperty, sway);
            }
        };
        return root;
    }

    /// <summary>How long one scanline pass takes, including its gap off the screen.</summary>
    public static readonly TimeSpan ScanPass = TimeSpan.FromMilliseconds(2300);

    /// <summary>The scan band's height as a share of the screen's height.</summary>
    public const double ScanBandShare = 0.25;

    /// <summary>
    /// Where the top of the scan band is <paramref name="phase"/> (0 to 1) of the way through a pass: it starts with the
    /// whole band just above the screen and ends with the whole band just below it: the top moves 1.25 times the
    /// screen's height in all.
    /// </summary>
    internal static double ScanBandTop(double phase, double height)
    {
        phase -= Math.Floor(phase);
        var band = height * ScanBandShare;
        return -band + phase * (height + band);
    }

    /// <summary>A bright band travelling down the screen, over a faint edge wash.</summary>
    private static Grid Scanline(AlertColor color)
    {
        var c = Color.FromRgb(color.R, color.G, color.B);
        var wash = Edges(color);
        wash.Opacity = 0.3;
        var canvas = new Canvas { ClipToBounds = true, IsHitTestVisible = false };
        var root = new Grid { Children = { wash, canvas } };
        root.SizeChanged += (_, _) =>
        {
            AlertAnimations.Stop(canvas);
            canvas.Children.Clear();
            var width = root.ActualWidth;
            var height = root.ActualHeight;
            if (width < 50 || height < 50)
            {
                return;
            }
            var band = height * ScanBandShare;
            var edge = GlowVisuals.Lighten(c, 0.6);
            // Clear at the top, brightest at the leading (bottom) edge, which ends in a crisp bright line.
            var brush = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(0, 1) };
            brush.GradientStops.Add(new GradientStop(Color.FromArgb(0, c.R, c.G, c.B), 0));
            brush.GradientStops.Add(new GradientStop(Color.FromArgb(200, c.R, c.G, c.B), 0.95));
            brush.GradientStops.Add(new GradientStop(edge, 0.97));
            brush.GradientStops.Add(new GradientStop(edge, 1));
            var move = new TranslateTransform();
            var scan = new Rectangle { Width = width, Height = band, Fill = brush, RenderTransform = move };
            Canvas.SetTop(scan, 0);
            canvas.Children.Add(scan);
            var run = new DoubleAnimationUsingKeyFrames { Duration = ScanPass, RepeatBehavior = RepeatBehavior.Forever };
            run.KeyFrames.Add(new LinearDoubleKeyFrame(ScanBandTop(0, height), KeyTime.FromPercent(0)));
            run.KeyFrames.Add(new LinearDoubleKeyFrame(ScanBandTop(1 - 1e-9, height), KeyTime.FromPercent(1)));
            Timeline.SetDesiredFrameRate(run, FrameRate);
            move.BeginAnimation(TranslateTransform.YProperty, run);
        };
        return root;
    }

    /// <summary>How many petals the screen patterns have: down the two sides, or over the whole screen.</summary>
    internal const int SidePetalCount = 44, ScreenPetalCount = 60;

    /// <summary>How wide each side's strip of petals starts, as a share of the screen's width.</summary>
    internal const double PetalSideShare = 0.16;

    /// <summary>
    /// Petals tumbling down, swaying as they go: down a strip at each side, leaning a little inward, or all over the
    /// screen. They start part way down, so the screen is never empty.
    /// </summary>
    private static Grid Petals(AlertColor color, bool sidesOnly)
    {
        var c = Color.FromRgb(color.R, color.G, color.B);
        var canvas = new Canvas { ClipToBounds = true, IsHitTestVisible = false };
        var root = new Grid { Children = { canvas } };
        root.SizeChanged += (_, _) =>
        {
            AlertAnimations.Stop(canvas);
            canvas.Children.Clear();
            var width = root.ActualWidth;
            var height = root.ActualHeight;
            if (width < 50 || height < 50)
            {
                return;
            }
            var random = new Random(17);
            var count = sidesOnly ? SidePetalCount : ScreenPetalCount;
            for (var i = 0; i < count; i++)
            {
                var left = i % 2 == 0;
                var x = !sidesOnly ? random.NextDouble() * width
                    : left ? random.NextDouble() * width * PetalSideShare : width * (1 - PetalSideShare * random.NextDouble());
                var lean = (left ? 1 : -1) * width * 0.04;
                var petal = GlowVisuals.Petal(c, height * (0.012 + 0.014 * random.NextDouble()));
                var spin = new RotateTransform();
                var move = new TranslateTransform();
                petal.RenderTransform = new TransformGroup { Children = { spin, move } };
                petal.Opacity = 0;
                canvas.Children.Add(petal);
                var period = TimeSpan.FromSeconds(3 + random.NextDouble() * 2.5);
                var begin = -period * random.NextDouble();
                void Animate(IAnimatable on, DependencyProperty property, Func<double, double> value)
                {
                    var animation = GlowVisuals.Sampled(period, 40, t => value(t / period), begin);
                    Timeline.SetDesiredFrameRate(animation, FrameRate);
                    on.BeginAnimation(property, animation);
                }
                Animate(move, TranslateTransform.XProperty, l => x + lean * l + Math.Sin(l * 9) * height * 0.02);
                Animate(move, TranslateTransform.YProperty, l => -height * 0.03 + height * 1.06 * l);
                Animate(spin, RotateTransform.AngleProperty, l => 540 * l);
                Animate(petal, UIElement.OpacityProperty, GlowVisuals.PetalOpacity);
            }
        };
        return root;
    }

    /// <summary>A canvas that <paramref name="fill"/> lays out once the screen's size is known (and again if it changes).</summary>
    private static Grid Sized(Action<Canvas, double, double> fill)
    {
        var canvas = new Canvas { ClipToBounds = true, IsHitTestVisible = false };
        var root = new Grid { Children = { canvas } };
        root.SizeChanged += (_, _) =>
        {
            AlertAnimations.Stop(canvas);
            canvas.Children.Clear();
            if (root.ActualWidth >= 50 && root.ActualHeight >= 50)
            {
                fill(canvas, root.ActualWidth, root.ActualHeight);
            }
        };
        return root;
    }

    /// <summary>Animates <paramref name="property"/> at the screen glow's frame rate, from <paramref name="value"/> over one period (0 to 1), starting <paramref name="offset"/> of the way in.</summary>
    private static void Loop(IAnimatable on, DependencyProperty property, double seconds, double offset, Func<double, double> value)
    {
        var period = TimeSpan.FromSeconds(seconds);
        var animation = GlowVisuals.Sampled(period, 36, t => value(t / period), -period * offset);
        Timeline.SetDesiredFrameRate(animation, FrameRate);
        on.BeginAnimation(property, animation);
    }

    /// <summary>How many fireflies there are, how many sparks each firework has, and how many fireworks take turns.</summary>
    internal const int FireflyCount = 40, FireworkSparks = 16, FireworkCount = 4;

    /// <summary>How long one firework takes. The four are spread evenly over it: under three bursts a second.</summary>
    internal const double FireworkSeconds = 1.5;

    /// <summary>Small lights wandering and glimmering in a band round the edge of the screen.</summary>
    private static Grid Fireflies(AlertColor color) => Sized((canvas, width, height) =>
    {
        var c = Color.FromRgb(color.R, color.G, color.B);
        var random = new Random(23);
        for (var i = 0; i < FireflyCount; i++)
        {
            var (x, y) = BorderBandPoint(random.NextDouble() * 2 * (width + height), height * (0.02 + 0.13 * random.NextDouble()), width, height);
            var size = height * (0.018 + 0.02 * random.NextDouble());
            var dot = GlowVisuals.SoftDot(c, size);
            var move = new TranslateTransform();
            dot.RenderTransform = move;
            canvas.Children.Add(dot);
            double a = random.NextDouble(), b = random.NextDouble(), seconds = 2.5 + random.NextDouble() * 2;
            Loop(move, TranslateTransform.XProperty, seconds, 0, p => x - size / 2 + Math.Sin(2 * Math.PI * (p + a)) * height * 0.03);
            Loop(move, TranslateTransform.YProperty, seconds, 0, p => y - size / 2 + Math.Sin(2 * Math.PI * (2 * p + b)) * height * 0.02);
            Loop(dot, UIElement.OpacityProperty, seconds, 0, p => 0.55 + 0.45 * Math.Sin(2 * Math.PI * (p + b)));
        }
    });

    /// <summary>A small firework near each corner, one after another: sparks fly out, sag a little and fade.</summary>
    private static Grid Fireworks(AlertColor color) => Sized((canvas, width, height) =>
    {
        var c = Color.FromRgb(color.R, color.G, color.B);
        Point[] centres = [new(width * 0.11, height * 0.2), new(width * 0.89, height * 0.76), new(width * 0.89, height * 0.2), new(width * 0.11, height * 0.76)];
        var size = height * 0.028;
        for (var k = 0; k < FireworkCount; k++)
        {
            var centre = centres[k];
            var offset = (double)(FireworkCount - k) / FireworkCount % 1;
            for (var i = 0; i < FireworkSparks; i++)
            {
                var angle = (double)i / FireworkSparks * 2 * Math.PI;
                var dot = GlowVisuals.SoftDot(c, size);
                var move = new TranslateTransform();
                dot.RenderTransform = move;
                dot.Opacity = 0;
                canvas.Children.Add(dot);
                double Out(double l) => height * 0.13 * (1 - (1 - l) * (1 - l));
                Loop(move, TranslateTransform.XProperty, FireworkSeconds, offset, l => centre.X - size / 2 + Math.Cos(angle) * Out(l));
                Loop(move, TranslateTransform.YProperty, FireworkSeconds, offset, l => centre.Y - size / 2 + Math.Sin(angle) * Out(l) + height * 0.05 * l * l);
                Loop(dot, UIElement.OpacityProperty, FireworkSeconds, offset, l => Math.Max(0, 1 - l / 0.75));
            }
        }
    });

    /// <summary>A cinema bar's height as a share of the screen's height.</summary>
    internal const double CinemaBarShare = 0.055;

    /// <summary>Dark bars with a coloured inner edge that slide in at the top and bottom, hold, and slide out again.</summary>
    private static Grid CinemaBars(AlertColor color) => Sized((canvas, width, height) =>
    {
        var c = Color.FromRgb(color.R, color.G, color.B);
        var tall = height * CinemaBarShare;
        var line = height * 0.008;
        foreach (var top in new[] { true, false })
        {
            var slide = new TranslateTransform();
            var group = new Canvas { RenderTransform = slide };
            var bar = new Rectangle { Width = width, Height = tall, Fill = new SolidColorBrush(Color.FromArgb(215, 0, 0, 0)) };
            var edge = new Rectangle { Width = width, Height = line, Fill = new SolidColorBrush(GlowVisuals.Lighten(c, 0.2)) };
            Canvas.SetTop(bar, top ? 0 : height - tall);
            Canvas.SetTop(edge, top ? tall : height - tall - line);
            group.Children.Add(bar);
            group.Children.Add(edge);
            canvas.Children.Add(group);
            var away = (top ? -1 : 1) * (tall + line);
            double Ease(double p) => p * p * (3 - 2 * p);
            Loop(slide, TranslateTransform.YProperty, 3, 0, p => away * (p < 0.15 ? 1 - Ease(p / 0.15) : p > 0.85 ? Ease((p - 0.85) / 0.15) : 0));
        }
    });

    /// <summary>How many stars the Sparkle edge pattern has.</summary>
    internal const int StarCount = 46;

    /// <summary>A faint edge wash with stars twinkling in the border band.</summary>
    private static Grid SparkleEdge(AlertColor color)
    {
        var c = Color.FromRgb(color.R, color.G, color.B);
        var star = GlowVisuals.Lighten(c, 0.6);
        var wash = Edges(color);
        wash.Opacity = 0.35;
        var canvas = new Canvas { ClipToBounds = true, IsHitTestVisible = false, Effect = new DropShadowEffect { Color = c, ShadowDepth = 0, BlurRadius = 8, Opacity = 1 } };
        var root = new Grid { Children = { wash, canvas } };
        root.SizeChanged += (_, _) =>
        {
            AlertAnimations.Stop(canvas);
            canvas.Children.Clear();
            var width = root.ActualWidth;
            var height = root.ActualHeight;
            if (width < 50 || height < 50)
            {
                return;
            }
            var random = new Random(11);
            var around = 2 * (width + height);
            for (var i = 0; i < StarCount; i++)
            {
                var (x, y) = BorderBandPoint(random.NextDouble() * around, 4 + random.NextDouble() * 44, width, height);
                var radius = 5 + random.NextDouble() * 8;
                var scale = new ScaleTransform(1, 1, 0, 0);
                var sparkle = new Path { Data = StarGeometry(radius), Fill = new SolidColorBrush(star), Opacity = 0, RenderTransform = scale };
                Canvas.SetLeft(sparkle, x);
                Canvas.SetTop(sparkle, y);
                canvas.Children.Add(sparkle);
                var period = TimeSpan.FromSeconds(0.9 + random.NextDouble() * 1.4);
                var begin = TimeSpan.FromSeconds(-random.NextDouble() * period.TotalSeconds);
                var twinkle = new DoubleAnimationUsingKeyFrames { Duration = period, RepeatBehavior = RepeatBehavior.Forever, BeginTime = begin };
                twinkle.KeyFrames.Add(new LinearDoubleKeyFrame(0, KeyTime.FromPercent(0)));
                twinkle.KeyFrames.Add(new LinearDoubleKeyFrame(1, KeyTime.FromPercent(0.3)));
                twinkle.KeyFrames.Add(new LinearDoubleKeyFrame(0, KeyTime.FromPercent(0.6)));
                twinkle.KeyFrames.Add(new LinearDoubleKeyFrame(0, KeyTime.FromPercent(1)));
                Timeline.SetDesiredFrameRate(twinkle, FrameRate);
                sparkle.BeginAnimation(UIElement.OpacityProperty, twinkle);
            }
        };
        return root;
    }

    /// <summary>The point <paramref name="along"/> the screen's border (clockwise from the top left), <paramref name="depth"/> in from its edge.</summary>
    internal static (double X, double Y) BorderBandPoint(double along, double depth, double width, double height)
    {
        var q = along % (2 * (width + height));
        if (q < width)
        {
            return (q, depth);
        }
        q -= width;
        if (q < height)
        {
            return (width - depth, q);
        }
        q -= height;
        return q < width ? (width - q, height - depth) : (depth, height - (q - width));
    }

    /// <summary>A four-pointed star of the given radius, centred on its own origin.</summary>
    internal static Geometry StarGeometry(double radius)
    {
        var figure = new PathFigure { IsClosed = true, IsFilled = true };
        for (var i = 0; i < 8; i++)
        {
            var angle = i * Math.PI / 4 - Math.PI / 2;
            var r = i % 2 == 0 ? radius : radius * 0.22;
            var point = new Point(Math.Cos(angle) * r, Math.Sin(angle) * r);
            if (i == 0)
            {
                figure.StartPoint = point;
            }
            else
            {
                figure.Segments.Add(new LineSegment(point, true));
            }
        }
        var geometry = new PathGeometry();
        geometry.Figures.Add(figure);
        geometry.Freeze();
        return geometry;
    }

    internal static (double H, double S, double L) ToHsl(Color c)
    {
        double r = c.R / 255.0, g = c.G / 255.0, b = c.B / 255.0;
        var max = Math.Max(r, Math.Max(g, b));
        var min = Math.Min(r, Math.Min(g, b));
        var l = (max + min) / 2;
        if (max == min)
        {
            return (0, 0, l);
        }
        var d = max - min;
        var s = l > 0.5 ? d / (2 - max - min) : d / (max + min);
        var h = max == r ? (g - b) / d + (g < b ? 6 : 0) : max == g ? (b - r) / d + 2 : (r - g) / d + 4;
        return (h * 60, s, l);
    }

    internal static Color FromHsl(double h, double s, double l)
    {
        double Channel(double p, double q, double t)
        {
            t = (t % 1 + 1) % 1;
            return t < 1.0 / 6 ? p + (q - p) * 6 * t : t < 0.5 ? q : t < 2.0 / 3 ? p + (q - p) * (2.0 / 3 - t) * 6 : p;
        }
        if (s <= 0)
        {
            var grey = (byte)Math.Round(l * 255);
            return Color.FromRgb(grey, grey, grey);
        }
        var q = l < 0.5 ? l * (1 + s) : l + s - l * s;
        var p = 2 * l - q;
        var hue = h / 360;
        return Color.FromRgb((byte)Math.Round(Channel(p, q, hue + 1.0 / 3) * 255), (byte)Math.Round(Channel(p, q, hue) * 255), (byte)Math.Round(Channel(p, q, hue - 1.0 / 3) * 255));
    }

    /// <summary>How long one breath of a pulse takes.</summary>
    public static readonly TimeSpan PulsePeriod = TimeSpan.FromMilliseconds(800);

    /// <summary>How long one heartbeat (two beats and the rest) takes.</summary>
    public static readonly TimeSpan HeartbeatPeriod = TimeSpan.FromMilliseconds(1300);

    /// <summary>The speed a look asks for, as a multiple of normal: 1 when unset, otherwise kept between a quarter and 3 times.</summary>
    internal static double MotionSpeed(double speed) => speed > 0 ? Math.Clamp(speed, 0.25, 3) : 1;

    /// <summary>How long one swell (a slow rise and a fast drop) takes at normal speed.</summary>
    public static readonly TimeSpan SwellPeriod = TimeSpan.FromMilliseconds(1600);

    /// <summary>Where in a swell the rise ends and the drop starts, as a share of the period.</summary>
    internal const double SwellPeak = 0.85;

    /// <summary>The share of full strength a swell starts from and drops back to.</summary>
    internal const double SwellLow = 0.15;

    /// <summary>The swell's strength (0-1) <paramref name="phase"/> of the way through a period: it rises along a curve to the peak, then falls straight back to the low.</summary>
    internal static double SwellLevel(double phase)
    {
        phase = phase - Math.Floor(phase);
        if (phase <= SwellPeak)
        {
            var p = phase / SwellPeak;
            return SwellLow + (1 - SwellLow) * p * p;
        }
        return 1 - (1 - SwellLow) * (phase - SwellPeak) / (1 - SwellPeak);
    }

    private static readonly (double At, double Level)[] SwellPoints =
        [.. Enumerable.Range(0, 9).Select(i => (i / 10.0, SwellLevel(i / 10.0))), (SwellPeak, 1), (0.97, SwellLevel(0.97))];

    /// <summary>How often the wander's strength is set (at normal speed).</summary>
    public static readonly TimeSpan WanderStep = TimeSpan.FromMilliseconds(100);

    /// <summary>Two random phases for one wander, so each glow drifts differently.</summary>
    internal static (double A, double B) WanderPhases(Random random) => (random.NextDouble() * 2 * Math.PI, random.NextDouble() * 2 * Math.PI);

    /// <summary>The wander's strength (0.1-1) <paramref name="seconds"/> into it: a slow drift with a faster ripple on top.</summary>
    internal static double WanderLevel(double seconds, (double A, double B) phases) =>
        Math.Clamp(0.55 + 0.35 * Math.Sin(seconds * 1.3 + phases.A) + 0.1 * Math.Sin(seconds * 3.7 + phases.B), 0.1, 1);

    /// <summary>The share of full strength Ramp up starts from and Ramp down ends at.</summary>
    public const double RampLow = 0.15;

    /// <summary>The share of full strength a pulse dips to.</summary>
    public const double PulseLow = 0.25;

    /// <summary>The fade-out at the end of a held glow that reached its limit.</summary>
    public static readonly TimeSpan HoldFadeOut = TimeSpan.FromMilliseconds(500);

    /// <summary>
    /// In almost at once, then out by the end of <paramref name="length"/>. Pulsing: breathing between the peak and a low
    /// level, the peaks falling away over the length. Held: at the peak (or breathing, if pulsing) until the last moment.
    /// </summary>
    public static DoubleAnimationUsingKeyFrames Animation(double intensity, TimeSpan length, ScreenGlowLook look = default, Random? random = null)
    {
        var speed = MotionSpeed(look.Speed);
        var fadeIn = TimeSpan.FromTicks(Math.Min(FadeIn.Ticks, length.Ticks / 4));
        var animation = new DoubleAnimationUsingKeyFrames { Duration = length };
        void At(TimeSpan time, double value) => animation.KeyFrames.Add(new LinearDoubleKeyFrame(value, KeyTime.FromTimeSpan(time)));
        Timeline.SetDesiredFrameRate(animation, FrameRate);

        // How strong the peaks are at a moment: all the way, or falling away to nothing by the end.
        // Without a fade it stays at strength to the very end, then is gone at once.
        var noFade = look.NoFade || look.FadeMilliseconds is 0;
        var holdUntil = noFade ? length
            : look.FadeMilliseconds is { } fadeMs
                ? length - TimeSpan.FromTicks(Math.Min(TimeSpan.FromMilliseconds(fadeMs).Ticks, length.Ticks * 3 / 4))
            : look.Hold ? TimeSpan.FromTicks(Math.Max(length.Ticks - HoldFadeOut.Ticks, length.Ticks / 2)) : length * 0.3;
        double Envelope(TimeSpan t) => t <= holdUntil ? 1 : Math.Max(0, 1 - (t - holdUntil).TotalSeconds / (length - holdUntil).TotalSeconds);
        void End(double lastValue)
        {
            if (noFade)
            {
                At(length - TimeSpan.FromTicks(1), lastValue);
            }
            At(length, 0);
        }

        At(TimeSpan.Zero, 0);
        if (look.Motion == ScreenGlowMotion.Ramp)
        {
            At(fadeIn, intensity * RampLow);
            if (look.RampMilliseconds is { } rampMs && fadeIn + TimeSpan.FromMilliseconds(rampMs) is var rampEnd && rampEnd < holdUntil)
            {
                At(rampEnd, intensity); // up to full in the time chosen, then held
            }
            At(holdUntil, intensity);
            End(intensity);
            return animation;
        }
        if (look.Motion == ScreenGlowMotion.RampDown)
        {
            At(fadeIn, intensity);
            var low = intensity * RampLow;
            if (look.RampMilliseconds is { } rampMs && fadeIn + TimeSpan.FromMilliseconds(rampMs) is var rampEnd && rampEnd < holdUntil)
            {
                At(rampEnd, low); // down to faint in the time chosen, then held there
            }
            At(holdUntil, low);
            End(low);
            return animation;
        }
        // The repeating motions: a period and its (offset in the period, share of the peak) points.
        (TimeSpan Period, (double At, double Level)[] Points)? repeating = look.Motion switch
        {
            ScreenGlowMotion.Heartbeat => (HeartbeatPeriod / speed, [(0, 0.12), (0.1, 1), (0.22, 0.3), (0.32, 0.8), (0.45, 0.12)]),
            ScreenGlowMotion.Swell => (SwellPeriod / speed, SwellPoints),
            _ => null,
        };
        if (repeating is var (period, points))
        {
            for (var start = TimeSpan.Zero; start < length; start += period)
            {
                foreach (var (offset, level) in points)
                {
                    var t = start + period * offset;
                    if (t > TimeSpan.Zero && t < length)
                    {
                        At(t, intensity * level * Envelope(t));
                    }
                }
            }
            End(intensity * points[^1].Level);
            return animation;
        }
        if (look.Motion == ScreenGlowMotion.Wander)
        {
            // Sampled every WanderStep (of motion time, so a faster wander is sampled as often as a slower one).
            var phases = WanderPhases(random ?? Random.Shared);
            var step = WanderStep / speed;
            for (var t = step; t < length; t += step)
            {
                At(t, intensity * WanderLevel(t.TotalSeconds * speed, phases) * Envelope(t));
            }
            End(intensity * WanderLevel(length.TotalSeconds * speed, phases));
            return animation;
        }
        if (look.Motion != ScreenGlowMotion.Pulse)
        {
            At(fadeIn, intensity);
            At(holdUntil, intensity);
            End(intensity);
            return animation;
        }
        // Peaks at the start of each period, lows halfway; both follow the envelope.
        var pulsePeriod = PulsePeriod / speed;
        var half = pulsePeriod / 2;
        for (var t = fadeIn; t < length; t += pulsePeriod)
        {
            At(t, intensity * Envelope(t));
            var low = t + half;
            if (low < length)
            {
                At(low, intensity * PulseLow * Envelope(low));
            }
        }
        End(intensity * PulseLow);
        return animation;
    }
}
