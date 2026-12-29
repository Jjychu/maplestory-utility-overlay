namespace MapleOverlay.Core;

/// <summary>
/// Implemented by a module that wants <c>BuffAppeared</c> and <c>BuffDisappeared</c> for buff icons, its own or those of
/// a feature that is switched off. The App has them searched for as the feature they belong to would.
/// </summary>
public interface IBuffRecorder
{
    /// <summary>Ids of the calibrated icons to look for now.</summary>
    IReadOnlyList<string> RecordedBuffIds { get; }

    /// <summary>True for the icon ids this module gives out itself, looked for right now or not.</summary>
    bool OwnsBuffIcon(string iconId);

    /// <summary>Raised on the UI thread when <see cref="RecordedBuffIds"/> may have changed.</summary>
    event EventHandler? RecordedBuffsChanged;
}
