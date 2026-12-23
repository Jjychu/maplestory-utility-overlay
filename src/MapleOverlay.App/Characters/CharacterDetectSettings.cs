using System.Windows.Input;

namespace MapleOverlay.App.Characters;

/// <summary>What the app shows after a detection.</summary>
public enum DetectFeedback
{
    /// <summary>A short banner on the game.</summary>
    Banner,

    /// <summary>Nothing.</summary>
    Nothing,
}

/// <summary>
/// The global <c>character-detect</c> settings section: the keybind that reads the character's name from the game and
/// switches to it, what is shown afterwards, and the answers given to the chooser. Stays in the settings file on this PC.
/// </summary>
public sealed class CharacterDetectSettings
{
    public const string SectionKey = "character-detect";

    /// <summary>A Windows virtual-key code; 0 (the default) leaves the keybind off.</summary>
    public int VirtualKey { get; set; }

    public ModifierKeys Modifiers { get; set; } = ModifierKeys.None;

    public DetectFeedback Feedback { get; set; } = DetectFeedback.Banner;

    /// <summary>Switch by itself when the name in game changes, while detection is on. Off by default.</summary>
    public bool Automatic { get; set; }

    /// <summary>Whether an automatic switch shows "Switched to ...".</summary>
    public bool AutomaticMessage { get; set; } = true;

    /// <summary>
    /// The chooser's remembered answers, by name as the player or the game wrote it: the id of the
    /// character it is, or <see cref="Ignored"/> for "don't ask again".
    /// </summary>
    public Dictionary<string, string> Answers { get; set; } = [];

    public const string Ignored = "";

    /// <summary>Remembers an answer for a name as written, replacing an earlier one for the same name (case and look-alikes aside).</summary>
    public void Remember(string name, string answer)
    {
        var canonical = MapleOverlay.Vision.CharacterName.CharacterNameMatcher.Canonical(name);
        foreach (var same in Answers.Keys.Where(k => MapleOverlay.Vision.CharacterName.CharacterNameMatcher.Canonical(k) == canonical).ToList())
        {
            Answers.Remove(same);
        }
        Answers[name.Trim()] = answer;
    }
}
