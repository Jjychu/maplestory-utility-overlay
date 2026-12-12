using System.Windows.Controls;
using MapleOverlay.App.Settings;
using MapleOverlay.Core.Settings;

namespace MapleOverlay.App.Calibration;

/// <summary>
/// The calibration prompt options on the "General" settings page: turn the prompt off, or forget the sizes the
/// player silenced from the prompt itself.
/// </summary>
internal sealed class CalibrationPromptSettingsView : StackPanel
{
    private readonly ISettingsSection _settings;

    public CalibrationPromptSettingsView(ISettingsSection settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        _settings = settings;

        AskToCalibrate = SettingsUi.CheckBox(
            "Ask me to calibrate when the game needs it", settings.Get<RecalibrationPromptSettings>().Enabled);
        AskToCalibrate.ToolTip =
            "The question shown when the game's resolution has no calibration, or an enabled module needs more boxes. "
            + "Off: the tray still shows \"No calibration: detection off\" and Calibrate... still works.";
        AskToCalibrate.Checked += (_, _) => Save(s => s.Enabled = true);
        AskToCalibrate.Unchecked += (_, _) => Save(s => s.Enabled = false);
        Children.Add(AskToCalibrate);

        SilencedText = SettingsUi.Note("");
        Children.Add(SilencedText);
        Forget = SettingsUi.Button(
            "Forget silenced resolutions",
            () =>
            {
                Save(s => s.SilencedSizes = []);
                Refresh();
            },
            "Ask again the next time the game is at one of these resolutions.");
        Children.Add(Forget);

        // The prompt can silence a size while this page is open: show the saved list when it comes back into view.
        IsVisibleChanged += (_, _) => Refresh();
        Refresh();
    }

    internal CheckBox AskToCalibrate { get; }

    internal TextBlock SilencedText { get; }

    internal Button Forget { get; }

    internal void Refresh()
    {
        var sizes = _settings.Get<RecalibrationPromptSettings>().SilencedSizes ?? [];
        SilencedText.Text = sizes.Count == 0
            ? "No silenced resolutions."
            : $"Not asking at: {string.Join(", ", sizes)}";
        Forget.IsEnabled = sizes.Count > 0;
    }

    private void Save(Action<RecalibrationPromptSettings> change)
    {
        var value = _settings.Get<RecalibrationPromptSettings>();
        change(value);
        _settings.Set(value);
    }
}
