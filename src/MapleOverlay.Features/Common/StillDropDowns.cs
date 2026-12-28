using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace MapleOverlay.Features.Common;

/// <summary>
/// Keeps an open dropdown where it is while the pointer moves over it. WPF focuses the row under the pointer, and a
/// focused row asks to be brought into view, so pointing at a half-shown row scrolled the list. The wheel, the scroll
/// bar and the arrow keys still scroll it.
/// </summary>
public static class StillDropDowns
{
    private static bool _registered;

    /// <summary>Whether a row is being pointed at rather than reached with the keys. Replaced by tests.</summary>
    internal static Func<UIElement, bool> PointedAt { get; set; } = IsPointedAt;

    /// <summary>For every dropdown in the app; calling it again does nothing.</summary>
    public static void Register()
    {
        if (_registered)
        {
            return;
        }
        _registered = true;
        EventManager.RegisterClassHandler(typeof(ComboBoxItem), FrameworkElement.RequestBringIntoViewEvent,
            new RequestBringIntoViewEventHandler((sender, e) => e.Handled |= PointedAt((UIElement)sender)));
    }

    private static bool IsPointedAt(UIElement row) =>
        row.IsMouseOver && InputManager.Current.MostRecentInputDevice is not KeyboardDevice;
}
