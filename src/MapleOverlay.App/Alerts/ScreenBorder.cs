using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Shapes;
using MapleOverlay.Core.Alerts;

namespace MapleOverlay.App.Alerts;

/// <summary>The screen border flash: colour coming in from all four edges, like the game's own skip effect.</summary>
internal static partial class ScreenBorder
{
    /// <summary>How far the colour reaches in, as a share of the screen's height (top and bottom) or width (sides).</summary>
    public const double TopShare = 0.18;
    public const double SideShare = 0.13;

    /// <summary>
    /// A game-sized transparent window is redrawn on the CPU every frame, and what it costs follows the frame rate
    /// (measured with a moving screen glow: about 20% of a core at 60, 10% at 30, 6% at 20, 5% at 15), not the layers or the
    /// window's size. 20 a second still looks smooth.
    /// </summary>
    public const int FrameRate = 20;

    public static readonly TimeSpan FadeIn = TimeSpan.FromMilliseconds(60);

    /// <summary>Whether nothing in <paramref name="pattern"/> moves (its motion is only its strength), so it is one picture for as long as it is up.</summary>
    public static bool IsStill(ScreenGlowPattern pattern) => pattern is not (
        ScreenGlowPattern.BladeCuts or ScreenGlowPattern.Constellation or ScreenGlowPattern.ConstellationDrift
        or ScreenGlowPattern.Bloom or ScreenGlowPattern.Sandstorm or ScreenGlowPattern.PetalGust
        or ScreenGlowPattern.Mist or ScreenGlowPattern.BladeFlurry or ScreenGlowPattern.SpeedLines or
        ScreenGlowPattern.CornerBlooms or
        ScreenGlowPattern.BlossomBranch or ScreenGlowPattern.ThornBriar or ScreenGlowPattern.BambooGrove or ScreenGlowPattern.GildedDeco or
        ScreenGlowPattern.ChaosClaws or ScreenGlowPattern.ChaosBurst or ScreenGlowPattern.DiamondDust or ScreenGlowPattern.RavenFlock or
        ScreenGlowPattern.TalismanBurst or ScreenGlowPattern.TalismanBurn or
        ScreenGlowPattern.CollapsingStar or ScreenGlowPattern.SpellCircle or ScreenGlowPattern.LastSecond or
        ScreenGlowPattern.Rain or ScreenGlowPattern.Embers
        or ScreenGlowPattern.Aurora or ScreenGlowPattern.SparkleEdge or ScreenGlowPattern.Scanline
        or ScreenGlowPattern.PetalFall
        or ScreenGlowPattern.Fireflies or ScreenGlowPattern.Fireworks or ScreenGlowPattern.CinemaBars);

    /// <summary>The look at full strength, without its fade.</summary>
    public static Grid Build(AlertColor color, ScreenGlowPattern pattern = ScreenGlowPattern.Edges, int? barPercent = null, bool repeat = false, double speed = 1, int corners = (int)ScreenCorners.All, int? sizePercent = null, int sides = (int)ScreenSides.All, ScreenGlowArea area = ScreenGlowArea.Own)
    {
        _pace = speed is > 0 and <= 4 ? speed : 1;
        var root = Picture(color, pattern, barPercent, repeat, corners, (sizePercent ?? ScreenGlowLimits.DefaultSizePercent) / 100.0, sides, ScreenGlowLimits.AreaOf(pattern, area) == ScreenGlowArea.Edges);
        _pace = 1;
        return root;
    }

    /// <summary>How fast the look being built moves; its animations are made on the UI thread, at once or when it gets its size.</summary>
    private static double _pace = 1;

    private static void Timed(Timeline animation)
    {
        Timeline.SetDesiredFrameRate(animation, FrameRate);
        animation.SpeedRatio = _pace;
    }

    private static Grid Picture(AlertColor color, ScreenGlowPattern pattern, int? barPercent, bool repeat, int corners, double size, int sides, bool edges) => pattern switch
    {
        ScreenGlowPattern.Vignette => Vignette(color, size),
        ScreenGlowPattern.SolidFrame or ScreenGlowPattern.NeonFrame or ScreenGlowPattern.CornerMarks =>
            new Grid { Children = { new PlainFrame(color, pattern, size, sides, corners) } },
        ScreenGlowPattern.WholeScreen => WholeScreen(color),
        ScreenGlowPattern.Rain => Rain(color, edges),
        ScreenGlowPattern.Embers => Embers(color, edges),
        ScreenGlowPattern.Aurora => Aurora(color),
        ScreenGlowPattern.SparkleEdge => SparkleEdge(color, edges),
        ScreenGlowPattern.Scanline => Scanline(color),
        ScreenGlowPattern.PetalFall => Petals(color, edges),
        ScreenGlowPattern.Fireflies => Fireflies(color, edges),
        ScreenGlowPattern.Fireworks => Fireworks(color, edges),
        ScreenGlowPattern.CinemaBars => CinemaBars(color, (barPercent ?? ScreenGlowLimits.DefaultBarPercent) / 100.0, repeat),
        ScreenGlowPattern.CornerBlooms => CornerBlooms(color, repeat, corners),
        ScreenGlowPattern.BladeCuts or ScreenGlowPattern.Constellation or ScreenGlowPattern.ConstellationDrift or ScreenGlowPattern.Bloom
            or ScreenGlowPattern.Sandstorm or ScreenGlowPattern.PetalGust or ScreenGlowPattern.Mist or ScreenGlowPattern.BladeFlurry or ScreenGlowPattern.SpeedLines
            or ScreenGlowPattern.BlossomBranch or ScreenGlowPattern.ThornBriar or ScreenGlowPattern.BambooGrove or ScreenGlowPattern.GildedDeco
            or ScreenGlowPattern.ChaosClaws or ScreenGlowPattern.ChaosBurst or ScreenGlowPattern.DiamondDust or ScreenGlowPattern.RavenFlock
            or ScreenGlowPattern.TalismanBurst or ScreenGlowPattern.TalismanBurn
            or ScreenGlowPattern.CollapsingStar or ScreenGlowPattern.SpellCircle or ScreenGlowPattern.LastSecond => new Grid { Children = { Sketches.Screen(color, pattern, repeat, _pace, corners, edges) } },
        _ => Edges(color, size, sides),
    };

    /// <summary>How solid the whole-screen tint is at full strength: the game has to stay readable through it.</summary>
    internal const double WholeScreenShare = 0.45;

    /// <summary>One flat tint over everything.</summary>
    private static Grid WholeScreen(AlertColor color) => new()
    {
        Background = new SolidColorBrush(Color.FromArgb((byte)Math.Round(255 * WholeScreenShare), color.R, color.G, color.B)),
    };

    /// <summary>Washes in from the picked edges; they overlap, so the corners are strongest.</summary>
    private static Grid Edges(AlertColor color, double size = 1, int sides = (int)ScreenSides.All)
    {
        var full = Color.FromRgb(color.R, color.G, color.B);
        var (tall, wide) = (TopShare * size, SideShare * size);
        var root = new Grid();
        root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(tall, GridUnitType.Star) });
        root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1 - 2 * tall, GridUnitType.Star) });
        root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(tall, GridUnitType.Star) });
        root.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(wide, GridUnitType.Star) });
        root.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1 - 2 * wide, GridUnitType.Star) });
        root.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(wide, GridUnitType.Star) });
        Add(ScreenSides.Top, row: 0, column: 0, rows: 1, columns: 3, from: new Point(0, 0), to: new Point(0, 1));
        Add(ScreenSides.Bottom, row: 2, column: 0, rows: 1, columns: 3, from: new Point(0, 1), to: new Point(0, 0));
        Add(ScreenSides.Left, row: 0, column: 0, rows: 3, columns: 1, from: new Point(0, 0), to: new Point(1, 0));
        Add(ScreenSides.Right, row: 0, column: 2, rows: 3, columns: 1, from: new Point(1, 0), to: new Point(0, 0));
        return root;

        void Add(ScreenSides side, int row, int column, int rows, int columns, Point from, Point to)
        {
            if ((sides & (int)side) == 0)
            {
                return;
            }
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

    /// <summary>A soft wash all round, the middle clear; a bigger size reaches further in.</summary>
    private static Grid Vignette(AlertColor color, double size)
    {
        var inner = Math.Max(0, 1 - 0.55 * size);
        var brush = new RadialGradientBrush { Center = new Point(0.5, 0.5), GradientOrigin = new Point(0.5, 0.5), RadiusX = 0.75, RadiusY = 0.78 };
        brush.GradientStops.Add(new GradientStop(Color.FromArgb(0, color.R, color.G, color.B), inner));
        brush.GradientStops.Add(new GradientStop(Color.FromArgb(90, color.R, color.G, color.B), inner + (1 - inner) * (0.3 / 0.55)));
        brush.GradientStops.Add(new GradientStop(Color.FromRgb(color.R, color.G, color.B), 1));
        return new Grid { Children = { new Rectangle { Fill = brush } } };
    }

    /// <summary>
    /// Streaks of colour falling over the whole screen. The streaks are laid out once the size is known and each falls on its own animation, starting part way
    /// down so the screen is never empty.
    /// </summary>
    private static Grid Rain(AlertColor color, bool edges) => Sized((canvas, width, height) =>
    {
        foreach (var (left, length, seconds, offset) in RainStreaks(width, height, edges))
        {
            var brush = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(0, 1) };
            brush.GradientStops.Add(new GradientStop(Color.FromArgb(0, color.R, color.G, color.B), 0));
            brush.GradientStops.Add(new GradientStop(Color.FromRgb(color.R, color.G, color.B), 1));
            var fall = new TranslateTransform();
            var streak = new Rectangle { Width = 2, Height = length, Fill = brush, Opacity = 0.6, RenderTransform = fall };
            Canvas.SetLeft(streak, left);
            Canvas.SetTop(streak, 0);
            canvas.Children.Add(streak);
            var drop = new DoubleAnimation
            {
                From = -length, To = height, Duration = TimeSpan.FromSeconds(seconds), RepeatBehavior = RepeatBehavior.Forever,
                BeginTime = TimeSpan.FromSeconds(-offset * seconds),
            };
            Timed(drop);
            fall.BeginAnimation(TranslateTransform.YProperty, drop);
        }
    });

    /// <summary>How many streaks Rain has over the whole screen, and along its two sides.</summary>
    internal const int RainCount = 70, RainEdgeCount = 36;

    /// <summary>How far in from the left and right side things fall or rise with "Edges", as a share of the width.</summary>
    internal const double StripShare = 0.14;

    /// <summary>Where across the screen <paramref name="share"/> (0 to 1) is: anywhere, or only in the strips along the two sides, more of it towards the very edge.</summary>
    internal static double Across(double share, double width, bool edges)
    {
        if (!edges)
        {
            return share * width;
        }
        var right = share >= 0.5;
        var depth = Math.Pow(right ? share * 2 - 1 : share * 2, 1.3) * StripShare * width;
        return right ? width - depth : depth;
    }

    /// <summary>The streaks of Rain: where across, how long, how many seconds one fall takes and how much of it is behind it at the start (0 to 1).</summary>
    internal static IEnumerable<(double Left, double Length, double Seconds, double Offset)> RainStreaks(double width, double height, bool edges)
    {
        var random = new Random(7);
        for (var i = 0; i < (edges ? RainEdgeCount : RainCount); i++)
        {
            var left = Across(random.NextDouble(), width, edges);
            var length = height * (0.06 + random.NextDouble() * 0.1);
            var seconds = 1.1 + random.NextDouble() * 1.5;
            yield return (left, length, seconds, random.NextDouble());
        }
    }

    /// <summary>Sparks drifting up the screen.</summary>
    private static Grid Embers(AlertColor color, bool edges)
    {
        var c = Color.FromRgb(color.R, color.G, color.B);
        var spark = GlowVisuals.Lighten(c, 0.5);
        var canvas = new Canvas { ClipToBounds = true, IsHitTestVisible = false, Effect = new DropShadowEffect { Color = c, ShadowDepth = 0, BlurRadius = 8, Opacity = 1 } };
        var root = new Grid { Children = { canvas } };
        var pace = _pace;
        root.SizeChanged += (_, _) =>
        {
            _pace = pace;
            AlertAnimations.Stop(canvas);
            canvas.Children.Clear();
            var width = root.ActualWidth;
            var height = root.ActualHeight;
            if (width < 50 || height < 50)
            {
                return;
            }
            foreach (var (size, seconds, left, offset) in EmberSparks(width, edges))
            {
                var rise = new TranslateTransform();
                var ember = new Ellipse { Width = size, Height = size, Fill = new SolidColorBrush(spark), RenderTransform = rise, Opacity = 0 };
                Canvas.SetLeft(ember, left);
                Canvas.SetTop(ember, height);
                canvas.Children.Add(ember);
                var begin = TimeSpan.FromSeconds(-offset * seconds);
                var up = new DoubleAnimation { From = 0, To = -height * 0.85, Duration = TimeSpan.FromSeconds(seconds), RepeatBehavior = RepeatBehavior.Forever, BeginTime = begin };
                Timed(up);
                rise.BeginAnimation(TranslateTransform.YProperty, up);
                var fade = new DoubleAnimationUsingKeyFrames { Duration = TimeSpan.FromSeconds(seconds), RepeatBehavior = RepeatBehavior.Forever, BeginTime = begin };
                fade.KeyFrames.Add(new LinearDoubleKeyFrame(0, KeyTime.FromPercent(0)));
                fade.KeyFrames.Add(new LinearDoubleKeyFrame(0.9, KeyTime.FromPercent(0.08)));
                fade.KeyFrames.Add(new LinearDoubleKeyFrame(0, KeyTime.FromPercent(1)));
                Timed(fade);
                ember.BeginAnimation(UIElement.OpacityProperty, fade);
            }
        };
        return root;
    }

    /// <summary>The sparks of Embers: how big, how many seconds one rise takes, where across and how much of the rise is behind it at the start (0 to 1).</summary>
    internal static IEnumerable<(double Size, double Seconds, double Left, double Offset)> EmberSparks(double width, bool edges)
    {
        var random = new Random(5);
        for (var i = 0; i < (edges ? EmberEdgeCount : EmberCount); i++)
        {
            var size = EmberMinSize + random.NextDouble() * EmberSizeRange;
            var seconds = 3.2 + random.NextDouble() * 3.2;
            var left = Across(random.NextDouble(), width, edges);
            yield return (size, seconds, left, random.NextDouble());
        }
    }

    /// <summary>The smallest a spark of the Embers pattern is, in pixels, and how much bigger the biggest can be.</summary>
    internal const double EmberMinSize = 3.5, EmberSizeRange = 4.5;

    /// <summary>How many sparks the Embers pattern has on screen.</summary>
    internal const int EmberCount = 45;

    /// <summary>The same along the two sides only.</summary>
    internal const int EmberEdgeCount = 28;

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
        var pace = _pace;
        root.SizeChanged += (_, _) =>
        {
            _pace = pace;
            AlertAnimations.Stop(canvas);
            canvas.Children.Clear();
            var width = root.ActualWidth;
            var height = root.ActualHeight;
            if (width < 50 || height < 50)
            {
                return;
            }
            foreach (var (index, left, top, blobWidth, blobHeight, seconds, ahead) in AuroraBlobs(width, height))
            {
                var band = AuroraBand(c, index);
                var brush = new RadialGradientBrush(Color.FromArgb(150, band.R, band.G, band.B), Color.FromArgb(0, band.R, band.G, band.B));
                var drift = new TranslateTransform();
                var blob = new Ellipse { Width = blobWidth, Height = blobHeight, Fill = brush, RenderTransform = drift };
                Canvas.SetLeft(blob, left);
                Canvas.SetTop(blob, top);
                canvas.Children.Add(blob);
                var sway = new DoubleAnimation
                {
                    From = -width * 0.08, To = width * 0.08, Duration = TimeSpan.FromSeconds(seconds), AutoReverse = true,
                    RepeatBehavior = RepeatBehavior.Forever, EasingFunction = new SineEase { EasingMode = EasingMode.EaseInOut },
                    BeginTime = TimeSpan.FromSeconds(-ahead),
                };
                Timed(sway);
                drift.BeginAnimation(TranslateTransform.XProperty, sway);
            }
        };
        return root;
    }

    /// <summary>
    /// The blobs of Aurora, six along the top then six along the bottom: which band, where and how big, how many seconds one
    /// sway across takes and how many seconds of it are behind it at the start.
    /// </summary>
    private static IEnumerable<(int Band, double Left, double Top, double Width, double Height, double Seconds, double Ahead)> AuroraBlobs(double width, double height)
    {
        var random = new Random(3);
        var blobWidth = width * 0.4;
        var blobHeight = height * 0.62;
        for (var edge = 0; edge < 2; edge++)
        for (var i = 0; i < 6; i++)
        {
            var seconds = 3.5 + random.NextDouble() * 3;
            var ahead = random.NextDouble() * 4;
            yield return (i, width * i / 5 - blobWidth / 2, edge == 0 ? -blobHeight / 2 : height - blobHeight / 2, blobWidth, blobHeight, seconds, ahead);
        }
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

    /// <summary>A bright band travelling down the screen.</summary>
    private static Grid Scanline(AlertColor color)
    {
        var c = Color.FromRgb(color.R, color.G, color.B);
        var canvas = new Canvas { ClipToBounds = true, IsHitTestVisible = false };
        var root = new Grid { Children = { canvas } };
        var pace = _pace;
        root.SizeChanged += (_, _) =>
        {
            _pace = pace;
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
            Timed(run);
            move.BeginAnimation(TranslateTransform.YProperty, run);
        };
        return root;
    }

    /// <summary>How many petals the petal drift has.</summary>
    internal const int ScreenPetalCount = 60;

    /// <summary>The same along the two sides only.</summary>
    internal const int EdgePetalCount = 34;

    /// <summary>
    /// Petals tumbling down over the whole screen, swaying as they go. They start part way down, so the screen is never empty.
    /// </summary>
    private static Grid Petals(AlertColor color, bool edges)
    {
        var c = Color.FromRgb(color.R, color.G, color.B);
        var canvas = new Canvas { ClipToBounds = true, IsHitTestVisible = false };
        var root = new Grid { Children = { canvas } };
        var pace = _pace;
        root.SizeChanged += (_, _) =>
        {
            _pace = pace;
            AlertAnimations.Stop(canvas);
            canvas.Children.Clear();
            var width = root.ActualWidth;
            var height = root.ActualHeight;
            if (width < 50 || height < 50)
            {
                return;
            }
            foreach (var (x, lean, size, seconds, offset) in DriftingPetals(width, height, edges))
            {
                var petal = GlowVisuals.Petal(c, size);
                var spin = new RotateTransform();
                var move = new TranslateTransform();
                petal.RenderTransform = new TransformGroup { Children = { spin, move } };
                petal.Opacity = 0;
                canvas.Children.Add(petal);
                var period = TimeSpan.FromSeconds(seconds);
                var begin = -period * offset;
                void Animate(IAnimatable on, DependencyProperty property, Func<double, double> value)
                {
                    var animation = GlowVisuals.Sampled(period, 40, t => value(t / period), begin);
                    Timed(animation);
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

    /// <summary>
    /// The petals of PetalFall: where across it starts, how far it leans on the way, how big, how many seconds one fall takes and how much of it is behind
    /// it at the start (0 to 1).
    /// </summary>
    internal static IEnumerable<(double X, double Lean, double Size, double Seconds, double Offset)> DriftingPetals(double width, double height, bool edges)
    {
        var random = new Random(17);
        for (var i = 0; i < (edges ? EdgePetalCount : ScreenPetalCount); i++)
        {
            var left = i % 2 == 0;
            var x = Across(random.NextDouble(), width, edges);
            // Along the sides they lean less, and never out of the screen.
            var lean = edges ? (x < width / 2 ? 1 : -1) * width * 0.02 : (left ? 1 : -1) * width * 0.04;
            var size = height * (0.012 + 0.014 * random.NextDouble());
            var seconds = 3 + random.NextDouble() * 2.5;
            yield return (x, lean, size, seconds, random.NextDouble());
        }
    }

    /// <summary>A canvas that <paramref name="fill"/> lays out once the screen's size is known (and again if it changes).</summary>
    private static Grid Sized(Action<Canvas, double, double> fill)
    {
        var canvas = new Canvas { ClipToBounds = true, IsHitTestVisible = false };
        var root = new Grid { Children = { canvas } };
        var pace = _pace;
        root.SizeChanged += (_, _) =>
        {
            _pace = pace;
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
        Timed(animation);
        on.BeginAnimation(property, animation);
    }

    /// <summary>Moves a value from <paramref name="from"/> to <paramref name="to"/> once, and leaves it there.</summary>
    private static void Once(IAnimatable on, DependencyProperty property, double from, double to, TimeSpan wait, TimeSpan length)
    {
        var animation = new DoubleAnimation(from, to, length) { BeginTime = wait, EasingFunction = new SineEase { EasingMode = EasingMode.EaseInOut } };
        Timed(animation);
        on.BeginAnimation(property, animation);
    }

    /// <summary>How many fireflies there are, how many sparks each firework has, and how many fireworks take turns.</summary>
    internal const int FireflyCount = 40, FireworkSparks = 16, FireworkCount = 8;

    /// <summary>How many fireflies and stars there are spread over the whole screen: more than round its edge, as there is more to fill.</summary>
    internal const int FireflyScreenCount = 56, StarScreenCount = 72;

    /// <summary>
    /// Place number <paramref name="i"/> of things spread over the whole screen, moved a little by two random numbers (0 to 1): evenly, where random
    /// places alone would leave bunches and holes.
    /// </summary>
    internal static (double X, double Y) Spread(int i, double a, double b, double width, double height)
    {
        static double Share(double at) => 0.02 + 0.96 * (at - Math.Floor(at));
        return (width * Share(0.5 + i * 0.7548776662 + (a - 0.5) * 0.07), height * Share(0.5 + i * 0.5698402910 + (b - 0.5) * 0.12));
    }

    /// <summary>The middles of the fireworks as shares of the screen, in an order that jumps about: all over it, or near its edges.</summary>
    internal static Point[] FireworkCentres(bool edges) => edges
        ? [new(0.08, 0.26), new(0.92, 0.72), new(0.7, 0.1), new(0.3, 0.9), new(0.92, 0.24), new(0.08, 0.7), new(0.7, 0.9), new(0.3, 0.1)]
        : [new(0.14, 0.22), new(0.7, 0.68), new(0.86, 0.2), new(0.3, 0.72), new(0.55, 0.18), new(0.1, 0.6), new(0.9, 0.55), new(0.4, 0.4)];

    /// <summary>How long until a firework bursts again. They take turns evenly over it: under three bursts a second.</summary>
    internal const double FireworkSeconds = 3.2;

    /// <summary>The share of <see cref="FireworkSeconds"/> one burst is in view.</summary>
    private const double FireworkBurstShare = 0.4;

    /// <summary>Small lights wandering and glimmering in a band round the edge of the screen.</summary>
    private static Grid Fireflies(AlertColor color, bool edges) => Sized((canvas, width, height) =>
    {
        var c = Color.FromRgb(color.R, color.G, color.B);
        foreach (var (x, y, size, a, b, seconds) in FireflyDots(width, height, edges))
        {
            var dot = GlowVisuals.SoftDot(c, size);
            var move = new TranslateTransform();
            dot.RenderTransform = move;
            canvas.Children.Add(dot);
            Loop(move, TranslateTransform.XProperty, seconds, 0, p => x - size / 2 + Math.Sin(2 * Math.PI * (p + a)) * height * 0.03);
            Loop(move, TranslateTransform.YProperty, seconds, 0, p => y - size / 2 + Math.Sin(2 * Math.PI * (2 * p + b)) * height * 0.02);
            Loop(dot, UIElement.OpacityProperty, seconds, 0, p => 0.55 + 0.45 * Math.Sin(2 * Math.PI * (p + b)));
        }
    });

    /// <summary>The lights of Fireflies: the middle of each one's path, its size, where in its two waves it starts (0 to 1) and how many seconds one round takes.</summary>
    internal static IEnumerable<(double X, double Y, double Size, double A, double B, double Seconds)> FireflyDots(double width, double height, bool edges)
    {
        var random = new Random(23);
        for (var i = 0; i < (edges ? FireflyCount : FireflyScreenCount); i++)
        {
            var (along, depth) = (random.NextDouble(), random.NextDouble());
            var (x, y) = edges ? BorderBandPoint(along * 2 * (width + height), height * (0.02 + 0.13 * depth), width, height) : Spread(i, along, depth, width, height);
            var size = height * (0.018 + 0.02 * random.NextDouble());
            double a = random.NextDouble(), b = random.NextDouble(), seconds = 2.5 + random.NextDouble() * 2;
            yield return (x, y, size, a, b, seconds);
        }
    }

    /// <summary>How many blossoms open in each corner, and how long one opening and fading takes.</summary>
    internal const int BloomsPerCorner = 6;

    private const double BloomSeconds = 3.4;

    /// <summary>The share of <see cref="BloomSeconds"/> in which a blossom opens.</summary>
    private const double BloomOpening = 0.35;

    /// <summary>One blossom: where its middle is, whether it is the lighter of the two, and when it starts to open (share of <see cref="BloomSeconds"/>).</summary>
    internal readonly record struct Bloom(Point At, double Radius, bool Light, double Delay);

    /// <summary>The blossoms of the picked <paramref name="corners"/> on a screen of this size, those further back first.</summary>
    internal static IEnumerable<Bloom> Blooms(double width, double height, int corners)
    {
        var random = new Random(2);
        // Where each sits, in from its corner, and its size: all as shares of the height. The big one is in the corner itself.
        (double In, double Down, double Radius)[] spots =
            [(0.03, 0.03, 0.09), (0.14, 0.04, 0.055), (0.04, 0.15, 0.06), (0.25, 0.03, 0.035), (0.03, 0.27, 0.035), (0.13, 0.13, 0.04)];
        var all = new[] { (false, false), (true, false), (true, true), (false, true) };
        foreach (var (right, bottom) in all.Where((_, i) => (corners & (1 << i)) != 0))
        {
            for (var i = 0; i < BloomsPerCorner; i++)
            {
                var (inward, down, share) = spots[i];
                var at = new Point(right ? width - inward * height : inward * height, bottom ? height - down * height : down * height);
                yield return new Bloom(at, height * share, i % 2 == 1, i * 0.08 + random.NextDouble() * 0.05);
            }
        }
    }

    /// <summary>How far a repeating blossom is open, <paramref name="p"/> (0 to 1) of the way through.</summary>
    private static double BloomOpen(double p, double delay)
    {
        var t = Math.Clamp((p - delay) / BloomOpening, 0, 1);
        return t * t * (3 - 2 * t);
    }

    /// <summary>How strong a repeating blossom is then: they all fade at the end.</summary>
    private static double BloomStrength(double p) => p < 0.88 ? 1 : Math.Max(0, 1 - (p - 0.88) / 0.12);

    /// <summary>Blossoms in the four corners: each opens with a turn, one after another, and stays; or, repeating, they all fade and start over.</summary>
    private static Grid CornerBlooms(AlertColor color, bool repeat, int corners) => Sized((canvas, width, height) =>
    {
        var c = Color.FromRgb(color.R, color.G, color.B);
        var brushes = new[] { Blossom(c), Blossom(GlowVisuals.Lighten(c, 0.45)) };
        foreach (var (at, radius, light, delay) in Blooms(width, height, corners))
        {
            var flower = new System.Windows.Shapes.Path { Data = new EllipseGeometry(new Point(0, 0), radius, radius), Fill = brushes[light ? 1 : 0] };
            var grow = new ScaleTransform(0, 0);
            var turn = new RotateTransform();
            flower.RenderTransform = new TransformGroup { Children = { grow, turn, new TranslateTransform(at.X, at.Y) } };
            canvas.Children.Add(flower);
            if (repeat)
            {
                Loop(grow, ScaleTransform.ScaleXProperty, BloomSeconds, 0, p => BloomOpen(p, delay));
                Loop(grow, ScaleTransform.ScaleYProperty, BloomSeconds, 0, p => BloomOpen(p, delay));
                Loop(turn, RotateTransform.AngleProperty, BloomSeconds, 0, p => -80 * (1 - BloomOpen(p, delay)));
                Loop(flower, UIElement.OpacityProperty, BloomSeconds, 0, BloomStrength);
            }
            else
            {
                var (wait, opening) = (TimeSpan.FromSeconds(delay * BloomSeconds), TimeSpan.FromSeconds(BloomOpening * BloomSeconds));
                turn.Angle = -80;
                Once(grow, ScaleTransform.ScaleXProperty, 0, 1, wait, opening);
                Once(grow, ScaleTransform.ScaleYProperty, 0, 1, wait, opening);
                Once(turn, RotateTransform.AngleProperty, -80, 0, wait, opening);
            }
        }
    });

    /// <summary>A five-petalled blossom in one brush, to stretch over a circle.</summary>
    private static DrawingBrush Blossom(Color c)
    {
        const double r = 100;
        var petals = new GeometryGroup { FillRule = FillRule.Nonzero };
        for (var i = 0; i < 5; i++)
        {
            petals.Children.Add(new EllipseGeometry(new Point(0, -r * 0.55), r * 0.34, r * 0.55) { Transform = new RotateTransform(i * 72) });
        }
        var light = GlowVisuals.Lighten(c, 0.2);
        var drawing = new DrawingGroup();
        drawing.Children.Add(new GeometryDrawing(
            new SolidColorBrush(Color.FromArgb(235, light.R, light.G, light.B)), new Pen(new SolidColorBrush(GlowVisuals.Lighten(c, 0.7)), r * 0.06), petals));
        drawing.Children.Add(new GeometryDrawing(new SolidColorBrush(GlowVisuals.Lighten(c, 0.85)), null, new EllipseGeometry(new Point(0, 0), r * 0.24, r * 0.24)));
        var brush = new DrawingBrush(drawing) { Viewbox = new Rect(-r, -r, 2 * r, 2 * r), ViewboxUnits = BrushMappingMode.Absolute };
        brush.Freeze();
        return brush;
    }

    /// <summary>Small fireworks all over the screen, one after another: rays shoot out, sag a little and fade.</summary>
    private static Grid Fireworks(AlertColor color, bool edges) => Sized((canvas, width, height) =>
    {
        var c = Color.FromRgb(color.R, color.G, color.B);
        var centres = FireworkCentres(edges);
        var (length, thick) = (height * 0.075, Math.Max(2, height * 0.006));
        // Clear at the inner end, the colour, then nearly white at the tip.
        var fill = new LinearGradientBrush(
        [
            new GradientStop(Color.FromArgb(0, c.R, c.G, c.B), 0), new GradientStop(c, 0.55), new GradientStop(GlowVisuals.Lighten(c, 0.8), 1),
        ], 0);
        fill.Freeze();
        for (var k = 0; k < FireworkCount; k++)
        {
            var centre = new Point(width * centres[k].X, height * centres[k].Y);
            var offset = (double)(FireworkCount - k) / FireworkCount % 1;
            for (var i = 0; i < FireworkSparks; i++)
            {
                var angle = (double)i / FireworkSparks * 2 * Math.PI;
                // Every other ray is shorter, so a burst has some depth.
                var reach = i % 2 == 0 ? 1.0 : 0.65;
                var ray = new Rectangle { Width = length * reach, Height = thick, RadiusX = thick / 2, RadiusY = thick / 2, Fill = fill, Opacity = 0 };
                var stretch = new ScaleTransform(0, 1);
                var move = new TranslateTransform();
                ray.RenderTransform = new TransformGroup { Children = { stretch, new RotateTransform(angle * 180 / Math.PI), move } };
                canvas.Children.Add(ray);
                // In view for the first part of the period, then dark until its turn comes round again.
                double Life(double l) => Math.Min(1, l / FireworkBurstShare);
                // The ray's inner end leaves the centre behind it, and the ray draws out to its length early on.
                double Out(double l) => height * 0.11 * reach * (1 - (1 - Life(l)) * (1 - Life(l)));
                Loop(stretch, ScaleTransform.ScaleXProperty, FireworkSeconds, offset, l => Math.Min(1, 0.15 + Life(l) * 3));
                Loop(move, TranslateTransform.XProperty, FireworkSeconds, offset, l => centre.X + Math.Cos(angle) * Out(l));
                Loop(move, TranslateTransform.YProperty, FireworkSeconds, offset, l => centre.Y + Math.Sin(angle) * Out(l) + height * 0.05 * Life(l) * Life(l));
                Loop(ray, UIElement.OpacityProperty, FireworkSeconds, offset, l => 1 - Life(l) * Life(l));
            }
        }
    });

    /// <summary>A cinema bar's height as a share of the screen's height.</summary>
    /// <summary>How long the cinema bars take to slide into place.</summary>
    internal static readonly TimeSpan CinemaSlide = TimeSpan.FromMilliseconds(450);

    /// <summary>How long one slide in, hold and slide out takes when the bars repeat.</summary>
    private const double CinemaSeconds = 3;

    /// <summary>Dark bars with a coloured inner edge that slide in at the top and bottom, then stay; or, repeating, slide out again and come back.</summary>
    private static Grid CinemaBars(AlertColor color, double share, bool repeat) => Sized((canvas, width, height) =>
    {
        var c = Color.FromRgb(color.R, color.G, color.B);
        var tall = height * share;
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
            slide.Y = away;
            if (repeat)
            {
                double Ease(double p) => p * p * (3 - 2 * p);
                Loop(slide, TranslateTransform.YProperty, CinemaSeconds, 0, p => away * (p < 0.15 ? 1 - Ease(p / 0.15) : p > 0.85 ? Ease((p - 0.85) / 0.15) : 0));
            }
            else
            {
                Once(slide, TranslateTransform.YProperty, away, 0, TimeSpan.Zero, CinemaSlide);
            }
        }
    });

    /// <summary>How many stars the Sparkle pattern has.</summary>
    internal const int StarCount = 46;

    /// <summary>Stars twinkling in the border band.</summary>
    private static Grid SparkleEdge(AlertColor color, bool edges)
    {
        var c = Color.FromRgb(color.R, color.G, color.B);
        var star = GlowVisuals.Lighten(c, 0.6);
        var canvas = new Canvas { ClipToBounds = true, IsHitTestVisible = false, Effect = new DropShadowEffect { Color = c, ShadowDepth = 0, BlurRadius = 8, Opacity = 1 } };
        var root = new Grid { Children = { canvas } };
        var pace = _pace;
        root.SizeChanged += (_, _) =>
        {
            _pace = pace;
            AlertAnimations.Stop(canvas);
            canvas.Children.Clear();
            var width = root.ActualWidth;
            var height = root.ActualHeight;
            if (width < 50 || height < 50)
            {
                return;
            }
            foreach (var (x, y, radius, seconds, offset) in SparkleStars(width, height, edges))
            {
                var scale = new ScaleTransform(1, 1, 0, 0);
                var sparkle = new Path { Data = StarGeometry(radius), Fill = new SolidColorBrush(star), Opacity = 0, RenderTransform = scale };
                Canvas.SetLeft(sparkle, x);
                Canvas.SetTop(sparkle, y);
                canvas.Children.Add(sparkle);
                var period = TimeSpan.FromSeconds(seconds);
                var begin = TimeSpan.FromSeconds(-offset * period.TotalSeconds);
                var twinkle = new DoubleAnimationUsingKeyFrames { Duration = period, RepeatBehavior = RepeatBehavior.Forever, BeginTime = begin };
                twinkle.KeyFrames.Add(new LinearDoubleKeyFrame(0, KeyTime.FromPercent(0)));
                twinkle.KeyFrames.Add(new LinearDoubleKeyFrame(1, KeyTime.FromPercent(0.3)));
                twinkle.KeyFrames.Add(new LinearDoubleKeyFrame(0, KeyTime.FromPercent(0.6)));
                twinkle.KeyFrames.Add(new LinearDoubleKeyFrame(0, KeyTime.FromPercent(1)));
                Timed(twinkle);
                sparkle.BeginAnimation(UIElement.OpacityProperty, twinkle);
            }
        };
        return root;
    }

    /// <summary>The stars of Sparkle: where, how large, how many seconds one twinkle takes and how much of it is behind it at the start (0 to 1).</summary>
    internal static IEnumerable<(double X, double Y, double Radius, double Seconds, double Offset)> SparkleStars(double width, double height, bool edges)
    {
        var random = new Random(11);
        var around = 2 * (width + height);
        for (var i = 0; i < (edges ? StarCount : StarScreenCount); i++)
        {
            var (along, depth) = (random.NextDouble(), random.NextDouble());
            var (x, y) = edges ? BorderBandPoint(along * around, 4 + depth * 44, width, height) : Spread(i, along, depth, width, height);
            var radius = 5 + random.NextDouble() * 8;
            var seconds = 0.9 + random.NextDouble() * 1.4;
            yield return (x, y, radius, seconds, random.NextDouble());
        }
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

    /// <summary>The levels of a motion's cycle, how long it takes, and how long after the last level of the last one it has settled at full strength.</summary>
    private static ((TimeSpan At, double Level)[] Points, TimeSpan Period, TimeSpan Settle) Cycle(ScreenGlowMotion motion, double speed, TimeSpan fadeIn) => motion switch
    {
        // After the last beats there is no rest, which would be a gap before settling.
        ScreenGlowMotion.Heartbeat => ([.. HeartbeatPoints.Select(p => (HeartbeatPeriod / speed * p.At, p.Level))], HeartbeatPeriod / speed, HeartbeatPeriod / speed * 0.2),
        ScreenGlowMotion.Swell => ([.. SwellPoints.Select(p => (SwellPeriod / speed * p.At, p.Level)), (SwellPeriod / speed * 0.999, SwellLow)], SwellPeriod / speed, SwellPeriod / speed * 0.15),
        _ => ([(fadeIn, 1), (fadeIn + PulsePeriod / speed / 2, PulseLow)], PulsePeriod / speed, PulsePeriod / speed / 2),
    };

    /// <summary>The level at <paramref name="time"/> on the straight lines between <paramref name="points"/>.</summary>
    private static double LevelAt(IReadOnlyList<(TimeSpan At, double Level)> points, TimeSpan time)
    {
        for (var i = 1; i < points.Count; i++)
        {
            var (from, to) = (points[i - 1], points[i]);
            if (time < to.At)
            {
                return from.Level + (to.Level - from.Level) * Math.Max(0, (time - from.At) / (to.At - from.At));
            }
        }
        return points[^1].Level;
    }

    private static readonly (double At, double Level)[] HeartbeatPoints = [(0, 0.12), (0.1, 1), (0.22, 0.3), (0.32, 0.8), (0.45, 0.12)];

    /// <summary>The fade-out at the end of a held glow that reached its limit.</summary>
    public static readonly TimeSpan HoldFadeOut = TimeSpan.FromMilliseconds(500);

    /// <summary>
    /// In almost at once, then out by the end of <paramref name="length"/>. Pulsing: breathing between the peak and a low
    /// level, the peaks falling away over the length. Held: at the peak (or breathing, if pulsing) until the last moment.
    /// </summary>
    public static DoubleAnimationUsingKeyFrames Animation(double intensity, TimeSpan length, ScreenGlowLook look = default, Random? random = null)
    {
        var speed = MotionSpeed(look.Speed);
        var wanted = look.FadeInMilliseconds is { } inMs ? TimeSpan.FromMilliseconds(Math.Max(inMs, 1)) : FadeIn;
        var fadeIn = TimeSpan.FromTicks(Math.Min(wanted.Ticks, length.Ticks / 4));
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
        if (ScreenGlowMotions.CyclesFor(look.Motion, look.Cycles) is > 0 and var cycles)
        {
            // The cycles, up to full strength, then steady or down to faint; where there is no time for all of it, it is cut short.
            var (cycle, period, settle) = Cycle(look.Motion, speed, fadeIn);
            List<(TimeSpan At, double Level)> levels = [.. Enumerable.Range(0, cycles).SelectMany(i => cycle.Select(p => (p.At + period * i, p.Level)))];
            var settled = levels[^1].At + settle;
            levels.Add((settled, 1));
            if (look.After == ScreenGlowAfter.RampDown)
            {
                var rampEnd = look.RampMilliseconds is { } rampMs ? settled + TimeSpan.FromMilliseconds(rampMs) : holdUntil;
                if (rampEnd > settled)
                {
                    levels.Add((rampEnd, RampLow));
                }
            }
            var times = levels.Select(l => l.At).Append(holdUntil).Where(t => t > TimeSpan.Zero && t < length).Distinct().Order();
            foreach (var t in times)
            {
                At(t, intensity * LevelAt(levels, t) * Envelope(t));
            }
            End(intensity * LevelAt(levels, length));
            return animation;
        }
        // The repeating motions: a period and its (offset in the period, share of the peak) points.
        (TimeSpan Period, (double At, double Level)[] Points)? repeating = look.Motion switch
        {
            ScreenGlowMotion.Heartbeat => (HeartbeatPeriod / speed, HeartbeatPoints),
            ScreenGlowMotion.Swell => (SwellPeriod / speed, SwellPoints),
            _ => null,
        };
        if (repeating is var (cyclePeriod, points))
        {
            for (var start = TimeSpan.Zero; start < length; start += cyclePeriod)
            {
                foreach (var (offset, level) in points)
                {
                    var t = start + cyclePeriod * offset;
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
