using System.Globalization;
using System.Windows;
using System.Windows.Documents;
using System.Windows.Media;
using MapleOverlay.Features.DamageGraph.Graph;
using Span = MapleOverlay.Features.DamageGraph.Graph.Span;

namespace MapleOverlay.Features.DamageGraph.Stats;

/// <summary>A line for each skill with a mark for each use, over shaded stretches, and the times under them.</summary>
/// <param name="time">What the width stands for.</param>
/// <param name="uses">With the line each is in; a low one stands at the foot of its line.</param>
internal sealed class UseTimeline(Span time, IReadOnlyList<(Span Time, Brush Color)> shades, IReadOnlyList<(int Line, double Seconds, Brush Color, bool Low)> uses, int lines, double lineHeight) : FrameworkElement
{
    public static readonly DependencyProperty InkProperty = DependencyProperty.Register(nameof(Ink), typeof(Brush), typeof(UseTimeline), new FrameworkPropertyMetadata(Brushes.Gray, FrameworkPropertyMetadataOptions.AffectsRender));

    /// <summary>How tall the times under the lines are.</summary>
    public const double Under = 18;

    private const double Inset = 4, BetweenTimes = 44;

    private static readonly double[] Steps = [5, 10, 15, 30, 60, 120, 300, 600, 1200, 3600];

    /// <summary>What the times are written in.</summary>
    public Brush Ink
    {
        get => (Brush)GetValue(InkProperty);
        set => SetValue(InkProperty, value);
    }

    /// <summary>Between two times that are written, so that they don't run into each other.</summary>
    internal static double StepFor(double seconds, double width) => Steps.FirstOrDefault(s => width * s / seconds >= BetweenTimes, Steps[^1]);

    protected override Size MeasureOverride(Size availableSize) => new(0, (lines * lineHeight) + Under);

    protected override void OnRender(DrawingContext drawingContext)
    {
        ArgumentNullException.ThrowIfNull(drawingContext);
        var (width, foot) = (ActualWidth, lines * lineHeight);
        var mark = width < 400 ? 1.25 : 2; // close ones are still told apart
        drawingContext.DrawRectangle(Brushes.Transparent, null, new Rect(0, 0, width, foot)); // to point at
        if (time.Seconds <= 0 || width <= mark)
        {
            return;
        }
        double X(double seconds) => Math.Clamp((seconds - time.From) / time.Seconds, 0, 1) * width;
        foreach (var (shaded, color) in shades)
        {
            drawingContext.DrawRectangle(color, null, new Rect(new Point(X(shaded.From), 0), new Point(X(shaded.To), foot)));
        }
        foreach (var (line, seconds, color, low) in uses.OrderBy(u => u.Low)) // a low one is still to be seen in front of a high one
        {
            var (top, tall) = ((line * lineHeight) + Inset, lineHeight - (2 * Inset));
            var height = low ? tall * 0.55 : tall;
            drawingContext.DrawRectangle(color, null, new Rect(Math.Min(X(seconds), width - mark), top + tall - height, mark, height));
        }
        var step = StepFor(time.Seconds, width);
        for (var at = Math.Ceiling(time.From / step) * step; at <= time.To; at += step)
        {
            var text = new FormattedText(GraphText.Time(at), CultureInfo.InvariantCulture, FlowDirection.LeftToRight, new Typeface(TextElement.GetFontFamily(this), FontStyles.Normal, FontWeights.Normal, FontStretches.Normal), 11, Ink, VisualTreeHelper.GetDpi(this).PixelsPerDip);
            if (X(at) + text.Width <= width)
            {
                drawingContext.DrawText(text, new Point(X(at), foot + 2));
            }
        }
    }
}
