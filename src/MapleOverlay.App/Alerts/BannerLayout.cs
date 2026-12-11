using MapleOverlay.App.Overlay;
using MapleOverlay.Core.Alerts;

namespace MapleOverlay.App.Alerts;

/// <summary>Works out where a banner of a given size goes inside the game area, in physical pixels.</summary>
internal static class BannerLayout
{
    /// <summary>Gap between the banner and the edge of the area, in pixels at 100 % scale.</summary>
    public const int Margin = 24;

    public static PixelPoint Position(PixelRect area, int width, int height, BannerPlacement placement, double scale = 1)
    {
        var margin = (int)Math.Round(Margin * (double.IsFinite(scale) && scale > 0 ? scale : 1));
        var (column, row) = placement switch
        {
            BannerPlacement.TopLeft => (0, 0),
            BannerPlacement.TopCenter => (1, 0),
            BannerPlacement.TopRight => (2, 0),
            BannerPlacement.MiddleLeft => (0, 1),
            BannerPlacement.Center => (1, 1),
            BannerPlacement.MiddleRight => (2, 1),
            BannerPlacement.BottomLeft => (0, 2),
            BannerPlacement.BottomCenter => (1, 2),
            BannerPlacement.BottomRight => (2, 2),
            _ => (1, 0),
        };
        var x = Axis(area.X, area.Width, width, column, margin);
        var y = Axis(area.Y, area.Height, height, row, margin);
        return new PixelPoint(x, y);
    }

    // 0 = near edge, 1 = centered, 2 = far edge. Never starts left/above the area, even if the banner is larger.
    private static int Axis(int origin, int available, int size, int slot, int margin)
    {
        var offset = slot switch
        {
            0 => margin,
            1 => (available - size) / 2,
            _ => available - size - margin,
        };
        return origin + Math.Max(0, offset);
    }
}
