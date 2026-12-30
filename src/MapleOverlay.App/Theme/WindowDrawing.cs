using System.Diagnostics;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using Microsoft.Win32;

namespace MapleOverlay.App.Theme;

/// <summary>
/// After the PC was asleep, WPF can have lost the graphics card for good: a window opened from then on stays blank and
/// white. So once it woke, every ordinary window, open or opened later, is drawn by the processor until the app is started
/// again. The see-through windows over the game are left alone, as their glows would cost too much that way.
/// </summary>
internal static class WindowDrawing
{
    private static bool _registered;

    /// <summary>The PC was asleep since the app started.</summary>
    internal static bool Woke { get; private set; }

    public static void Register(Application app)
    {
        if (_registered)
        {
            return;
        }
        _registered = true;
        EventManager.RegisterClassHandler(typeof(Window), FrameworkElement.LoadedEvent, new RoutedEventHandler((sender, _) =>
        {
            if (Woke)
            {
                DrawWithoutCard((Window)sender);
            }
        }));
        PowerModeChangedEventHandler onPower = (_, e) =>
        {
            if (e.Mode == PowerModes.Resume)
            {
                app.Dispatcher.BeginInvoke(() => OnWoke(app.Windows.OfType<Window>()));
            }
        };
        SystemEvents.PowerModeChanged += onPower; // holds on to its handler until it is taken off
        app.Exit += (_, _) => SystemEvents.PowerModeChanged -= onPower;
    }

    internal static void OnWoke(IEnumerable<Window> windows)
    {
        Woke = true;
        Trace.TraceInformation($"The PC woke up (graphics tier {RenderCapability.Tier >> 16}): windows are drawn without the graphics card from now on");
        foreach (var window in windows)
        {
            DrawWithoutCard(window);
        }
    }

    /// <summary>For tests, as a restart of the app.</summary>
    internal static void Forget() => Woke = false;

    private static void DrawWithoutCard(Window window)
    {
        if (!window.AllowsTransparency && PresentationSource.FromVisual(window) is HwndSource { CompositionTarget: { } target })
        {
            target.RenderMode = RenderMode.SoftwareOnly;
            window.InvalidateVisual();
        }
    }
}
