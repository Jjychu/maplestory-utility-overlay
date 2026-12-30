using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Threading;

namespace MapleOverlay.Features.Common;

/// <summary>
/// A button that opens a pop-up or a menu with one click and closes it with the next. By itself such a pop-up closes on the
/// press, so that at the click of the same press it is already closed: "open it if it is closed" opened it again.
/// </summary>
public static class OpenToggle
{
    private static readonly DependencyProperty OpenedProperty = DependencyProperty.RegisterAttached("Opened", typeof(Opened), typeof(OpenToggle));

    /// <summary>For the button's click: opens the pop-up, or closes what the button opened before.</summary>
    public static void Toggle(ButtonBase button, Popup popup) => Toggle(button, popup, Popup.IsOpenProperty);

    /// <inheritdoc cref="Toggle(ButtonBase, Popup)"/>
    /// <param name="menu">May be a new one for each click.</param>
    public static void Toggle(ButtonBase button, ContextMenu menu) => Toggle(button, menu, ContextMenu.IsOpenProperty);

    /// <summary>The pop-up or menu the button has open; null if none. For tests.</summary>
    internal static DependencyObject? OpenOf(ButtonBase button) => (button.GetValue(OpenedProperty) as Opened)?.What;

    private static void Toggle(ButtonBase button, DependencyObject what, DependencyProperty isOpen)
    {
        if (button.GetValue(OpenedProperty) is not Opened opened)
        {
            button.SetValue(OpenedProperty, opened = new Opened(button));
        }
        if (!opened.Close())
        {
            opened.Open(what, isOpen);
        }
    }

    /// <summary>What a button opened last. Lives as long as the button.</summary>
    private sealed class Opened : DependencyObject
    {
        // Follows the pop-up's own IsOpen, which changes during the press; its Closed event may come after the click.
        private static readonly DependencyProperty IsOpenProperty = DependencyProperty.Register("IsOpen", typeof(bool), typeof(Opened),
            new PropertyMetadata(false, (d, e) => ((Opened)d).Changed((bool)e.NewValue)));

        private (DependencyObject What, DependencyProperty IsOpen)? _open;
        private bool _closedNow;
        private bool _closedByPress;

        public Opened(ButtonBase button)
        {
            // The button gets the press right after the pop-up closed on it. It has handled the press before this is told.
            button.AddHandler(UIElement.MouseLeftButtonDownEvent, new MouseButtonEventHandler((_, _) => _closedByPress = _closedNow), handledEventsToo: true);
        }

        public DependencyObject? What => _open?.What;

        /// <summary>False if there was nothing to close: then the click opens.</summary>
        public bool Close()
        {
            // A press can end without a click (let go elsewhere). Each press sets this anew, but a key's click has none.
            var closedByPress = _closedByPress && InputManager.Current.MostRecentInputDevice is not KeyboardDevice;
            _closedByPress = false;
            if (closedByPress)
            {
                return true;
            }
            if (_open is not var (what, isOpen))
            {
                return false;
            }
            what.SetCurrentValue(isOpen, false);
            return true;
        }

        public void Open(DependencyObject what, DependencyProperty isOpen)
        {
            what.SetCurrentValue(isOpen, true);
            _open = (bool)what.GetValue(isOpen) ? (what, isOpen) : null; // a popup doesn't open on a page that isn't loaded
            BindingOperations.SetBinding(this, IsOpenProperty, new Binding { Source = what, Path = new PropertyPath(isOpen), Mode = BindingMode.OneWay });
        }

        private void Changed(bool open)
        {
            if (!open)
            {
                _open = null;
                _closedNow = true;
                Dispatcher.BeginInvoke(DispatcherPriority.Send, () => _closedNow = false); // once this press has been dealt with
            }
        }
    }
}
