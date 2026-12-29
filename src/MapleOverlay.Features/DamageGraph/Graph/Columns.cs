using System.Windows;
using System.Windows.Controls;

namespace MapleOverlay.Features.DamageGraph.Graph;

/// <summary>Lays its children side by side in columns of the same width, as many as there is room for, line by line.</summary>
/// <param name="narrowest">The least width of a column.</param>
internal sealed class Columns(double narrowest) : Panel
{
    /// <summary>The space between columns.</summary>
    private const double Between = 20;

    protected override Size MeasureOverride(Size availableSize)
    {
        var width = double.IsInfinity(availableSize.Width) ? narrowest : availableSize.Width;
        foreach (UIElement child in InternalChildren)
        {
            child.Measure(new Size(Split(width).Width, double.PositiveInfinity));
        }
        return new Size(width, Places(width).Select(p => p.Bottom).DefaultIfEmpty(0).Max());
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        foreach (var (child, place) in InternalChildren.Cast<UIElement>().Zip(Places(finalSize.Width)))
        {
            child.Arrange(place);
        }
        return finalSize;
    }

    private (int Count, double Width) Split(double width)
    {
        var count = Math.Max(1, (int)((width + Between) / (narrowest + Between)));
        return (count, Math.Max(0, (width - ((count - 1) * Between)) / count));
    }

    private List<Rect> Places(double width)
    {
        var (count, wide) = Split(width);
        var (top, places) = (0d, new List<Rect>());
        foreach (var line in InternalChildren.Cast<UIElement>().Chunk(count))
        {
            var height = line.Max(c => c.DesiredSize.Height);
            places.AddRange(line.Select((_, i) => new Rect(i * (wide + Between), top, wide, height)));
            top += height;
        }
        return places;
    }
}
