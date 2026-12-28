using System.Windows;
using System.Windows.Media;

namespace MapleOverlay.App.Theme;

/// <summary>The colour sets the app's windows can have. Saved by name in the "appearance" section.</summary>
internal enum ThemeKind
{
    Dark,
    Light,
    Warm,
}

/// <summary>How the settings window is laid out. Saved by name in the "appearance" section, separate from the theme.</summary>
internal enum StyleKind
{
    Normal,
    Compact,
}

/// <summary>
/// Switches the app's colours: replaces the theme's brushes in the application resources, so every window that refers
/// to them with DynamicResource follows. The highlight colour is its own setting and applies on every theme.
/// UI thread only, apart from reading.
/// </summary>
internal static class AppTheme
{
    public static ThemeKind Kind { get; private set; } = ThemeKind.Dark;

    public static StyleKind Style { get; private set; } = StyleKind.Normal;

    /// <summary>The card colour of the theme in use: accent shades are mixed against it.</summary>
    public static Color Card => Palette(Kind)["Theme.Card"];

    public static bool IsLight => Kind == ThemeKind.Light;

    public static bool IsCompact => Style == StyleKind.Compact;

    /// <summary>Settings pages draw no boxes around their groups of options.</summary>
    public static bool IsBorderless { get; private set; }

    public static event Action? Changed;

    public static IReadOnlyList<(ThemeKind Kind, string Name)> Choices { get; } =
    [
        (ThemeKind.Dark, "Dark"),
        (ThemeKind.Light, "Light"),
        (ThemeKind.Warm, "Warm"),
    ];

    public static IReadOnlyList<(StyleKind Kind, string Name)> StyleChoices { get; } =
    [
        (StyleKind.Normal, "Normal"),
        (StyleKind.Compact, "Compact"),
    ];

    /// <summary>A saved name as a theme; anything unknown (also the removed MapleStory looks) is <see cref="ThemeKind.Dark"/>.</summary>
    public static ThemeKind Parse(string? name) =>
        Enum.TryParse<ThemeKind>(name, ignoreCase: true, out var kind) && Enum.IsDefined(kind) && !int.TryParse(name, out _)
            ? kind : ThemeKind.Dark;

    /// <summary>A saved name as a style; anything unknown is <see cref="StyleKind.Normal"/>.</summary>
    public static StyleKind ParseStyle(string? name) =>
        Enum.TryParse<StyleKind>(name, ignoreCase: true, out var kind) && Enum.IsDefined(kind) && !int.TryParse(name, out _)
            ? kind : StyleKind.Normal;

    /// <summary>The colour brushes of a theme, by resource key. Every theme has the same keys.</summary>
    public static IReadOnlyDictionary<string, Color> Palette(ThemeKind kind) => kind switch
    {
        ThemeKind.Light => new Dictionary<string, Color>
        {
            ["Theme.Bg"] = Hex("#F6F6F7"),
            ["Theme.Panel"] = Hex("#EBEBED"),
            ["Theme.Card"] = Hex("#FFFFFF"),
            ["Theme.CardFill"] = Hex("#FFFFFF"),
            ["Theme.Line"] = Hex("#D5D5DA"),
            ["Theme.CardLine"] = Hex("#D5D5DA"),
            ["Theme.Control"] = Hex("#B0B0B9"),
            ["Theme.Hover"] = Hex("#E2E2E6"),
            ["Theme.Text"] = Hex("#18181B"),
            ["Theme.Muted"] = Hex("#62626B"),
            ["Theme.ButtonMuted"] = Hex("#62626B"),
            ["Theme.Warn"] = Hex("#A66A00"),
            ["Theme.Ok"] = Hex("#1F8A52"),
            ["Theme.Danger"] = Hex("#F3C9C5"),
            ["Theme.DangerText"] = Hex("#B3261E"),
        },
        ThemeKind.Warm => new Dictionary<string, Color>
        {
            ["Theme.Bg"] = Hex("#2A2019"),
            ["Theme.Panel"] = Hex("#221912"),
            ["Theme.Card"] = Hex("#3D2F23"),
            ["Theme.CardFill"] = Hex("#3D2F23"),
            ["Theme.Line"] = Hex("#574636"),
            ["Theme.CardLine"] = Hex("#574636"),
            ["Theme.Control"] = Hex("#74604C"),
            ["Theme.Hover"] = Hex("#4A3A2C"),
            ["Theme.Text"] = Hex("#F3E6D0"),
            ["Theme.Muted"] = Hex("#BBA88E"),
            ["Theme.ButtonMuted"] = Hex("#BBA88E"),
            ["Theme.Warn"] = Hex("#F2B53C"),
            ["Theme.Ok"] = Hex("#5FC98F"),
            ["Theme.Danger"] = Hex("#7A2E2A"),
            ["Theme.DangerText"] = Hex("#FF9A8A"),
        },
        _ => new Dictionary<string, Color>
        {
            ["Theme.Bg"] = Hex("#17191E"),
            ["Theme.Panel"] = Hex("#1E2128"),
            ["Theme.Card"] = Hex("#22262E"),
            ["Theme.CardFill"] = Hex("#22262E"),
            ["Theme.Line"] = Hex("#343842"),
            ["Theme.CardLine"] = Hex("#343842"),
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
    public static void Apply(ThemeKind kind, string? accent, StyleKind style = StyleKind.Normal, bool borderless = false)
    {
        Kind = kind;
        Style = style;
        IsBorderless = borderless;
        if (Application.Current is { } app && app.Dispatcher.CheckAccess())
        {
            foreach (var (key, color) in Palette(kind))
            {
                var brush = new SolidColorBrush(color);
                brush.Freeze();
                app.Resources[key] = brush;
            }
            app.Resources["Theme.CardFill"] = borderless ? Brushes.Transparent : app.Resources["Theme.Card"];
            app.Resources["Theme.CardLine"] = borderless ? Brushes.Transparent : app.Resources["Theme.Line"];
        }
        AccentColor.Apply(accent);
        Changed?.Invoke();
    }

    private static Color Hex(string hex) => (Color)ColorConverter.ConvertFromString(hex);
}
