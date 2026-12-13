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
            "Hide overlay when the game isn't focused", settings.Get<OverlaySettings>().HideWhenGameNotFocused,
            hide => Save(settings, hide));
        HideWhenUnfocused.ToolTip =
            "Widgets hide while another program has focus (for example after Alt+Tab) and return when the game does. "
            + "They stay while MapleOverlay's own windows have focus and while you edit the layout. Detection keeps running.";
        Children.Add(HideWhenUnfocused);
    }

    internal CheckBox HideWhenUnfocused { get; }

    private static void Save(ISettingsSection settings, bool hide)
    {
        var value = settings.Get<OverlaySettings>();
        value.HideWhenGameNotFocused = hide;
        settings.Set(value);
    }
}
