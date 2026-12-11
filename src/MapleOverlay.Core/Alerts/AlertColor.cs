using System.Globalization;

namespace MapleOverlay.Core.Alerts;

/// <summary>An opaque RGB colour for an alert (e.g. the glow around a quickslot cell), stored as <c>#RRGGBB</c> in settings.</summary>
public readonly record struct AlertColor(byte R, byte G, byte B)
{
    /// <summary>The default glow colour: a warm gold that stands out against most skill icons.</summary>
    public static AlertColor DefaultGlow { get; } = new(0xFF, 0xD5, 0x4A);

    /// <summary>The colour as <c>#RRGGBB</c>.</summary>
    public string ToHex() => $"#{R:X2}{G:X2}{B:X2}";

    public override string ToString() => ToHex();

    /// <summary>Reads <c>#RRGGBB</c> or <c>RRGGBB</c> (case-insensitive, surrounding spaces ignored).</summary>
    public static bool TryParse(string? text, out AlertColor color)
    {
        color = default;
        var s = text?.Trim();
        if (string.IsNullOrEmpty(s))
        {
            return false;
        }
        if (s[0] == '#')
        {
            s = s[1..];
        }
        if (s.Length != 6 || !int.TryParse(s, NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out var rgb))
        {
            return false;
        }
        color = new AlertColor((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb);
        return true;
    }

    /// <summary><see cref="TryParse"/>, or <paramref name="fallback"/> when the text isn't a colour.</summary>
    public static AlertColor ParseOr(string? text, AlertColor fallback) => TryParse(text, out var color) ? color : fallback;
}
