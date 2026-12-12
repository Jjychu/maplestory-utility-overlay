using MapleOverlay.Calibration;

namespace MapleOverlay.App.Calibration;

/// <summary>
/// The global <c>calibration-prompt</c> settings section: whether the app asks the player to calibrate, and the
/// game client sizes they ticked "Don't ask again" for. Kept apart from the <c>calibration</c> section, which
/// the wizard writes.
/// </summary>
public sealed class RecalibrationPromptSettings
{
    public const string SectionKey = "calibration-prompt";

    /// <summary>False: never ask, at any size.</summary>
    public bool Enabled { get; set; } = true;

    /// <summary>Client sizes the player silenced, e.g. <c>1366x768</c>.</summary>
    public List<string> SilencedSizes { get; set; } = [];

    public bool IsSilenced(PixelSize clientSize) => SilencedSizes?.Contains(clientSize.ToString()) == true;

    /// <summary>Stops asking at <paramref name="clientSize"/>.</summary>
    public void Silence(PixelSize clientSize)
    {
        SilencedSizes ??= []; // a hand-edited null
        if (!IsSilenced(clientSize))
        {
            SilencedSizes.Add(clientSize.ToString());
        }
    }
}
