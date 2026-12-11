using MapleOverlay.Calibration.Wizard;

namespace MapleOverlay.App.Calibration;

/// <summary>
/// The global <c>calibration</c> settings section: which in-game UI size the player uses. The game offers
/// no way to read it from the screen, so the player states it in the calibration wizard.
/// </summary>
public sealed class CalibrationSettings
{
    public const string SectionKey = "calibration";

    /// <summary>One of <see cref="ProfileResolver.UiScales"/>.</summary>
    public string UiScale { get; set; } = ProfileResolver.UiScales[0];

    /// <summary>The saved UI size if it is a known label, otherwise <c>default</c>.</summary>
    public string ValidUiScale => ProfileResolver.UiScales.Contains(UiScale) ? UiScale : ProfileResolver.UiScales[0];
}
