using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace MapleOverlay.Features.Common;

/// <summary>
/// Mouse wheel scrolling that moves as far as the wheel did. WPF's own moves three lines for every wheel message,
/// however small, so a touchpad or a fine wheel races and drifts. Text boxes and a closed dropdown under the pointer
/// scroll the page too, instead of stopping it or changing their value.
/// </summary>
public static class GentleScroll
{
    /// <summary>How far one wheel notch (a delta of 120) scrolls.</summary>
    internal const double PixelsPerNotch = 40;

    public static void Attach(ScrollViewer scroller)
    {
        ArgumentNullException.ThrowIfNull(scroller);
        scroller.PreviewMouseWheel += (_, e) =>
        {
            if (e.Handled || !CanMove(scroller, e.Delta) || TakenInside(scroller, e.OriginalSource as DependencyObject, e.Delta))
            {
                return;
            }
            scroller.ScrollToVerticalOffset(scroller.VerticalOffset - e.Delta * PixelsPerNotch / Mouse.MouseWheelDeltaForOneLine);
            e.Handled = true;
        };
    }

    private static bool CanMove(ScrollViewer scroller, int delta) =>
        delta > 0 ? scroller.VerticalOffset > 0 : delta < 0 && scroller.VerticalOffset < scroller.ScrollableHeight;

    // An open dropdown, or a list inside this one that can still move that way, has the wheel first.
    private static bool TakenInside(ScrollViewer outer, DependencyObject? from, int delta)
    {
        for (var at = from; at is not null && at != outer; at = Parent(at))
        {
            if (at is ComboBox { IsDropDownOpen: true } || at is ScrollViewer inner && CanMove(inner, delta))
            {
                return true;
            }
        }
        return false;
    }

    private static DependencyObject? Parent(DependencyObject child) =>
        (child is Visual ? VisualTreeHelper.GetParent(child) : null) ?? LogicalTreeHelper.GetParent(child);
}
