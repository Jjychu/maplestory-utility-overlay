namespace MapleOverlay.Core.Settings;

/// <summary>What became of the settings file, see <see cref="SettingsStore.LoadState"/>.</summary>
public enum SettingsLoadState
{
    /// <summary>The file was read, or there was none.</summary>
    Loaded,

    /// <summary>The file was unusable: it was put aside at <see cref="SettingsStore.BackupPath"/> and the store started empty.</summary>
    BadFileReplaced,

    /// <summary>
    /// There is a file, but it couldn't be read (or was unusable and couldn't be put aside). The store started empty
    /// and leaves that file alone: this run's changes go to <see cref="SettingsStore.UnsavedPath"/>, and the
    /// player's settings are back at the next start that can read them.
    /// </summary>
    Unavailable,
}
