using System.Windows;
using System.Windows.Controls;
using MapleOverlay.App.Calibration;
using MapleOverlay.App.Overlay;
using MapleOverlay.App.Updates;

namespace MapleOverlay.App.Settings;

/// <summary>The "General" settings page: the overlay, calibration prompt and update options, one group each.</summary>
internal sealed class GeneralSettingsView : StackPanel
{
    public const string Title = "General";

    public GeneralSettingsView(OverlaySettingsView overlay, CalibrationPromptSettingsView calibrationPrompt, UpdatesSettingsView updates)
    {
        ArgumentNullException.ThrowIfNull(overlay);
        ArgumentNullException.ThrowIfNull(calibrationPrompt);
        ArgumentNullException.ThrowIfNull(updates);
        Margin = new Thickness(4);
        Children.Add(SettingsUi.Section("Overlay", overlay));
        Children.Add(SettingsUi.Section("Calibration prompt", calibrationPrompt));
        Children.Add(SettingsUi.Section("Updates", updates));
    }
}
