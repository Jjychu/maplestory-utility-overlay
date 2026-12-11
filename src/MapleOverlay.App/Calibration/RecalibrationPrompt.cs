using MapleOverlay.Calibration;
using MapleOverlay.Calibration.Wizard;
using MapleOverlay.Core.Calibration;
using MapleOverlay.Core.Settings;

namespace MapleOverlay.App.Calibration;

/// <summary>
/// Asks the player to calibrate when the game's client size has no usable profile (first run, resolution changed,
/// UI size changed, or a newly enabled module needs more boxes). Asks once per client size, UI size and set of
/// requirements per run, so declining isn't nagged about on every window event.
/// </summary>
internal sealed class RecalibrationPrompt(
    CalibrationProfileStore store,
    ISettingsSection settings,
    Func<CalibrationRequirements> requirements,
    Func<string, bool> confirm,
    Action openWizard)
{
    private readonly HashSet<string> _asked = [];

    /// <summary>Call whenever the game's client area is known or changes. Returns true if the player was asked.</summary>
    public bool Check(PixelSize clientSize)
    {
        if (!clientSize.IsPositive)
        {
            return false;
        }
        var needs = requirements();
        if (needs.Regions.Count == 0 && needs.Icons.Count == 0)
        {
            return false; // nothing enabled needs calibration
        }

        var uiScale = settings.Get<CalibrationSettings>().ValidUiScale;
        var check = ProfileResolver.Resolve(store, clientSize, uiScale, needs);
        if (!check.NeedsCalibration)
        {
            return false;
        }

        var signature = string.Join('|',
            check.Key.FileName,
            string.Join(',', needs.Regions.Select(r => r.RegionId)),
            string.Join(',', needs.Icons.Select(i => i.IconId)));
        if (!_asked.Add(signature))
        {
            return false;
        }

        if (confirm(Message(check)))
        {
            openWizard();
        }
        return true;
    }

    /// <summary>The question shown to the player.</summary>
    public static string Message(CalibrationCheck check)
    {
        var size = check.Key.ClientSize;
        var why = check.Reason switch
        {
            CalibrationReason.ResolutionChanged =>
                $"The game is now {size}, which hasn't been calibrated.",
            CalibrationReason.UiScaleChanged =>
                $"There is no calibration for the \"{check.Key.UiScale}\" UI size at {size}.",
            CalibrationReason.Corrupt =>
                $"The saved calibration for {size} couldn't be read.",
            CalibrationReason.MissingItems =>
                $"The modules you enabled need more calibration at {size}.",
            _ => $"MapleOverlay hasn't been calibrated for {size} yet.",
        };
        return why + "\n\nCalibrate now? (You can also do it later from the tray menu: Calibrate...)";
    }
}
