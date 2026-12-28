using MapleOverlay.Core;

namespace MapleOverlay.Features.Common;

/// <summary>
/// Prepares the player's calibrated icon template for the widget (display only; the saved template and detection are
/// untouched). The template is already cropped at exactly the calibrated icon size (the wizard places a fixed-size box),
/// so nothing is cropped here: the image is used as given, and only the tile's rounded corners are made transparent
/// (radius about 10% of the size, soft 1 px edge), so the dark corner pixels of the game's tile don't show.
/// </summary>
public static class IconTrimmer
{
    private const double CornerRadiusFraction = 0.1;
    private const int MinSize = 4;

    /// <summary>A copy of <paramref name="source"/> at the same size with the rounded corners cut away, or <paramref name="source"/> itself when it is unusable or tiny.</summary>
    public static TemplateImageData Mask(TemplateImageData source)
    {
        ArgumentNullException.ThrowIfNull(source);
        int w = source.Width, h = source.Height;
        if (w < MinSize || h < MinSize || source.Bgra.Length < (long)w * h * 4)
        {
            return source;
        }
        var result = source.Bgra.Span[..(w * h * 4)].ToArray();
        ApplyCornerMask(result, w, h);
        return new TemplateImageData(w, h, result);
    }

    /// <summary>A black copy of the icon's shape (alpha scaled by <paramref name="opacity"/>), used as the darkening cover.</summary>
    public static TemplateImageData Silhouette(TemplateImageData icon, double opacity)
    {
        ArgumentNullException.ThrowIfNull(icon);
        var src = icon.Bgra.Span;
        var result = new byte[icon.Width * icon.Height * 4];
        for (var i = 0; i < icon.Width * icon.Height; i++)
        {
            result[i * 4 + 3] = (byte)Math.Round(src[i * 4 + 3] * Math.Clamp(opacity, 0, 1));
        }
        return new TemplateImageData(icon.Width, icon.Height, result);
    }

    /// <summary>Fades everything outside a rounded rectangle (whatever its colour) to transparent, with a soft 1 px edge.</summary>
    private static void ApplyCornerMask(byte[] bgra, int w, int h)
    {
        var r = Math.Max(1.5, Math.Min(w, h) * CornerRadiusFraction);
        for (var y = 0; y < h; y++)
        {
            for (var x = 0; x < w; x++)
            {
                var cx = x + 0.5 < r ? r : x + 0.5 > w - r ? w - r : x + 0.5;
                var cy = y + 0.5 < r ? r : y + 0.5 > h - r ? h - r : y + 0.5;
                var dx = x + 0.5 - cx;
                var dy = y + 0.5 - cy;
                var coverage = Math.Clamp(r - Math.Sqrt(dx * dx + dy * dy) + 0.5, 0, 1);
                if (coverage < 1)
                {
                    var i = (y * w + x) * 4 + 3;
                    bgra[i] = (byte)Math.Round(bgra[i] * coverage);
                }
            }
        }
    }
}
