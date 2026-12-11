using System.Text.RegularExpressions;

namespace MapleOverlay.Calibration;

/// <summary>
/// Identifies a calibration profile: the game's client-area size plus the in-game UI scale. There is one
/// profile per key; changing resolution or UI scale means a different (possibly missing) profile.
/// </summary>
public sealed partial record ProfileKey
{
    public ProfileKey(PixelSize clientSize, string uiScale)
    {
        if (!clientSize.IsPositive)
        {
            throw new ArgumentOutOfRangeException(nameof(clientSize), clientSize, "Client size must be positive.");
        }
        if (uiScale is null || !ValidUiScale().IsMatch(uiScale))
        {
            throw new ArgumentException(
                $"UI scale '{uiScale}' is invalid: use lowercase letters, digits and single hyphens, e.g. 'default', 'default-filtered' or 'ideal'.",
                nameof(uiScale));
        }
        ClientSize = clientSize;
        UiScale = uiScale;
    }

    public PixelSize ClientSize { get; }

    /// <summary>
    /// The UI scale as a short label (the game's options: <c>default</c>, <c>default-filtered</c>, <c>ideal</c>). A label rather than a number
    /// because it records the option the player picked in the game, not a measured factor.
    /// </summary>
    public string UiScale { get; }

    /// <summary>File-system-safe name, e.g. <c>1280x720_default</c>.</summary>
    public string FileName => $"{ClientSize.Width}x{ClientSize.Height}_{UiScale}";

    public override string ToString() => FileName;

    /// <summary>Parses a <see cref="FileName"/>. Returns false for anything else.</summary>
    public static bool TryParse(string? fileName, out ProfileKey? key)
    {
        key = null;
        if (fileName is null)
        {
            return false;
        }
        var match = FileNamePattern().Match(fileName);
        if (!match.Success
            || !int.TryParse(match.Groups[1].Value, out var width)
            || !int.TryParse(match.Groups[2].Value, out var height)
            || width <= 0 || height <= 0)
        {
            return false;
        }
        key = new ProfileKey(new PixelSize(width, height), match.Groups[3].Value);
        return true;
    }

    [GeneratedRegex("^[a-z0-9]+(-[a-z0-9]+)*$")]
    private static partial Regex ValidUiScale();

    [GeneratedRegex("^([0-9]{1,5})x([0-9]{1,5})_([a-z0-9]+(?:-[a-z0-9]+)*)$")]
    private static partial Regex FileNamePattern();
}
