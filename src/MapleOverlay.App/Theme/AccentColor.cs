using System.Windows;
using System.Windows.Media;
using MapleOverlay.Core.Alerts;

namespace MapleOverlay.App.Theme;

/// <summary>
/// The app's highlight colour (orange unless the player picks another): switches, selected buttons and the like.
/// Setting it replaces the theme's accent brushes, so open windows change at once. UI thread only, apart from reading.
/// </summary>
internal static class AccentColor
{
    public const string Default = "#F28C28";

    private static readonly Color DarkText = Color.FromRgb(0x1A, 0x12, 0x05);

    public static Color Color { get; private set; } = Parse(Default);

    public static SolidColorBrush Brush { get; private set; } = Frozen(Parse(Default));

    /// <summary>The faint fill behind a selected row.</summary>
    public static SolidColorBrush SoftBrush { get; private set; } = Frozen(Color.FromRgb(0x33, 0x29, 0x1F));

    public static event Action? Changed;

    /// <summary>The theme's accent brushes for a colour, by resource key.</summary>
    public static IReadOnlyDictionary<string, Color> Shades(string? hex)
    {
        var color = Parse(hex);
        var card = AppTheme.Card;
        // The dark theme's own hand-picked shades for its orange.
        var standard = color == Parse(Default) && AppTheme.Kind == ThemeKind.Dark;
        var light = AppTheme.IsLight;
        // Better dark: the orange default stands for the theme's own lime, with teal for selected things.
        if (color == Parse(Default) && AppTheme.Kind == ThemeKind.BetterDark)
        {
            return new Dictionary<string, Color>
            {
                ["Theme.Accent"] = Color.FromRgb(0xC9, 0xF2, 0x5E),
                ["Theme.AccentText"] = Color.FromRgb(0x12, 0x17, 0x0A),
                ["Theme.AccentSoft"] = Color.FromRgb(0x15, 0x32, 0x38),
                ["Theme.AccentLine"] = Color.FromRgb(0x2D, 0x6A, 0x70),
                ["Theme.AccentBright"] = Color.FromRgb(0x7F, 0xE3, 0xDA),
            };
        }
        return new Dictionary<string, Color>
        {
            ["Theme.Accent"] = color,
            ["Theme.AccentText"] = Contrast(color, DarkText) >= Contrast(color, Colors.White) ? DarkText : Colors.White,
            ["Theme.AccentSoft"] = standard ? Color.FromRgb(0x33, 0x29, 0x1F) : Mix(card, color, light ? 0.2 : 0.12),
            ["Theme.AccentLine"] = standard ? Color.FromRgb(0x8A, 0x5A, 0x2A) : Mix(card, color, 0.5),
            // Text on the soft fill: lighter than the accent on dark looks, darker on the light one.
            ["Theme.AccentBright"] = standard ? Color.FromRgb(0xFF, 0xB3, 0x66)
                : light ? Mix(color, Colors.Black, 0.4) : Mix(color, Colors.White, 0.35),
        };
    }

    public static void Apply(string? hex)
    {
        var shades = Shades(hex);
        Color = shades["Theme.Accent"];
        Brush = Frozen(Color);
        SoftBrush = Frozen(shades["Theme.AccentSoft"]);
        if (Application.Current is { } app && app.Dispatcher.CheckAccess())
        {
            foreach (var (key, shade) in shades)
            {
                app.Resources[key] = Frozen(shade);
            }
        }
        Changed?.Invoke();
    }

    private static Color Parse(string? hex)
    {
        if (!AlertColor.TryParse(hex, out var parsed))
        {
            AlertColor.TryParse(Default, out parsed);
        }
        return Color.FromRgb(parsed.R, parsed.G, parsed.B);
    }

    private static Color Mix(Color from, Color to, double share) => Color.FromRgb(
        (byte)Math.Round(from.R + ((to.R - from.R) * share)),
        (byte)Math.Round(from.G + ((to.G - from.G) * share)),
        (byte)Math.Round(from.B + ((to.B - from.B) * share)));

    // Contrast ratio as in the accessibility guidelines.
    private static double Contrast(Color a, Color b)
    {
        static double Channel(byte value)
        {
            var c = value / 255.0;
            return c <= 0.04045 ? c / 12.92 : Math.Pow((c + 0.055) / 1.055, 2.4);
        }
        static double Luminance(Color c) => (0.2126 * Channel(c.R)) + (0.7152 * Channel(c.G)) + (0.0722 * Channel(c.B));
        var (high, low) = (Math.Max(Luminance(a), Luminance(b)), Math.Min(Luminance(a), Luminance(b)));
        return (high + 0.05) / (low + 0.05);
    }

    private static SolidColorBrush Frozen(Color color)
    {
        var brush = new SolidColorBrush(color);
        brush.Freeze();
        return brush;
    }
}
