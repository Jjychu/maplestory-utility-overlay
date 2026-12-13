using System.Windows;
using System.Windows.Interop;
using System.Windows.Threading;

namespace MapleOverlay.App.Overlay;

/// <summary>Keeps the app's normal windows above the topmost overlay while they are in use, and lets the game cover them once the player clicks it.</summary>
internal static class WindowOrder
{
    /// <summary>
    /// Makes <paramref name="window"/> topmost while it is the active window (so the overlay's widgets stay underneath it) and normal
    /// when it loses focus, so clicking the game puts the game on top of it.
    /// </summary>
    public static void Track(Window window)
    {
        window.Activated += (_, _) => window.Topmost = true;
        window.Deactivated += (_, _) =>
        {
            window.Topmost = false;
            // Later: the window taking over isn't the foreground one yet.
            window.Dispatcher.BeginInvoke(() => LetForegroundCover(window), DispatcherPriority.Input);
        };
    }

    // Leaving topmost puts a window at the top of the ordinary ones, above the game that was just clicked: it has to be
    // moved behind that window as well.
    private static void LetForegroundCover(Window window)
    {
        var handle = new WindowInteropHelper(window).Handle;
        var front = NativeMethods.GetForegroundWindow();
        if (handle == IntPtr.Zero || front == IntPtr.Zero || window.IsActive)
        {
            return;
        }
        if (ShouldGoBehind(NativeMethods.GetForegroundProcessId(), Environment.ProcessId, NativeMethods.GetExtendedStyle(front)))
        {
            NativeMethods.SetWindowPos(handle, front, 0, 0, 0, 0,
                NativeMethods.SWP_NOMOVE | NativeMethods.SWP_NOSIZE | NativeMethods.SWP_NOACTIVATE);
        }
    }

    /// <summary>
    /// Not behind a window of this app (its dialogs belong in front anyway), and not behind a topmost one, which would
    /// make this window topmost again.
    /// </summary>
    internal static bool ShouldGoBehind(int? frontProcessId, int ownProcessId, int frontExtendedStyle) =>
        frontProcessId is { } front && front != ownProcessId && (frontExtendedStyle & NativeMethods.WS_EX_TOPMOST) == 0;

    /// <summary>
    /// Puts the app's topmost windows (settings in use, calibration, dialogs) back over the overlay. Showing or raising
    /// the overlay, such as when it comes back just after settings was opened, would otherwise leave its widgets on top
    /// of them until they are moved.
    /// </summary>
    public static void RaiseAboveOverlay()
    {
        if (Application.Current is not { } app || !app.Dispatcher.CheckAccess())
        {
            return;
        }
        foreach (Window window in app.Windows)
        {
            var handle = new WindowInteropHelper(window).Handle;
            if (handle != IntPtr.Zero && StaysAboveOverlay(window))
            {
                NativeMethods.SetWindowPos(handle, NativeMethods.HWND_TOPMOST, 0, 0, 0, 0,
                    NativeMethods.SWP_NOMOVE | NativeMethods.SWP_NOSIZE | NativeMethods.SWP_NOACTIVATE);
            }
        }
    }

    /// <summary>Not the overlay itself, nor the banners, flashes and debug view that draw over the game.</summary>
    internal static bool StaysAboveOverlay(Window window) =>
        window is not (OverlayWindow or Alerts.AlertWindow)
        && window is { IsVisible: true, Topmost: true, WindowState: not WindowState.Minimized };

    /// <summary>Restores, raises and activates <paramref name="window"/>.</summary>
    public static void BringToFront(Window window)
    {
        if (window.WindowState == WindowState.Minimized)
        {
            window.WindowState = WindowState.Normal;
        }
        window.Topmost = true;
        window.Activate();
    }
}
