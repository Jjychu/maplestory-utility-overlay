using MapleOverlay.Core.Settings;

namespace MapleOverlay.Core;

/// <summary>
/// A module's data for the character the player has chosen. Character names are personal data: never log them.
/// </summary>
public interface ICharacterData
{
    /// <summary>Stays the same when the character is renamed.</summary>
    string Id { get; }

    /// <summary>The active character's name, as the player typed it.</summary>
    string Name { get; }

    /// <summary>The name of any character by its id; null for one that isn't there any more.</summary>
    string? NameOf(string id) => id == Id ? Name : null;

    /// <summary>This module's section for the active character. Read it again after <see cref="Changed"/>.</summary>
    ISettingsSection Settings { get; }

    /// <summary>Raised on the UI thread after the player switches, renames or deletes characters.</summary>
    event EventHandler? Changed;
}
