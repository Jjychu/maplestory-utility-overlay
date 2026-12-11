using System.Globalization;
using System.Windows;
using System.Windows.Media;

namespace MapleOverlay.Features.Fatal;

/// <summary>Bold text with a solid outline, drawn as a geometry, like the digits of the game's own buff timers.</summary>
public sealed class OutlinedText : FrameworkElement
{
    public static readonly DependencyProperty TextProperty = DependencyProperty.Register(
        nameof(Text), typeof(string), typeof(OutlinedText),
        new FrameworkPropertyMetadata(string.Empty, FrameworkPropertyMetadataOptions.AffectsMeasure | FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty FillProperty = DependencyProperty.Register(
        nameof(Fill), typeof(Brush), typeof(OutlinedText),
        new FrameworkPropertyMetadata(Brushes.White, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty StrokeProperty = DependencyProperty.Register(
        nameof(Stroke), typeof(Brush), typeof(OutlinedText),
        new FrameworkPropertyMetadata(Brushes.Black, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty StrokeThicknessProperty = DependencyProperty.Register(
        nameof(StrokeThickness), typeof(double), typeof(OutlinedText),
        new FrameworkPropertyMetadata(4.0, FrameworkPropertyMetadataOptions.AffectsMeasure | FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty TextFontSizeProperty = DependencyProperty.Register(
        nameof(TextFontSize), typeof(double), typeof(OutlinedText),
        new FrameworkPropertyMetadata(40.0, FrameworkPropertyMetadataOptions.AffectsMeasure | FrameworkPropertyMetadataOptions.AffectsRender));

    public string Text { get => (string)GetValue(TextProperty); set => SetValue(TextProperty, value); }

    public Brush Fill { get => (Brush)GetValue(FillProperty); set => SetValue(FillProperty, value); }

    public Brush Stroke { get => (Brush)GetValue(StrokeProperty); set => SetValue(StrokeProperty, value); }

    public double StrokeThickness { get => (double)GetValue(StrokeThicknessProperty); set => SetValue(StrokeThicknessProperty, value); }

    public double TextFontSize { get => (double)GetValue(TextFontSizeProperty); set => SetValue(TextFontSizeProperty, value); }

    protected override Size MeasureOverride(Size availableSize)
    {
        var text = CreateText();
        return new Size(text.WidthIncludingTrailingWhitespace + StrokeThickness, text.Height + StrokeThickness);
    }

    protected override void OnRender(DrawingContext drawingContext)
    {
        var geometry = CreateText().BuildGeometry(new Point(StrokeThickness / 2, StrokeThickness / 2));
        var pen = new Pen(Stroke, StrokeThickness) { LineJoin = PenLineJoin.Round };
        // Stroke first (centered on the outline), then the fill over it, so the outline is only visible outside the glyphs.
        drawingContext.DrawGeometry(null, pen, geometry);
        drawingContext.DrawGeometry(Fill, null, geometry);
    }

    private FormattedText CreateText() => new(
        Text ?? string.Empty,
        CultureInfo.InvariantCulture,
        FlowDirection.LeftToRight,
        new Typeface(new FontFamily("Segoe UI"), FontStyles.Normal, FontWeights.Bold, FontStretches.Normal),
        TextFontSize,
        Brushes.Black,
        1.0);
}
