using System.Windows;
using System.Windows.Controls;

namespace MapleOverlay.Features.DamageGraph.Graph;

/// <summary>Lays its children under each other, in as many columns side by side as there is room for. Each goes to the column that is the shortest so far.</summary>
internal sealed class Columns : Panel
{
    /// <summary>The space between columns.</summary>
    private const double Between = 20;

    /// <summary>The least width of a column.</summary>
    public double Narrowest { get; init; } = 290;

    /// <summary>The space between children under each other.</summary>
    public double Space { get; init; }

    protected override Size MeasureOverride(Size availableSize)
    {
        var width = double.IsInfinity(availableSize.Width) ? Narrowest : availableSize.Width;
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
        var count = Math.Clamp((int)((width + Between) / (Narrowest + Between)), 1, Math.Max(1, InternalChildren.Count));
        return (count, Math.Max(0, (width - ((count - 1) * Between)) / count));
    }

    private List<Rect> Places(double width)
    {
        var (count, wide) = Split(width);
        var ends = new double[count];
        var places = new List<Rect>();
        foreach (UIElement child in InternalChildren)
        {
            var column = Array.IndexOf(ends, ends.Min());
            var top = ends[column] > 0 ? ends[column] + Space : 0;
            places.Add(new Rect(column * (wide + Between), top, wide, child.DesiredSize.Height));
            ends[column] = top + child.DesiredSize.Height;
        }
        return places;
    }
}
