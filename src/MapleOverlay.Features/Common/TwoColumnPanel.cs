using System.Windows;
using System.Windows.Controls;

namespace MapleOverlay.Features.Common;

/// <summary>
/// Lays its children out in two columns that read top to bottom, then left to right: the split puts as many rows in the
/// first column as keeps the taller column shortest. Collapsed children take no room, so a row that appears or goes
/// (a speed slider, an early warning) moves the split. The Compact style uses it to keep an alert's options on one screen.
/// </summary>
internal sealed class TwoColumnPanel : Panel
{
    private const double Gap = 24;

    private int _split;
    private double _columnWidth;

    protected override Size MeasureOverride(Size available)
    {
        _columnWidth = double.IsInfinity(available.Width) ? 300 : Math.Max(0, (available.Width - Gap) / 2);
        var shown = new List<UIElement>();
        foreach (UIElement child in InternalChildren)
        {
            child.Measure(new Size(_columnWidth, double.PositiveInfinity));
            if (child.Visibility != Visibility.Collapsed)
            {
                shown.Add(child);
            }
        }

        var heights = shown.Select(c => c.DesiredSize.Height).ToArray();
        var total = heights.Sum();
        double best = double.MaxValue, before = 0;
        _split = 0;
        for (var k = 0; k <= heights.Length; k++)
        {
            var tallest = Math.Max(before, total - before);
            if (tallest < best)
            {
                best = tallest;
                _split = k;
            }
            if (k < heights.Length)
            {
                before += heights[k];
            }
        }
        return new Size(double.IsInfinity(available.Width) ? _columnWidth * 2 + Gap : available.Width, best == double.MaxValue ? 0 : best);
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        var shown = InternalChildren.Cast<UIElement>().Where(c => c.Visibility != Visibility.Collapsed).ToList();
        double left = 0, right = 0;
        for (var i = 0; i < shown.Count; i++)
        {
            var child = shown[i];
            var height = child.DesiredSize.Height;
            if (i < _split)
            {
                child.Arrange(new Rect(0, left, _columnWidth, height));
                left += height;
            }
            else
            {
                child.Arrange(new Rect(_columnWidth + Gap, right, _columnWidth, height));
                right += height;
            }
        }
        return finalSize;
    }
}
