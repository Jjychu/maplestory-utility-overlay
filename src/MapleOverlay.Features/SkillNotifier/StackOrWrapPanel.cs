using System.Windows;
using System.Windows.Controls;

namespace MapleOverlay.Features.SkillNotifier;

/// <summary>
/// Lays its children out one under the other exactly as a vertical <see cref="StackPanel"/> does, or, with <see cref="Wrap"/>
/// set (by the theme's style), side by side in rows that wrap: a skill's or summon's alert list is a column in most looks and
/// a row of chips in Better dark.
/// </summary>
public sealed class StackOrWrapPanel : Panel
{
    public static readonly DependencyProperty WrapProperty = DependencyProperty.Register(
        nameof(Wrap), typeof(bool), typeof(StackOrWrapPanel),
        new FrameworkPropertyMetadata(false, FrameworkPropertyMetadataOptions.AffectsMeasure));

    public bool Wrap
    {
        get => (bool)GetValue(WrapProperty);
        set => SetValue(WrapProperty, value);
    }

    protected override Size MeasureOverride(Size constraint)
    {
        if (!Wrap)
        {
            double width = 0, height = 0;
            foreach (UIElement child in InternalChildren)
            {
                child.Measure(new Size(constraint.Width, double.PositiveInfinity));
                width = Math.Max(width, child.DesiredSize.Width);
                height += child.DesiredSize.Height;
            }
            return new Size(width, height);
        }
        var rows = Flow(constraint.Width, measure: true, out var size);
        _ = rows;
        return size;
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        if (!Wrap)
        {
            double y = 0;
            foreach (UIElement child in InternalChildren)
            {
                child.Arrange(new Rect(0, y, finalSize.Width, child.DesiredSize.Height));
                y += child.DesiredSize.Height;
            }
            return finalSize;
        }
        Flow(finalSize.Width, measure: false, out _);
        return finalSize;
    }

    // Children left to right; a child that would cross the width starts the next row.
    private int Flow(double width, bool measure, out Size size)
    {
        double x = 0, y = 0, rowHeight = 0, widest = 0;
        var rows = 1;
        foreach (UIElement child in InternalChildren)
        {
            if (measure)
            {
                child.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            }
            var desired = child.DesiredSize;
            if (x > 0 && x + desired.Width > width)
            {
                x = 0;
                y += rowHeight;
                rowHeight = 0;
                rows++;
            }
            if (!measure)
            {
                child.Arrange(new Rect(x, y, desired.Width, desired.Height));
            }
            x += desired.Width;
            widest = Math.Max(widest, x);
            rowHeight = Math.Max(rowHeight, desired.Height);
        }
        size = new Size(double.IsInfinity(width) ? widest : Math.Min(widest, width), y + rowHeight);
        return rows;
    }
}
