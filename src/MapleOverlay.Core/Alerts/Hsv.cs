namespace MapleOverlay.Core.Alerts;

/// <summary>Colours as hue (0 to 360), saturation and value (0 to 1).</summary>
public static class Hsv
{
    public static (byte R, byte G, byte B) FromHsv(double hue, double saturation, double value)
    {
        double Channel(double n)
        {
            var k = (n + hue / 60) % 6;
            return value - value * saturation * Math.Max(0, Math.Min(k, Math.Min(4 - k, 1)));
        }
        return ((byte)Math.Round(Channel(5) * 255), (byte)Math.Round(Channel(3) * 255), (byte)Math.Round(Channel(1) * 255));
    }

    public static (double Hue, double Saturation, double Value) ToHsv(byte red, byte green, byte blue)
    {
        double r = red / 255.0, g = green / 255.0, b = blue / 255.0;
        var max = Math.Max(r, Math.Max(g, b));
        var span = max - Math.Min(r, Math.Min(g, b));
        var hue = span == 0 ? 0
            : max == r ? 60 * (((g - b) / span + 6) % 6)
            : max == g ? 60 * ((b - r) / span + 2)
            : 60 * ((r - g) / span + 4);
        return (hue, max == 0 ? 0 : span / max, max);
    }
}
