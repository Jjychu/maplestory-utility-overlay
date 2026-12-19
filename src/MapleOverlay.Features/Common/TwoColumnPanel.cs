using System.Windows;
using System.Windows.Controls;

namespace MapleOverlay.Features.Common;

/// <summary>
/// Lays its children out in two columns that read top to bottom, then left to right. The split puts as many rows in the
/// first column as keeps the taller column shortest. A row marked <see cref="FullWidthProperty"/> spans both columns and
/// ends the block above it, so the rows after it start a new pair of columns; a row marked
/// <see cref="WithPreviousProperty"/> stays in the same column as the row before it. Collapsed children take no room, so
/// a row that appears or goes moves the split. The Compact style uses it to keep an alert's options on one screen.
/// </summary>
internal sealed class TwoColumnPanel : Panel
{
    private const double Gap = 24;

    /// <summary>A child that needs the whole width (a speed slider beside a style, say).</summary>
    public static readonly DependencyProperty FullWidthProperty =
        DependencyProperty.RegisterAttached("FullWidth", typeof(bool), typeof(TwoColumnPanel), new FrameworkPropertyMetadata(false, FrameworkPropertyMetadataOptions.AffectsParentMeasure));

    /// <summary>A child that belongs under the one before it (a checkbox that goes with a row).</summary>
    public static readonly DependencyProperty WithPreviousProperty =
        DependencyProperty.RegisterAttached("WithPrevious", typeof(bool), typeof(TwoColumnPanel), new FrameworkPropertyMetadata(false, FrameworkPropertyMetadataOptions.AffectsParentMeasure));

    public static bool GetFullWidth(DependencyObject element) => (bool)element.GetValue(FullWidthProperty);

    public static void SetFullWidth(DependencyObject element, bool value) => element.SetValue(FullWidthProperty, value);

    public static bool GetWithPrevious(DependencyObject element) => (bool)element.GetValue(WithPreviousProperty);

    public static void SetWithPrevious(DependencyObject element, bool value) => element.SetValue(WithPreviousProperty, value);

    /// <summary>Moves a stack's rows into a two column panel inside it, so its own visibility and bindings stay as they were.</summary>
    public static TwoColumnPanel Split(StackPanel stack)
    {
        var two = new TwoColumnPanel();
        foreach (var row in stack.Children.Cast<UIElement>().ToList())
        {
            stack.Children.Remove(row);
            two.Children.Add(row);
        }
        stack.Children.Add(two);

        // A row with a short slider (a speed beside a style or motion) is too cramped in half the width: it gets the whole width and a usable slider.
        foreach (UIElement row in two.Children)
        {
            var cramped = Sliders(row).Where(slider => !double.IsNaN(slider.Width) && slider.Width <= 70).ToList();
            if (cramped.Count > 0)
            {
                SetFullWidth(row, true);
                foreach (var slider in cramped)
                {
                    slider.Width = 140;
                }
            }
        }
        return two;
    }

    private static IEnumerable<Slider> Sliders(DependencyObject parent)
    {
        foreach (var child in LogicalTreeHelper.GetChildren(parent).OfType<DependencyObject>())
        {
            if (child is Slider slider)
            {
                yield return slider;
            }
            foreach (var deeper in Sliders(child))
            {
                yield return deeper;
            }
        }
    }

    // What measuring decided, for arranging: each shown child's place.
    private readonly List<(UIElement Child, bool Full, bool Right)> _plan = [];
    private double _columnWidth;

    protected override Size MeasureOverride(Size available)
    {
        var width = double.IsInfinity(available.Width) ? 600 : available.Width;
        _columnWidth = Math.Max(0, (width - Gap) / 2);
        _plan.Clear();
        double y = 0;
        var block = new List<UIElement>();

        void FlushBlock()
        {
            if (block.Count == 0)
            {
                return;
            }
            // The first column's last row may not be one that goes with the row after it.
            var heights = block.Select(c => c.DesiredSize.Height).ToArray();
            var total = heights.Sum();
            double best = double.MaxValue, before = 0;
            var split = 0;
            for (var k = 0; k <= block.Count; k++)
            {
                var allowed = k == 0 || k == block.Count || !GetWithPrevious(block[k]);
                var tallest = Math.Max(before, total - before);
                if (allowed && tallest <= best)
                {
                    best = tallest;
                    split = k;
                }
                if (k < block.Count)
                {
                    before += heights[k];
                }
            }
            for (var i = 0; i < block.Count; i++)
            {
                _plan.Add((block[i], false, i >= split));
            }
            y += best;
            block.Clear();
        }

        foreach (UIElement child in InternalChildren)
        {
            var full = GetFullWidth(child);
            child.Measure(new Size(full ? width : _columnWidth, double.PositiveInfinity));
            if (child.Visibility == Visibility.Collapsed)
            {
                continue;
            }
            if (full)
            {
                FlushBlock();
                _plan.Add((child, true, false));
                y += child.DesiredSize.Height;
            }
            else
            {
                block.Add(child);
            }
        }
        FlushBlock();
        return new Size(width, y);
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        // Blocks and full width rows stack in order; each block's two columns start at the same height.
        double y = 0, left = 0, right = 0;
        var inBlock = false;
        foreach (var (child, full, isRight) in _plan)
        {
            var height = child.DesiredSize.Height;
            if (full)
            {
                if (inBlock)
                {
                    y += Math.Max(left, right);
                    left = right = 0;
                    inBlock = false;
                }
                child.Arrange(new Rect(0, y, finalSize.Width, height));
                y += height;
                continue;
            }
            inBlock = true;
            if (isRight)
            {
                child.Arrange(new Rect(_columnWidth + Gap, y + right, _columnWidth, height));
                right += height;
            }
            else
            {
                child.Arrange(new Rect(0, y + left, _columnWidth, height));
                left += height;
            }
        }
        return finalSize;
    }
}
