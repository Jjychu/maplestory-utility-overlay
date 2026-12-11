using MapleOverlay.Core;

namespace MapleOverlay.Features.Fatal;

/// <summary>
/// Prepares the player's calibrated icon template for the widget: crops the dark margin a loosely drawn calibration
/// box leaves around the icon and makes the near-black corner pixels transparent (rounded-corner mask), so only the
/// icon's own golden frame shows. Display only; the saved template and detection are untouched.
/// </summary>
public static class IconTrimmer
{
    private const int MinSize = 8;
    private const byte BrightThreshold = 48;
    private const byte MinAlpha = 32;
    private const double LineFraction = 0.2;
    private const double MaxTrimFraction = 0.4;
    private const double CornerRadiusFraction = 0.12;

    /// <summary>The trimmed, corner-masked copy of <paramref name="source"/>, or <paramref name="source"/> itself when it is unusable, tiny, all dark, or the trim would remove too much.</summary>
    public static TemplateImageData Trim(TemplateImageData source)
    {
        ArgumentNullException.ThrowIfNull(source);
        int w = source.Width, h = source.Height;
        if (w < MinSize || h < MinSize || source.Bgra.Length < (long)w * h * 4)
        {
            return source;
        }
        var src = source.Bgra.Span;

        // A row/column belongs to the icon when enough of its pixels are bright and opaque.
        var rowCount = new int[h];
        var colCount = new int[w];
        for (var y = 0; y < h; y++)
        {
            for (var x = 0; x < w; x++)
            {
                if (IsContent(src, (y * w + x) * 4))
                {
                    rowCount[y]++;
                    colCount[x]++;
                }
            }
        }
        var top = FirstAtLeast(rowCount, (int)Math.Ceiling(w * LineFraction), false);
        var bottom = FirstAtLeast(rowCount, (int)Math.Ceiling(w * LineFraction), true);
        var left = FirstAtLeast(colCount, (int)Math.Ceiling(h * LineFraction), false);
        var right = FirstAtLeast(colCount, (int)Math.Ceiling(h * LineFraction), true);
        if (top < 0 || left < 0 || bottom < top || right < left)
        {
            return source; // all dark
        }

        int nw = right - left + 1, nh = bottom - top + 1;
        if (nw < w * (1 - MaxTrimFraction) || nh < h * (1 - MaxTrimFraction) || nw < MinSize || nh < MinSize)
        {
            return source; // would cut away too much: not a margin
        }

        var result = new byte[nw * nh * 4];
        for (var y = 0; y < nh; y++)
        {
            src.Slice(((top + y) * w + left) * 4, nw * 4).CopyTo(result.AsSpan(y * nw * 4, nw * 4));
        }
        ApplyCornerMask(result, nw, nh);
        return new TemplateImageData(nw, nh, result);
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

    private static bool IsContent(ReadOnlySpan<byte> px, int i) =>
        px[i + 3] >= MinAlpha && Math.Max(px[i], Math.Max(px[i + 1], px[i + 2])) > BrightThreshold;

    private static int FirstAtLeast(int[] counts, int min, bool fromEnd)
    {
        if (fromEnd)
        {
            for (var i = counts.Length - 1; i >= 0; i--)
            {
                if (counts[i] >= min) { return i; }
            }
        }
        else
        {
            for (var i = 0; i < counts.Length; i++)
            {
                if (counts[i] >= min) { return i; }
            }
        }
        return -1;
    }

    /// <summary>Fades out dark pixels outside a rounded rectangle; bright pixels (the golden frame) are kept.</summary>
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
                if (coverage >= 1)
                {
                    continue;
                }
                var i = (y * w + x) * 4;
                if (Math.Max(bgra[i], Math.Max(bgra[i + 1], bgra[i + 2])) <= BrightThreshold)
                {
                    bgra[i + 3] = (byte)Math.Round(bgra[i + 3] * coverage);
                }
            }
        }
    }
}
