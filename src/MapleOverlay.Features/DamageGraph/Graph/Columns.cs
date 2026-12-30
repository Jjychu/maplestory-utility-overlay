using System.Windows;
using System.Windows.Controls;

namespace MapleOverlay.Features.DamageGraph.Graph;

/// <summary>
/// Lays its children side by side in columns, line by line. How wide a column is comes from the <see cref="Sections"/> it is
/// in, so that all of them have the same columns.
/// </summary>
/// <param name="atLeast">How many columns there are also without room for them.</param>
internal sealed class Columns(int atLeast = 1) : Panel
{
    /// <summary>The space between columns.</summary>
    private const double Between = 20;

    private double _needed = double.NaN, _wide = 200;

    /// <summary>How wide a column is where there is room for more than one.</summary>
    public double Wide
    {
        get => _wide;
        set
        {
            if (_wide != value)
            {
                _wide = value;
                InvalidateMeasure();
            }
        }
    }

    /// <summary>What the widest child needs to show all of it.</summary>
    public double Needed()
    {
        if (double.IsNaN(_needed))
        {
            _needed = 0;
            foreach (UIElement child in InternalChildren)
            {
                child.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
                _needed = Math.Max(_needed, Math.Ceiling(child.DesiredSize.Width));
            }
            InvalidateMeasure(); // they get their real width again
        }
        return _needed;
    }

    protected override Size MeasureOverride(Size availableSize)
    {
        var width = double.IsInfinity(availableSize.Width) ? _wide : availableSize.Width;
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

    // As wide as needed and no wider, so that what belongs together stays near; a single column has all the room.
    private (int Count, double Width) Split(double width)
    {
        var count = (int)((width + Between) / (_wide + Between));
        return count > 1 && count >= atLeast ? (count, _wide) : (atLeast, Math.Max(0, (width - ((atLeast - 1) * Between)) / atLeast));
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

/// <summary>Parts under each other whose <see cref="Columns"/> are all as wide as the widest option of an open part needs.</summary>
internal sealed class Sections : StackPanel
{
    private const double Narrowest = 110, Widest = 300;

    protected override Size MeasureOverride(Size constraint)
    {
        var parts = new List<(Columns Columns, bool Open)>();
        foreach (var child in InternalChildren)
        {
            if (child is Columns always)
            {
                parts.Add((always, true));
            }
            else if (child is Expander { Content: Columns list } drop)
            {
                parts.Add((list, drop.IsExpanded));
            }
        }
        var wide = Math.Clamp(parts.Where(p => p.Open).Select(p => p.Columns.Needed()).DefaultIfEmpty(0).Max(), Narrowest, Widest);
        parts.ForEach(p => p.Columns.Wide = wide);
        return base.MeasureOverride(constraint);
    }
}
