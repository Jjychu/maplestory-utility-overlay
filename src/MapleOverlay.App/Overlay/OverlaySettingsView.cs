using System.Windows.Controls;
using MapleOverlay.App.Settings;
using MapleOverlay.Core.Settings;

namespace MapleOverlay.App.Overlay;

/// <summary>The overlay options on the "General" settings page.</summary>
internal sealed class OverlaySettingsView : StackPanel
{
    public OverlaySettingsView(ISettingsSection settings)
    {
        ArgumentNullException.ThrowIfNull(settings);

        HideWhenUnfocused = SettingsUi.CheckBox(
            "Hide overlay when the game isn't focused", settings.Get<OverlaySettings>().HideWhenGameNotFocused);
        HideWhenUnfocused.ToolTip =
            "Widgets hide while another program has focus (for example after Alt+Tab) and return when the game does. "
            + "They stay while MapleOverlay's own windows have focus and while you edit the layout.";
        HideWhenUnfocused.Checked += (_, _) => Save(settings, true);
        HideWhenUnfocused.Unchecked += (_, _) => Save(settings, false);
        Children.Add(HideWhenUnfocused);

        Children.Add(SettingsUi.Note(
            "Detection keeps running. Alerts don't follow this setting: banners and glows showing when you switch to another program always go away."));
    }

    internal CheckBox HideWhenUnfocused { get; }

    private static void Save(ISettingsSection settings, bool hide)
    {
        var value = settings.Get<OverlaySettings>();
        value.HideWhenGameNotFocused = hide;
        settings.Set(value);
    }
}
