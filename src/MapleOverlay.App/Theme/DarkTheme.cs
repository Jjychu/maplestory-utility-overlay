using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;

namespace MapleOverlay.App.Theme;

/// <summary>Gives every ordinary window (also the features' own) the theme and, unless the theme is light, a dark title bar.</summary>
internal static class DarkTheme
{
    private static bool _registered;

    public static void Register()
    {
        if (_registered)
        {
            return;
        }
        _registered = true;
        EventManager.RegisterClassHandler(typeof(Window), FrameworkElement.LoadedEvent, new RoutedEventHandler(OnLoaded));
    }

    /// <summary>Applies the look to one window now, before it is shown (avoids a white flash).</summary>
    public static void Apply(Window window)
    {
        ArgumentNullException.ThrowIfNull(window);
        // The overlay, banner, glow and debug windows are see-through and draw everything themselves.
        if (window.AllowsTransparency)
        {
            return;
        }
        window.SetResourceReference(FrameworkElement.StyleProperty, "DarkWindow");
    }

    private static void OnLoaded(object sender, RoutedEventArgs e)
    {
        if (sender is not Window window || window.AllowsTransparency)
        {
            return;
        }
        Apply(window);
        var handle = new WindowInteropHelper(window).Handle;
        if (handle != IntPtr.Zero)
        {
            var on = AppTheme.IsLight ? 0 : 1;
            _ = DwmSetWindowAttribute(handle, 20 /* DWMWA_USE_IMMERSIVE_DARK_MODE */, ref on, sizeof(int));
        }
    }

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);
}
