using MapleOverlay.Core;
using MapleOverlay.Core.Alerts;

namespace MapleOverlay.App.Alerts;

/// <summary>A glow colour that goes with an icon: its most common strong colour.</summary>
internal static class IconColor
{
    /// <summary>The least saturation the colour gets, so it shows as a glow.</summary>
    private const double MinSaturation = 0.7;

    /// <summary>A pixel paler or darker than this is background, outline or text, not one of the icon's colours.</summary>
    private const double MinPixelSaturation = 0.25;
    private const double MinPixelValue = 0.25;

    /// <summary>With a smaller share of coloured pixels the icon counts as grey.</summary>
    private const double MinColouredShare = 0.03;

    /// <summary>Hues this far either side count as the same colour, in degrees.</summary>
    private const int Reach = 15;

    /// <summary>The hue most of the icon's coloured pixels share, stronger ones counting more, at full brightness and well saturated; white for a grey icon, null without one.</summary>
    public static AlertColor? Of(TemplateImageData? icon)
    {
        if (icon is null || icon.Width <= 0 || icon.Height <= 0 || icon.Bgra.Length < icon.Width * icon.Height * 4)
        {
            return null;
        }
        var pixels = icon.Bgra.Span;
        var weights = new double[360];
        var saturations = new double[360];
        var (coloured, counted) = (0, 0);
        for (var at = 0; at < icon.Width * icon.Height; at++)
        {
            if (IsTrim(at % icon.Width, at / icon.Width, icon.Width, icon.Height))
            {
                continue;
            }
            counted++;
            var i = at * 4;
            var (hue, saturation, value) = ColorPicker.ToHsv(pixels[i + 2], pixels[i + 1], pixels[i]);
            if (saturation < MinPixelSaturation || value < MinPixelValue)
            {
                continue;
            }
            coloured++;
            var bin = (int)Math.Round(hue) % 360;
            weights[bin] += saturation * value;
            saturations[bin] += saturation * saturation * value;
        }
        if (coloured < counted * MinColouredShare)
        {
            return new AlertColor(255, 255, 255);
        }

        var (best, most) = (0, 0.0);
        for (var center = 0; center < 360; center++)
        {
            // Nearer hues count more, so the centre lands on the colour itself.
            var sum = 0.0;
            for (var d = -Reach; d <= Reach; d++)
            {
                sum += weights[(center + d + 360) % 360] * (Reach + 1 - Math.Abs(d));
            }
            if (sum > most)
            {
                (best, most) = (center, sum);
            }
        }
        var (weight, strength) = (0.0, 0.0);
        for (var d = -Reach; d <= Reach; d++)
        {
            weight += weights[(best + d + 360) % 360];
            strength += saturations[(best + d + 360) % 360];
        }
        var (r, g, b) = ColorPicker.FromHsv(best, Math.Max(strength / weight, MinSaturation), 1);
        return new AlertColor(r, g, b);
    }

    /// <summary>
    /// The game's own frame and the badge in the bottom right corner: the same cyan on every skill of a kind, and enough
    /// of it to outweigh the picture.
    /// </summary>
    private static bool IsTrim(int x, int y, int width, int height)
    {
        var (left, top) = (width / 8, height / 8);
        return x < left || y < top || x >= width - left || y >= height - top
            || (x >= width * 5 / 8 && y >= height * 5 / 8);
    }
}
