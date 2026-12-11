using System.Windows.Media;
using System.Windows.Media.Imaging;
using MapleOverlay.Calibration;

namespace MapleOverlay.App.Calibration;

internal static class BitmapConversion
{
    /// <summary>Shows a screenshot in WPF. Alpha is ignored (Bgr32), so the game's rounded window corners don't look transparent.</summary>
    public static BitmapSource ToBitmapSource(TemplateImage image)
    {
        ArgumentNullException.ThrowIfNull(image);
        var bitmap = BitmapSource.Create(
            image.Width, image.Height, 96, 96, PixelFormats.Bgr32, null,
            image.Pixels.ToArray(), image.Width * TemplateImage.BytesPerPixel);
        bitmap.Freeze();
        return bitmap;
    }
}
