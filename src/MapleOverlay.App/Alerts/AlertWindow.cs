using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using MapleOverlay.App.Overlay;

namespace MapleOverlay.App.Alerts;

/// <summary>
/// A transparent, always-on-top window for one alert (banner or flash). Like the overlay it never takes
/// focus (WS_EX_NOACTIVATE, WM_MOUSEACTIVATE → MA_NOACTIVATE, shown without activation), stays out of the
/// taskbar and Alt+Tab, and is click-through (WS_EX_TRANSPARENT), so the game keeps keyboard and mouse.
/// It is positioned in physical pixels with SetWindowPos.
/// </summary>
internal class AlertWindow : Window
{
    private IntPtr _hwnd;

    public AlertWindow()
    {
        WindowStyle = WindowStyle.None;
        AllowsTransparency = true;
        Background = Brushes.Transparent;
        ResizeMode = ResizeMode.NoResize;
        Topmost = true;
        ShowInTaskbar = false;
        ShowActivated = false;
        Focusable = false;
        Left = 0;
        Top = 0;
        SourceInitialized += OnSourceInitialized;
    }

    /// <summary>The window's current extended style (for tests).</summary>
    internal int ExtendedStyle => _hwnd == IntPtr.Zero ? 0 : NativeMethods.GetExtendedStyle(_hwnd);

    /// <summary>The window handle, creating it if needed (without showing the window).</summary>
    internal IntPtr EnsureHandle()
    {
        if (_hwnd == IntPtr.Zero)
        {
            new WindowInteropHelper(this).EnsureHandle();
        }
        return _hwnd;
    }

    internal double PixelScale => VisualTreeHelper.GetDpi(this).DpiScaleX;

    /// <summary>The style every alert window uses: layered, click-through, never activated, not in Alt+Tab.</summary>
    internal static int AlertStyle(int current) =>
        (current | NativeMethods.WS_EX_LAYERED | NativeMethods.WS_EX_TRANSPARENT | NativeMethods.WS_EX_NOACTIVATE |
         NativeMethods.WS_EX_TOOLWINDOW) & ~NativeMethods.WS_EX_APPWINDOW;

    /// <summary>Moves and sizes the window in physical pixels, topmost, without activating it.</summary>
    internal void PlaceInPixels(PixelRect rect)
    {
        EnsureHandle();
        NativeMethods.SetWindowPos(_hwnd, NativeMethods.HWND_TOPMOST, rect.X, rect.Y, rect.Width, rect.Height,
            NativeMethods.SWP_NOACTIVATE | NativeMethods.SWP_NOOWNERZORDER);
    }

    protected override void OnClosed(EventArgs e)
    {
        // Looping animations outlive their window unless removed (see AlertAnimations).
        AlertAnimations.Stop(Content as DependencyObject);
        base.OnClosed(e);
    }

    private void OnSourceInitialized(object? sender, EventArgs e)
    {
        _hwnd = new WindowInteropHelper(this).Handle;
        HwndSource.FromHwnd(_hwnd)?.AddHook(WndProc);
        NativeMethods.SetExtendedStyle(_hwnd, AlertStyle(NativeMethods.GetExtendedStyle(_hwnd)));
    }

    private static IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg == NativeMethods.WM_MOUSEACTIVATE)
        {
            handled = true;
            return new IntPtr(NativeMethods.MA_NOACTIVATE);
        }
        return IntPtr.Zero;
    }
}
