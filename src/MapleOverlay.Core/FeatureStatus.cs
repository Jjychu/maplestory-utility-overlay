namespace MapleOverlay.Core;

/// <summary>How a <see cref="FeatureStatus"/> is drawn.</summary>
public enum FeatureStatusKind
{
    Plain,

    /// <summary>Something is going on right now: drawn with a red dot.</summary>
    Active,

    /// <summary>The player can do something about it: drawn in the warning colour.</summary>
    Warning,
}

/// <summary>What a feature is doing, in a line for the quick menu.</summary>
/// <param name="Text">The main words, e.g. "Recording".</param>
/// <param name="Detail">What follows them in muted text, e.g. "3:42"; may be empty.</param>
public sealed record FeatureStatus(string Text, string Detail = "", FeatureStatusKind Kind = FeatureStatusKind.Plain);

/// <summary>
/// Implemented by a module that has something to say in the quick menu while it is switched on. Asked about twice a
/// second while the menu is open, on the UI thread, so the answer has to be quick.
/// </summary>
public interface IFeatureStatusSource
{
    /// <param name="detectionOn">False while the player has detection off: nothing is read from the game then.</param>
    FeatureStatus GetStatus(bool detectionOn);
}
