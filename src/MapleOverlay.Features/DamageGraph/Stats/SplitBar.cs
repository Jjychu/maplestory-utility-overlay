using System.Globalization;
using System.Windows;
using System.Windows.Documents;
using System.Windows.Media;

namespace MapleOverlay.Features.DamageGraph.Stats;

/// <summary>A bar in pieces as long as their numbers, which are written in them where there is room. Empty without any.</summary>
internal sealed class SplitBar(IReadOnlyList<(int Count, Brush Color, Brush Ink)> pieces) : FrameworkElement
{
    private const double Tall = 14, Gap = 2, Shortest = 4;

    protected override Size MeasureOverride(Size availableSize) => new(0, Tall);

    protected override void OnRender(DrawingContext drawingContext)
    {
        ArgumentNullException.ThrowIfNull(drawingContext);
        var there = pieces.Where(p => p.Count > 0).ToList();
        if (there.Count == 0)
        {
            drawingContext.DrawRoundedRectangle((Brush)FindResource("Theme.Card"), null, new Rect(0, 0, ActualWidth, Tall), 2, 2);
            return;
        }
        // A small one is still to be seen: the others share what is left.
        var room = Math.Max(0, ActualWidth - (Gap * (there.Count - 1)) - (Shortest * there.Count));
        var (all, left) = ((double)there.Sum(p => p.Count), 0d);
        foreach (var (count, color, ink) in there)
        {
            var wide = Shortest + (room * count / all);
            drawingContext.DrawRoundedRectangle(color, null, new Rect(left, 0, wide, Tall), 2, 2);
            var text = new FormattedText($"{count}", CultureInfo.InvariantCulture, FlowDirection.LeftToRight, new Typeface(TextElement.GetFontFamily(this), FontStyles.Normal, FontWeights.Normal, FontStretches.Normal), 11, ink, VisualTreeHelper.GetDpi(this).PixelsPerDip);
            if (text.Width + 4 <= wide)
            {
                drawingContext.DrawText(text, new Point(left + ((wide - text.Width) / 2), (Tall - text.Height) / 2));
            }
            left += wide + Gap;
        }
    }
}
