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

    /// <summary>The look at full strength, without its fade.</summary>
    public static Grid Build(AlertColor color, ScreenGlowPattern pattern = ScreenGlowPattern.Edges) => pattern switch
    {
        ScreenGlowPattern.Vignette => Vignette(color),
        ScreenGlowPattern.Orbit => Orbit(color, 1),
        ScreenGlowPattern.OrbitTwin => Orbit(color, 2),
        ScreenGlowPattern.Rain => Rain(color),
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

    /// <summary>How long one breath of a pulse takes.</summary>
    public static readonly TimeSpan PulsePeriod = TimeSpan.FromMilliseconds(800);

    /// <summary>How long one heartbeat (two beats and the rest) takes.</summary>
    public static readonly TimeSpan HeartbeatPeriod = TimeSpan.FromMilliseconds(1300);

    /// <summary>The share of full strength a pulse dips to.</summary>
    public const double PulseLow = 0.25;

    /// <summary>The fade-out at the end of a held glow that reached its limit.</summary>
    public static readonly TimeSpan HoldFadeOut = TimeSpan.FromMilliseconds(500);

    /// <summary>
    /// In almost at once, then out by the end of <paramref name="length"/>. Pulsing: breathing between the peak and a low
    /// level, the peaks falling away over the length. Held: at the peak (or breathing, if pulsing) until the last moment.
    /// </summary>
    public static DoubleAnimationUsingKeyFrames Animation(double intensity, TimeSpan length, ScreenGlowLook look = default)
    {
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
            At(fadeIn, intensity * 0.15);
            if (look.RampMilliseconds is { } rampMs && fadeIn + TimeSpan.FromMilliseconds(rampMs) is var rampEnd && rampEnd < holdUntil)
            {
                At(rampEnd, intensity); // up to full in the time chosen, then held
            }
            At(holdUntil, intensity);
            End(intensity);
            return animation;
        }
        // The repeating motions: a period and its (offset in the period, share of the peak) points.
        (TimeSpan Period, (double At, double Level)[] Points)? repeating = look.Motion switch
        {
            ScreenGlowMotion.Heartbeat => (HeartbeatPeriod, [(0, 0.12), (0.1, 1), (0.22, 0.3), (0.32, 0.8), (0.45, 0.12)]),
            ScreenGlowMotion.DoubleFlash => (TimeSpan.FromMilliseconds(1100), [(0, 0.08), (0.04, 1), (0.14, 0.08), (0.2, 1), (0.3, 0.08)]),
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
        if (look.Motion != ScreenGlowMotion.Pulse)
        {
            At(fadeIn, intensity);
            At(holdUntil, intensity);
            End(intensity);
            return animation;
        }
        // Peaks at the start of each period, lows halfway; both follow the envelope.
        var half = PulsePeriod / 2;
        for (var t = fadeIn; t < length; t += PulsePeriod)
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
