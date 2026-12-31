using System.Windows.Media;
using System.Windows.Media.Imaging;
using MapleOverlay.Core;

namespace MapleOverlay.Features.Common;

/// <summary>A captured icon as the app shows it: with its rounded corners cut away, so what was behind them doesn't show.</summary>
public static class IconBitmap
{
    /// <summary>The icon's alpha is not used: a captured picture's can be anything.</summary>
    public static BitmapSource From(TemplateImageData icon)
    {
        ArgumentNullException.ThrowIfNull(icon);
        var opaque = icon.Bgra.Span[..(icon.Width * icon.Height * 4)].ToArray();
        for (var i = 3; i < opaque.Length; i += 4)
        {
            opaque[i] = 255;
        }
        var rounded = IconTrimmer.Mask(new TemplateImageData(icon.Width, icon.Height, opaque));
        var bitmap = BitmapSource.Create(icon.Width, icon.Height, 96, 96, PixelFormats.Bgra32, null, rounded.Bgra.ToArray(), icon.Width * 4);
        bitmap.Freeze();
        return bitmap;
    }
}
