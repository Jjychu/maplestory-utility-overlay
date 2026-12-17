using System.Windows;
using System.Windows.Media;

namespace MapleOverlay.App.Theme;

/// <summary>The looks the app's windows can have. Saved by name in the "appearance" section.</summary>
internal enum ThemeKind
{
    Dark,
    MapleLight,
    MapleDark,
}

/// <summary>
/// Switches the app's look: replaces the theme's colour brushes and, for the MapleStory looks, adds the styles that
/// draw the game-like frame, tabs and buttons (Theme/MapleStyles.xaml) over the base ones in Theme.xaml.
/// Drawn in XAML only; no game art. UI thread only, apart from reading.
/// </summary>
internal static class AppTheme
{
    private static readonly Uri MapleStylesUri = new("/MapleOverlay;component/Theme/MapleStyles.xaml", UriKind.Relative);
    private static ResourceDictionary? _mapleStyles;

    public static ThemeKind Kind { get; private set; } = ThemeKind.Dark;

    /// <summary>The card colour of the look in use: accent shades are mixed against it.</summary>
    public static Color Card => Palette(Kind)["Theme.Card"];

    public static bool IsLight => Kind == ThemeKind.MapleLight;

    public static event Action? Changed;

    public static IReadOnlyList<(ThemeKind Kind, string Name)> Choices { get; } =
    [
        (ThemeKind.Dark, "Dark"),
        (ThemeKind.MapleLight, "MapleStory light"),
        (ThemeKind.MapleDark, "MapleStory dark"),
    ];

    /// <summary>A saved name as a look; anything unknown is <see cref="ThemeKind.Dark"/>.</summary>
    public static ThemeKind Parse(string? name) =>
        Enum.TryParse<ThemeKind>(name, ignoreCase: true, out var kind) && Enum.IsDefined(kind) ? kind : ThemeKind.Dark;

    /// <summary>The colour brushes of a look, by resource key. Every look has the same keys.</summary>
    public static IReadOnlyDictionary<string, Color> Palette(ThemeKind kind) => kind switch
    {
        ThemeKind.MapleLight => new Dictionary<string, Color>
        {
            ["Theme.Frame"] = Hex("#2E3033"),
            ["Theme.Title"] = Hex("#DDEB3C"),
            ["Theme.Bg"] = Hex("#E9E9E9"),
            ["Theme.Panel"] = Hex("#2E3033"),
            ["Theme.Card"] = Hex("#F4F4F4"),
            ["Theme.Line"] = Hex("#CDCDCD"),
            ["Theme.Control"] = Hex("#A3A6AB"),
            ["Theme.Hover"] = Hex("#DCDCDC"),
            ["Theme.Text"] = Hex("#2C2E31"),
            ["Theme.Muted"] = Hex("#74787D"),
            ["Theme.ButtonMuted"] = Hex("#C9CCD0"),
            ["Theme.Warn"] = Hex("#A66A00"),
            ["Theme.Ok"] = Hex("#2C8A55"),
            ["Theme.Danger"] = Hex("#EBC0BC"),
            ["Theme.DangerText"] = Hex("#B3261E"),
        },
        ThemeKind.MapleDark => new Dictionary<string, Color>
        {
            ["Theme.Frame"] = Hex("#34373B"),
            ["Theme.Title"] = Hex("#DDEB3C"),
            ["Theme.Bg"] = Hex("#222427"),
            ["Theme.Panel"] = Hex("#34373B"),
            ["Theme.Card"] = Hex("#2C2F33"),
            ["Theme.Line"] = Hex("#44484E"),
            ["Theme.Control"] = Hex("#5C6067"),
            ["Theme.Hover"] = Hex("#383C41"),
            ["Theme.Text"] = Hex("#EDEDED"),
            ["Theme.Muted"] = Hex("#A7ABB1"),
            ["Theme.ButtonMuted"] = Hex("#C9CCD0"),
            ["Theme.Warn"] = Hex("#F2B53C"),
            ["Theme.Ok"] = Hex("#4CC38A"),
            ["Theme.Danger"] = Hex("#7A2E2A"),
            ["Theme.DangerText"] = Hex("#FF8A80"),
        },
        _ => new Dictionary<string, Color>
        {
            ["Theme.Frame"] = Hex("#17191E"),
            ["Theme.Title"] = Hex("#E8E9EC"),
            ["Theme.Bg"] = Hex("#17191E"),
            ["Theme.Panel"] = Hex("#1E2128"),
            ["Theme.Card"] = Hex("#22262E"),
            ["Theme.Line"] = Hex("#343842"),
            ["Theme.Control"] = Hex("#4A4F5B"),
            ["Theme.Hover"] = Hex("#2C313B"),
            ["Theme.Text"] = Hex("#E8E9EC"),
            ["Theme.Muted"] = Hex("#A2A8B5"),
            ["Theme.ButtonMuted"] = Hex("#A2A8B5"),
            ["Theme.Warn"] = Hex("#F2B53C"),
            ["Theme.Ok"] = Hex("#4CC38A"),
            ["Theme.Danger"] = Hex("#7A2E2A"),
            ["Theme.DangerText"] = Hex("#FF8A80"),
        },
    };

    /// <summary>Uses <paramref name="kind"/> from now on; windows already open follow where they refer to the theme dynamically.</summary>
    public static void Apply(ThemeKind kind, string? accent)
    {
        Kind = kind;
        if (Application.Current is { } app && app.Dispatcher.CheckAccess())
        {
            foreach (var (key, color) in Palette(kind))
            {
                var brush = new SolidColorBrush(color);
                brush.Freeze();
                app.Resources[key] = brush;
            }
            var merged = app.Resources.MergedDictionaries;
            _mapleStyles ??= new ResourceDictionary { Source = MapleStylesUri };
            var wantMaple = kind != ThemeKind.Dark;
            if (wantMaple && !merged.Contains(_mapleStyles))
            {
                merged.Add(_mapleStyles);
            }
            else if (!wantMaple)
            {
                merged.Remove(_mapleStyles);
            }
        }
        AccentColor.Apply(accent);
        Changed?.Invoke();
    }

    private static Color Hex(string hex) => (Color)ColorConverter.ConvertFromString(hex);
}
