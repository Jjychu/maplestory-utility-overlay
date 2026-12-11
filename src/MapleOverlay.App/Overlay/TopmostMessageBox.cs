using System.Windows;
using System.Windows.Interop;

namespace MapleOverlay.App.Overlay;

/// <summary>
/// Message boxes that always land in front of the topmost overlay and the game (MB_TOPMOST | MB_SETFOREGROUND),
/// so a prompt shown while the game is full screen can be seen and answered without alt-tabbing.
/// </summary>
internal static class TopmostMessageBox
{
    /// <summary>The Win32 MessageBox flags for a WPF button and icon choice, plus the always-in-front flags.</summary>
    internal static uint Flags(MessageBoxButton buttons, MessageBoxImage image) =>
        (uint)buttons | (uint)image | NativeMethods.MB_TOPMOST | NativeMethods.MB_SETFOREGROUND;

    /// <summary>Maps a Win32 MessageBox return code to the WPF result.</summary>
    internal static MessageBoxResult ToResult(int code) => code switch
    {
        1 => MessageBoxResult.OK,
        2 => MessageBoxResult.Cancel,
        6 => MessageBoxResult.Yes,
        7 => MessageBoxResult.No,
        _ => MessageBoxResult.None,
    };

    /// <summary>Shows the box (blocking), in front of everything; <paramref name="owner"/> is optional.</summary>
    public static MessageBoxResult Show(
        string text, string caption, MessageBoxButton buttons, MessageBoxImage image, Window? owner = null)
    {
        var hwnd = owner is null ? IntPtr.Zero : new WindowInteropHelper(owner).Handle;
        return ToResult(NativeMethods.MessageBox(hwnd, text, caption, Flags(buttons, image)));
    }
}

/// <summary>Keeps the app's normal windows above the topmost overlay.</summary>
internal static class WindowOrder
{
    /// <summary>Restores, raises and activates <paramref name="window"/>; it stays topmost so the overlay can't cover it.</summary>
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
