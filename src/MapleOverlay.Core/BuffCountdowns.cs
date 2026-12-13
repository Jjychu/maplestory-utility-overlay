namespace MapleOverlay.Core;

/// <summary>
/// Implemented by a module that reads the countdown number on buff icons (<c>BuffTimerRead</c>). The App matches
/// those icons without the number's area and reads it, and searches for none of the module's other icons.
/// </summary>
public interface IBuffCountdownWatcher
{
    /// <summary>Ids of the icons to read right now.</summary>
    IReadOnlyList<string> CountdownIconIds { get; }

    /// <summary>True for every icon id this module asks to have calibrated, watched right now or not.</summary>
    bool OwnsIcon(string iconId);

    /// <summary>Raised on the UI thread when <see cref="CountdownIconIds"/> may have changed.</summary>
    event EventHandler? CountdownIconsChanged;
}
