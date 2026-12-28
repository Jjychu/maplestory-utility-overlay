using System.ComponentModel;
using System.Windows.Controls;
using MapleOverlay.App.Alerts;
using MapleOverlay.App.Settings;
using MapleOverlay.Core.Alerts;
using MapleOverlay.Core.Settings;

namespace MapleOverlay.App.Theme;

/// <summary>What the "appearance" settings section keeps.</summary>
internal sealed class AppearanceSettings
{
    public const string SectionKey = "appearance";

    public string AccentColor { get; set; } = MapleOverlay.App.Theme.AccentColor.Default;

    /// <summary>A <see cref="ThemeKind"/> name; anything unknown (also a removed MapleStory look) is Dark.</summary>
    public string Theme { get; set; } = nameof(ThemeKind.Dark);

    /// <summary>A <see cref="StyleKind"/> name; anything unknown is Normal.</summary>
    public string Style { get; set; } = nameof(StyleKind.Normal);

    /// <summary>No boxes around groups of options on settings pages.</summary>
    public bool BorderlessPages { get; set; }

    public List<string> RecentColors { get; set; } = [];
}

/// <summary>
/// The "Appearance" card on the "General" page: the UI style, the UI theme and the highlight colour, applied and
/// saved as they are picked. A new style or theme also calls <paramref name="themeChanged"/>, so the window can reopen in it.
/// </summary>
internal sealed class AppearanceSettingsView : StackPanel
{
    /// <summary>The first is the default.</summary>
    public static IReadOnlyList<string> Presets { get; } =
        [MapleOverlay.App.Theme.AccentColor.Default, "#4DA3FF", "#3FBF7F", "#A98BFF", "#FF6FB5", "#F26464"];

    public AppearanceSettingsView(ISettingsSection settings, Action? themeChanged = null)
    {
        ArgumentNullException.ThrowIfNull(settings);
        Choice = new AccentChoice(settings);

        StyleBox = new ComboBox { MinWidth = 170, ToolTip = "How the settings window is laid out" };
        foreach (var (kind, name) in AppTheme.StyleChoices)
        {
            StyleBox.Items.Add(new ComboBoxItem { Content = name, Tag = kind });
        }
        var currentStyle = AppTheme.ParseStyle(settings.Get<AppearanceSettings>().Style);
        StyleBox.SelectedItem = StyleBox.Items.Cast<ComboBoxItem>().First(i => (StyleKind)i.Tag == currentStyle);
        StyleBox.SelectionChanged += (_, _) =>
        {
            if (StyleBox.SelectedItem is not ComboBoxItem { Tag: StyleKind kind })
            {
                return;
            }
            var saved = settings.Get<AppearanceSettings>();
            if (AppTheme.ParseStyle(saved.Style) == kind)
            {
                return;
            }
            saved.Style = kind.ToString();
            settings.Set(saved);
            AppTheme.Apply(AppTheme.Parse(saved.Theme), saved.AccentColor, kind, saved.BorderlessPages);
            themeChanged?.Invoke();
        };

        ThemeBox = new ComboBox { MinWidth = 170, ToolTip = "The colours of the app's windows" };
        foreach (var (kind, name) in AppTheme.Choices)
        {
            ThemeBox.Items.Add(new ComboBoxItem { Content = name, Tag = kind });
        }
        var current = AppTheme.Parse(settings.Get<AppearanceSettings>().Theme);
        ThemeBox.SelectedItem = ThemeBox.Items.Cast<ComboBoxItem>().First(i => (ThemeKind)i.Tag == current);
        ThemeBox.SelectionChanged += (_, _) =>
        {
            if (ThemeBox.SelectedItem is not ComboBoxItem { Tag: ThemeKind kind })
            {
                return;
            }
            var saved = settings.Get<AppearanceSettings>();
            if (AppTheme.Parse(saved.Theme) == kind)
            {
                return;
            }
            saved.Theme = kind.ToString();
            settings.Set(saved);
            AppTheme.Apply(kind, saved.AccentColor, AppTheme.ParseStyle(saved.Style), saved.BorderlessPages);
            themeChanged?.Invoke();
        };
        Children.Add(SettingsUi.Row(new TextBlock { Text = "UI style", VerticalAlignment = System.Windows.VerticalAlignment.Center }, StyleBox));
        Children.Add(SettingsUi.Row(new TextBlock { Text = "UI theme", VerticalAlignment = System.Windows.VerticalAlignment.Center }, ThemeBox));
        BorderlessBox = new CheckBox
        {
            Content = "Borderless pages", IsChecked = settings.Get<AppearanceSettings>().BorderlessPages,
            HorizontalAlignment = System.Windows.HorizontalAlignment.Left, Margin = new System.Windows.Thickness(0, 4, 0, 0),
            ToolTip = "No boxes around the options on settings pages",
        };
        BorderlessBox.SetResourceReference(System.Windows.FrameworkElement.StyleProperty, "Switch");
        BorderlessBox.Click += (_, _) =>
        {
            var saved = settings.Get<AppearanceSettings>();
            saved.BorderlessPages = BorderlessBox.IsChecked == true;
            settings.Set(saved);
            AppTheme.Apply(AppTheme.Parse(saved.Theme), saved.AccentColor, AppTheme.ParseStyle(saved.Style), saved.BorderlessPages);
        };
        Children.Add(BorderlessBox);
        Children.Add(new ColorOptionsView(Choice, Choice, presets: Presets) { Margin = new System.Windows.Thickness(0, 6, 0, 0) });
    }

    internal ComboBox StyleBox { get; }

    internal ComboBox ThemeBox { get; }

    internal CheckBox BorderlessBox { get; }

    internal AccentChoice Choice { get; }

    internal sealed class AccentChoice(ISettingsSection settings) : IGlowColorChoice, IRecentColors
    {
        private const int Kept = 3;

        public event PropertyChangedEventHandler? PropertyChanged;

        public string GlowColor
        {
            get => settings.Get<AppearanceSettings>().AccentColor;
            set
            {
                var saved = settings.Get<AppearanceSettings>();
                saved.AccentColor = value;
                settings.Set(saved);
                MapleOverlay.App.Theme.AccentColor.Apply(value);
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(GlowColor)));
            }
        }

        public List<string> RecentColors => settings.Get<AppearanceSettings>().RecentColors ?? [];

        public void RememberColor(string color)
        {
            var saved = settings.Get<AppearanceSettings>();
            saved.RecentColors = [color, .. (saved.RecentColors ?? []).Where(c => c != color).Take(Kept - 1)];
            settings.Set(saved);
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(RecentColors)));
        }
    }
}
