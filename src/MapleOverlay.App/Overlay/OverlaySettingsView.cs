using System.Windows.Controls;
using MapleOverlay.App.Settings;
using MapleOverlay.Core.Settings;

namespace MapleOverlay.App.Overlay;

/// <summary>The overlay options on the "General" page.</summary>
internal sealed class OverlaySettingsView : StackPanel
{
    public OverlaySettingsView(ISettingsSection settings)
    {
        ArgumentNullException.ThrowIfNull(settings);

        HideWhenUnfocused = SettingsUi.Switch(
            "Hide when the game isn't in focus", settings.Get<OverlaySettings>().HideWhenGameNotFocused,
            hide => Save(settings, value => value.HideWhenGameNotFocused = hide));
        HideWhenUnfocused.ToolTip =
            "Widgets hide while another program has focus (for example after Alt+Tab) and return when the game does. "
            + "They stay while MapleOverlay's own windows have focus and while you edit the layout. Detection keeps running.";
        Children.Add(HideWhenUnfocused);

        OpenAtLaunch = SettingsUi.Switch(
            "Open this window when the app starts", settings.Get<OverlaySettings>().OpenSettingsAtLaunch,
            open => Save(settings, value => value.OpenSettingsAtLaunch = open));
        OpenAtLaunch.ToolTip =
            "Off: the app starts quietly in the tray. Open the settings from the tray icon or the quick menu.";
        Children.Add(OpenAtLaunch);
    }

    internal CheckBox OpenAtLaunch { get; }

    internal CheckBox HideWhenUnfocused { get; }

    private static void Save(ISettingsSection settings, Action<OverlaySettings> change)
    {
        var value = settings.Get<OverlaySettings>();
        change(value);
        settings.Set(value);
    }
}
