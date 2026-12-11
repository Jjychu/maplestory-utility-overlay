using System.Windows;
using System.Windows.Controls;
using MapleOverlay.Core.Settings;

namespace MapleOverlay.App.Overlay;

/// <summary>The "Overlay" settings page.</summary>
internal sealed class OverlaySettingsView : StackPanel
{
    public OverlaySettingsView(ISettingsSection settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        Margin = new Thickness(4);

        HideWhenUnfocused = new CheckBox
        {
            Content = "Hide overlay when the game isn't focused",
            IsChecked = settings.Get<OverlaySettings>().HideWhenGameNotFocused,
        };
        HideWhenUnfocused.Checked += (_, _) => Save(settings, true);
        HideWhenUnfocused.Unchecked += (_, _) => Save(settings, false);
        Children.Add(HideWhenUnfocused);

        Children.Add(new TextBlock
        {
            Text = "Widgets hide while another program has focus (for example after Alt+Tab) and return when the game "
                + "does. They stay visible while MapleOverlay's own windows have focus and while you edit the layout. "
                + "Alerts (banner, flash, sound) are not affected, and detection keeps running.",
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, 8, 0, 0),
        });
    }

    internal CheckBox HideWhenUnfocused { get; }

    private static void Save(ISettingsSection settings, bool hide)
    {
        var value = settings.Get<OverlaySettings>();
        value.HideWhenGameNotFocused = hide;
        settings.Set(value);
    }
}
