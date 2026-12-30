using System.Windows;

namespace MapleOverlay.Features.DamageGraph.Graph;

/// <summary>Where the windows go that belong to a graph's window.</summary>
internal static class WindowPlace
{
    /// <summary>Puts a window right of another one, or as near as the screens have room.</summary>
    public static void PlaceBeside(this Window window, Window other)
    {
        const double Gap = 4;
        window.WindowStartupLocation = WindowStartupLocation.Manual;
        var area = other.WindowState == WindowState.Normal ? new Rect(other.Left, other.Top, other.ActualWidth, other.ActualHeight) : SystemParameters.WorkArea;
        var right = SystemParameters.VirtualScreenLeft + SystemParameters.VirtualScreenWidth - window.Width;
        window.Left = other.WindowState == WindowState.Normal ? Math.Min(area.Right + Gap, right) : area.Right - window.Width;
        window.Top = area.Top;
    }
}
