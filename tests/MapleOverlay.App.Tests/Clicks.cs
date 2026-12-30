using System.Windows;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Threading;
using MapleOverlay.Features.Common;

namespace MapleOverlay.App.Tests;

/// <summary>Clicks on a button that opens something, as the mouse does them: the press first closes what is open.</summary>
internal static class Clicks
{
    /// <summary>
    /// Set MAPLEOVERLAY_LIVE_CLICKS=1 to give WPF whole clicks (<see cref="WindowMouse"/>). Each window then shows for a moment
    /// under the pointer, which has to be left alone. Without it the events of a click are raised in the order they were seen in there.
    /// </summary>
    private static bool Live => Environment.GetEnvironmentVariable("MAPLEOVERLAY_LIVE_CLICKS") == "1";

    /// <summary>The first click opens, the second closes, and so on; nothing opens again by itself.</summary>
    /// <param name="button">Asked for each click, as some buttons are made anew.</param>
    public static void Toggle(Window window, Func<ButtonBase> button, Func<bool> isOpen)
    {
        if (!window.IsVisible)
        {
            (window.WindowStartupLocation, window.Left, window.Top, window.ShowInTaskbar, window.ShowActivated) = (WindowStartupLocation.Manual, -4000, 0, false, false);
            window.Show();
        }
        Wait();
        Assert.False(isOpen());
        foreach (var open in new[] { true, false, true, false })
        {
            Click(button());
            Assert.Equal(open, isOpen());
            Wait();
            Assert.Equal(open, isOpen());
        }
        // Enter and Space have a click without a press.
        foreach (var open in new[] { true, false })
        {
            Key(button());
            Assert.Equal(open, isOpen());
        }
        Wait();
    }

    /// <summary>For a button whose menu or popup is made by <see cref="OpenToggle"/>.</summary>
    public static void Toggle(Window window, Func<ButtonBase> button) => Toggle(window, button, () => OpenToggle.OpenOf(button()) is not null);

    public static void Click(ButtonBase button)
    {
        if (Live)
        {
            WindowMouse.Click(button);
            return;
        }
        Press(button);
        button.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
    }

    public static void Press(ButtonBase button)
    {
        UsedLast(System.Windows.Input.Mouse.PrimaryDevice);
        button.RaiseEvent(Mouse(System.Windows.Input.Mouse.PreviewMouseDownEvent));
        switch (OpenToggle.OpenOf(button))
        {
            case Popup popup:
                popup.IsOpen = false;
                break;
            case System.Windows.Controls.ContextMenu menu:
                menu.IsOpen = false;
                break;
        }
        button.RaiseEvent(Mouse(System.Windows.Input.Mouse.MouseDownEvent));
    }

    /// <summary>A click with a key, which has no press of the mouse.</summary>
    public static void Key(ButtonBase button)
    {
        // Where a real key goes depends on which window is active; what counts here is that the keyboard was used last.
        UsedLast(Keyboard.PrimaryDevice);
        button.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
    }

    public static void Wait() => Dispatcher.CurrentDispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);

    private static void UsedLast(InputDevice device) =>
        typeof(InputManager).GetProperty(nameof(InputManager.MostRecentInputDevice))!.GetSetMethod(nonPublic: true)!.Invoke(InputManager.Current, [device]);

    private static MouseButtonEventArgs Mouse(RoutedEvent what) => new(System.Windows.Input.Mouse.PrimaryDevice, 0, MouseButton.Left) { RoutedEvent = what };
}
