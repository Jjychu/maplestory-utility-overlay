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

    public string AccentColor { get; set; } = Theme.AccentColor.Default;

    public List<string> RecentColors { get; set; } = [];
}

/// <summary>The "Appearance" card on the "General" page: the highlight colour, applied and saved as it is picked.</summary>
internal sealed class AppearanceSettingsView : StackPanel
{
    /// <summary>The first is the default.</summary>
    public static IReadOnlyList<string> Presets { get; } =
        [Theme.AccentColor.Default, "#4DA3FF", "#3FBF7F", "#A98BFF", "#FF6FB5", "#F26464"];

    public AppearanceSettingsView(ISettingsSection settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        Choice = new AccentChoice(settings);
        Children.Add(new ColorOptionsView(Choice, Choice, presets: Presets));
        Children.Add(SettingsUi.Note("The colour of switches, selected buttons and highlights in MapleOverlay's windows."));
    }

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
                Theme.AccentColor.Apply(value);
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
