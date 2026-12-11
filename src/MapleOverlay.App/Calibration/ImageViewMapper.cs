using MapleOverlay.Calibration;

namespace MapleOverlay.App.Calibration;

/// <summary>
/// Converts between positions on the zoomed screenshot view (WPF units) and screenshot pixels. Boxes are
/// always whole pixels inside the image, whichever way and wherever the player drags.
/// </summary>
internal readonly record struct ImageViewMapper(int ImageWidth, int ImageHeight, double Zoom)
{
    /// <summary>The zoom at which the whole image fits into a viewport, never below a sliver or above <paramref name="maxZoom"/>.</summary>
    public static double FitZoom(int imageWidth, int imageHeight, double viewportWidth, double viewportHeight, double maxZoom = 8)
    {
        if (imageWidth <= 0 || imageHeight <= 0 || !(viewportWidth > 0) || !(viewportHeight > 0))
        {
            return 1;
        }
        return Math.Clamp(Math.Min(viewportWidth / imageWidth, viewportHeight / imageHeight), 0.05, maxZoom);
    }

    /// <summary>The view position's pixel, clamped to the image.</summary>
    public (int X, int Y) ToPixel(double viewX, double viewY) => (
        Math.Clamp((int)Math.Floor(viewX / Zoom), 0, ImageWidth - 1),
        Math.Clamp((int)Math.Floor(viewY / Zoom), 0, ImageHeight - 1));

    /// <summary>
    /// The box covering every pixel touched between a drag's start and end (both included), so a click without
    /// movement is a 1x1 box and dragging in any direction gives the same box.
    /// </summary>
    public PixelRect BoxFromDrag(double startX, double startY, double endX, double endY)
    {
        var (x1, y1) = ToPixel(startX, startY);
        var (x2, y2) = ToPixel(endX, endY);
        return new PixelRect(Math.Min(x1, x2), Math.Min(y1, y2), Math.Abs(x2 - x1) + 1, Math.Abs(y2 - y1) + 1);
    }

    /// <summary>A pixel box in view coordinates: (x, y, width, height).</summary>
    public (double X, double Y, double Width, double Height) ToView(PixelRect box) =>
        (box.X * Zoom, box.Y * Zoom, box.Width * Zoom, box.Height * Zoom);
}
