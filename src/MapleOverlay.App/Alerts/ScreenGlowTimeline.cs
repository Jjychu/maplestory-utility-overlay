using System.Globalization;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Animation;
using MapleOverlay.Core.Alerts;
using Brush = System.Windows.Media.Brush;
using Brushes = System.Windows.Media.Brushes;
using Color = System.Windows.Media.Color;
using FlowDirection = System.Windows.FlowDirection;
using Pen = System.Windows.Media.Pen;
using Point = System.Windows.Point;
using Size = System.Windows.Size;

namespace MapleOverlay.App.Alerts;

/// <summary>
/// One layer's lane of the screen effect timeline: its strength over time, from the same curve the glow itself is drawn
/// with. Every lane of a panel has the same <see cref="Axis"/>, so they line up. Only shows; nothing is set on it.
/// While the glow is showing (a Test, say), a line runs along the lanes in real time.
/// </summary>
internal sealed class ScreenGlowTimeline : FrameworkElement
{
    internal const double Lane = 26;

    /// <summary>Seconds before "ready", and after it, that the lanes span.</summary>
    internal readonly record struct Axis(double Before, double After)
    {
        public double Total => Before + After;

        public static Axis Of(IReadOnlyCollection<IScreenGlowChoice?> layers, bool hasLead) => new(
            hasLead ? layers.Max(l => l?.LeadSeconds ?? 0) : 0,
            layers.Max(l => (l?.Milliseconds ?? 0) / 1000.0));
    }

    /// <summary>Where the running line is, in seconds from the left edge; below 0 there is none.</summary>
    internal static readonly DependencyProperty PlayheadProperty = DependencyProperty.Register(
        nameof(Playhead), typeof(double), typeof(ScreenGlowTimeline), new FrameworkPropertyMetadata(-1.0, FrameworkPropertyMetadataOptions.AffectsRender));

    private IScreenGlowChoice? _layer;
    private Axis _axis;
    private bool _hasLead;

    public ScreenGlowTimeline()
    {
        Height = Lane;
        ClipToBounds = true;
    }

    public void Show(IScreenGlowChoice? layer, Axis axis, bool hasLead)
    {
        (_layer, _axis, _hasLead) = (layer, axis, hasLead);
        InvalidateVisual();
    }

    internal double Playhead => (double)GetValue(PlayheadProperty);

    /// <summary>Runs the line to the end, starting at a layer that begins <paramref name="leadSeconds"/> before "ready".</summary>
    public void Play(int leadSeconds)
    {
        var from = Math.Max(0, _axis.Before - leadSeconds);
        var to = _axis.Total;
        if (to <= from)
        {
            return;
        }
        var run = new DoubleAnimation(from, to, TimeSpan.FromSeconds(to - from)) { FillBehavior = FillBehavior.Stop };
        Timeline.SetDesiredFrameRate(run, 30);
        BeginAnimation(PlayheadProperty, run);
    }

    /// <summary>The strength of one layer over time, as the glow is drawn: seconds from its start, and 0 to 1.</summary>
    internal static IReadOnlyList<(double At, double Level)> Curve(IScreenGlowChoice layer, int leadSeconds)
    {
        var length = TimeSpan.FromSeconds(leadSeconds) + TimeSpan.FromMilliseconds(layer.Milliseconds);
        var curve = ScreenBorder.Animation(layer.Intensity, length, ScreenGlowLimits.LookOf(layer), new Random(1));
        return [.. curve.KeyFrames.Cast<DoubleKeyFrame>().Select(k => (k.KeyTime.TimeSpan.TotalSeconds, k.Value))];
    }

    protected override Size MeasureOverride(Size availableSize) => new(0, Lane);

    protected override void OnRender(DrawingContext dc)
    {
        var (width, total) = (ActualWidth, _axis.Total);
        if (width <= 0)
        {
            return;
        }
        var text = TryFindResource("Theme.Text") as Brush ?? Brushes.Gray;
        dc.DrawRoundedRectangle(Faded(text, 0.07), null, new Rect(0, 0, width, Lane), 3, 3);
        if (total <= 0)
        {
            return;
        }
        double X(double seconds) => (seconds + _axis.Before) / total * width;
        if (_layer is { } layer)
        {
            var lead = _hasLead ? layer.LeadSeconds : 0;
            var parsed = AlertColor.ParseOr(layer.GlowColor, AlertColor.DefaultGlow);
            var colour = new SolidColorBrush(Color.FromRgb(parsed.R, parsed.G, parsed.B));
            var shape = new StreamGeometry();
            using (var draw = shape.Open())
            {
                draw.BeginFigure(new Point(X(-lead), Lane), isFilled: true, isClosed: false);
                foreach (var (at, level) in Curve(layer, lead))
                {
                    draw.LineTo(new Point(X(at - lead), Lane - level * (Lane - 3)), isStroked: true, isSmoothJoin: true);
                }
            }
            dc.DrawGeometry(Faded(colour, 0.6), new Pen(colour, 1.5), shape);
        }
        if (_axis.Before > 0)
        {
            dc.DrawLine(new Pen(text, 1) { DashStyle = DashStyles.Dash }, new Point(X(0), 0), new Point(X(0), Lane));
        }
        if (Playhead >= 0)
        {
            var at = Math.Min(1, Playhead / total) * width;
            dc.DrawLine(new Pen(text, 2), new Point(at, 0), new Point(at, Lane));
        }
    }

    private static Brush Faded(Brush brush, double opacity)
    {
        var faded = brush.Clone();
        faded.Opacity = opacity;
        return faded;
    }

    /// <summary>The times above the lanes: how early they start, "ready" and how long they last.</summary>
    internal sealed class Ruler : FrameworkElement
    {
        private Axis _axis;
        private bool _hasLead;

        public void Show(Axis axis, bool hasLead)
        {
            (_axis, _hasLead) = (axis, hasLead);
            InvalidateVisual();
        }

        protected override Size MeasureOverride(Size availableSize) => new(0, 16);

        protected override void OnRender(DrawingContext dc)
        {
            if (ActualWidth <= 0 || _axis.Total <= 0)
            {
                return;
            }
            var end = Words($"{_axis.After.ToString("0.#", CultureInfo.CurrentCulture)} s");
            dc.DrawText(end, new Point(ActualWidth - end.Width, 0));
            var free = 0.0;
            if (_axis.Before > 0)
            {
                var early = Words($"-{_axis.Before:0} s");
                dc.DrawText(early, default);
                free = early.Width + 8;
            }
            var zero = Words(_hasLead ? "ready" : "0 s");
            var x = Math.Max(0, _axis.Before / _axis.Total * ActualWidth - zero.Width / 2);
            if (x >= free && x + zero.Width + 8 <= ActualWidth - end.Width)
            {
                dc.DrawText(zero, new Point(x, 0));
            }
        }

        private FormattedText Words(string words) => new(
            words, CultureInfo.CurrentCulture, FlowDirection.LeftToRight, new Typeface("Segoe UI"), 11,
            TryFindResource("Theme.Muted") as Brush ?? Brushes.Gray, VisualTreeHelper.GetDpi(this).PixelsPerDip);
    }
}
