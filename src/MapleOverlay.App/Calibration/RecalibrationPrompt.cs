using MapleOverlay.Calibration;
using MapleOverlay.Calibration.Wizard;
using MapleOverlay.Core.Calibration;
using MapleOverlay.Core.Settings;

namespace MapleOverlay.App.Calibration;

/// <summary>
/// Asks the player to calibrate when the game's client size has no usable profile (first run, resolution changed,
/// UI size changed, or a newly enabled module needs more boxes). Asks once per client size, UI size and set of
/// requirements per run, so declining isn't nagged about on every window event; a switch of UI size, or deleting a calibration, asks again. The player can silence a client
/// size for good, or turn the question off (<see cref="RecalibrationPromptSettings"/>).
/// </summary>
internal sealed class RecalibrationPrompt(
    CalibrationProfileStore store,
    ISettingsSection settings,
    ISettingsSection promptSettings,
    Func<CalibrationRequirements> requirements,
    Func<string, CalibrationPromptAnswer> ask,
    Action openWizard)
{
    private readonly HashSet<string> _asked = [];
    private bool _asking;

    /// <summary>Call whenever the game's client area is known or changes. Returns true if the player was asked.</summary>
    /// <param name="askAgain">The player just changed something (UI size, a deleted calibration): ask even if asked before.</param>
    public bool Check(PixelSize clientSize, bool askAgain = false)
    {
        // The open question keeps the dispatcher running, so a switch can arrive while it is up: don't stack another.
        if (!clientSize.IsPositive || _asking)
        {
            return false;
        }
        var needs = requirements();
        if (needs.Regions.Count == 0 && needs.Icons.Count == 0)
        {
            return false; // nothing enabled needs calibration
        }

        var prompt = promptSettings.Get<RecalibrationPromptSettings>();
        if (!prompt.Enabled || prompt.IsSilenced(clientSize))
        {
            return false; // not remembered in _asked, so turning it back on asks
        }

        var uiScale = settings.Get<CalibrationSettings>().UiScaleFor(clientSize, store);
        var check = ProfileResolver.Resolve(store, clientSize, uiScale, needs);
        if (!check.NeedsCalibration)
        {
            return false;
        }

        var signature = string.Join('|',
            check.Key.FileName,
            string.Join(',', needs.Regions.Select(r => r.RegionId)),
            string.Join(',', needs.Icons.Select(i => i.IconId)));
        if (askAgain)
        {
            _asked.Remove(signature);
        }
        if (!_asked.Add(signature))
        {
            return false;
        }

        CalibrationPromptAnswer answer;
        _asking = true;
        try
        {
            answer = ask(Message(check));
        }
        finally
        {
            _asking = false;
        }
        if (answer.DontAskAgain)
        {
            prompt = promptSettings.Get<RecalibrationPromptSettings>(); // may have changed while the question was open
            prompt.Silence(clientSize);
            promptSettings.Set(prompt);
            _asked.Remove(signature); // the saved list covers it now, so forgetting the size asks again
        }
        if (answer.Calibrate)
        {
            openWizard();
        }
        return true;
    }

    /// <summary>The question shown to the player.</summary>
    public static string Message(CalibrationCheck check)
    {
        var ratio = check.Key.UiScale == ProfileResolver.UiScales[0] ? "Default" : "Ideal";
        var size = UiLayout.UiScalesDiffer(check.Key.ClientSize)
            ? $"{check.Key.ClientSize} ({ratio} ratio)"
            : $"{check.Key.ClientSize}";
        var why = check.Reason switch
        {
            CalibrationReason.ResolutionChanged =>
                $"The game is now {size}, which hasn't been calibrated.",
            CalibrationReason.UiScaleChanged =>
                $"There is no calibration for {size} yet.",
            CalibrationReason.Corrupt =>
                $"The saved calibration for {size} couldn't be read.",
            CalibrationReason.MissingItems =>
                $"The modules you enabled need more calibration at {size}.",
            _ => $"MapleOverlay hasn't been calibrated for {size} yet.",
        };
        // A game that was minimized when the app started reads as a tiny size, which has no calibration either.
        var minimized = check.Reason == CalibrationReason.Corrupt || check.Reason == CalibrationReason.MissingItems
            ? ""
            : "\n\nIf the game was minimized when MapleOverlay started, this may just be that: restore the game window and it will look again.";
        return why + minimized + "\n\nCalibrate now? You can also do it later from the Home page.";
    }
}
