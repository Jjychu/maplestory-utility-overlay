using System.Windows;
using System.Windows.Controls;

namespace MapleOverlay.App.Alerts;

/// <summary>A wrap panel whose every line ends at the right edge, as every setting's control does.</summary>
internal sealed class RightWrapPanel : Panel
{
    protected override Size MeasureOverride(Size availableSize)
    {
        foreach (UIElement child in InternalChildren)
        {
            child.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        }
        var lines = Lines(availableSize.Width).ToList();
        return lines.Count == 0 ? default : new Size(lines.Max(l => l.Width), lines.Sum(l => l.Height));
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        var y = 0.0;
        foreach (var (items, width, height) in Lines(finalSize.Width))
        {
            var x = finalSize.Width - width;
            foreach (var child in items)
            {
                child.Arrange(new Rect(x, y, child.DesiredSize.Width, height));
                x += child.DesiredSize.Width;
            }
            y += height;
        }
        return finalSize;
    }

    private IEnumerable<(List<UIElement> Items, double Width, double Height)> Lines(double room)
    {
        var line = new List<UIElement>();
        double width = 0, height = 0;
        foreach (UIElement child in InternalChildren)
        {
            var size = child.DesiredSize;
            if (line.Count > 0 && width + size.Width > room + 0.5)
            {
                yield return (line, width, height);
                line = [];
                (width, height) = (0, 0);
            }
            line.Add(child);
            width += size.Width;
            height = Math.Max(height, size.Height);
        }
        if (line.Count > 0)
        {
            yield return (line, width, height);
        }
    }
}
