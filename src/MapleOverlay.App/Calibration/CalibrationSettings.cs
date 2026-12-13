using MapleOverlay.Calibration;
using MapleOverlay.Calibration.Wizard;

namespace MapleOverlay.App.Calibration;

/// <summary>
/// The global <c>calibration</c> settings section: which in-game UI size the player uses, per game resolution (a
/// player can use a different one at each). The player states it in the calibration wizard or the bar setup.
/// </summary>
public sealed class CalibrationSettings
{
    public const string SectionKey = "calibration";

    /// <summary>One of <see cref="ProfileResolver.UiScales"/>.</summary>
    public string UiScale { get; set; } = ProfileResolver.UiScales[0];

    /// <summary>The UI size confirmed at each client size ("2560x1440").</summary>
    public Dictionary<string, string> UiScaleBySize { get; set; } = [];

    /// <summary>The saved UI size as one of the current choices (see <see cref="ProfileResolver.Normalize"/>).</summary>
    public string ValidUiScale => ProfileResolver.Normalize(UiScale);

    /// <summary>
    /// The UI size known for <paramref name="size"/>: the one confirmed there, else the only one calibrated there.
    /// Null when neither says.
    /// </summary>
    public string? KnownUiScaleFor(PixelSize size, CalibrationProfileStore? profiles = null)
    {
        if (UiScaleBySize?.TryGetValue(size.ToString(), out var confirmed) == true)
        {
            return ProfileResolver.Normalize(confirmed);
        }
        var calibrated = profiles?.KeysForClientSize(size).Select(k => ProfileResolver.Normalize(k.UiScale)).Distinct().ToList();
        return calibrated is [var only] ? only : null;
    }

    /// <summary><see cref="KnownUiScaleFor"/>, else the size chosen last anywhere.</summary>
    public string UiScaleFor(PixelSize size, CalibrationProfileStore? profiles = null) =>
        KnownUiScaleFor(size, profiles) ?? ValidUiScale;

    /// <summary>Keeps the UI size the player confirmed at <paramref name="size"/> (null: the game's size isn't known).</summary>
    public void Remember(PixelSize? size, string uiScale)
    {
        UiScale = uiScale;
        if (size is { } at)
        {
            (UiScaleBySize ??= [])[at.ToString()] = uiScale;
        }
    }
}
