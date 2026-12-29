using System.Windows;
using System.Windows.Documents;
using System.Windows.Media;

namespace MapleOverlay.Features.Common;

/// <summary>
/// The "Change slot" button's two arrows, drawn as lines in the text colour: as a font character they came out as a
/// dot on some screens.
/// </summary>
public sealed class SwapIcon : FrameworkElement
{
    private static readonly Geometry Arrows = Geometry.Parse("M0,2.5 H11 M8.5,0 L11,2.5 L8.5,5 M11,8 H0 M2.5,5.5 L0,8 L2.5,10.5");

    public SwapIcon()
    {
        Width = 11;
        Height = 10.5;
    }

    protected override void OnRender(DrawingContext drawingContext)
    {
        var pen = new Pen(TextElement.GetForeground(this), 1.4)
        {
            StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round, LineJoin = PenLineJoin.Round,
        };
        drawingContext.DrawGeometry(null, pen, Arrows);
    }

    protected override void OnPropertyChanged(DependencyPropertyChangedEventArgs e)
    {
        base.OnPropertyChanged(e);
        if (e.Property == TextElement.ForegroundProperty)
        {
            InvalidateVisual();
        }
    }
}
