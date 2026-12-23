namespace MapleOverlay.Core.Settings;

/// <summary>
/// One named block of the settings file: a module's own section, or a global section owned by the App.
/// Values are plain classes serialized as JSON (camelCase); properties missing from the file keep the
/// defaults set by the class's initializers, and unknown properties are ignored.
/// </summary>
public interface ISettingsSection
{
    /// <summary>The section's key: the module id, or the global section name.</summary>
    string Key { get; }

    /// <summary>
    /// Reads the section as <typeparamref name="T"/>. Returns a fresh instance each call (changing it does
    /// nothing until passed to <see cref="Set{T}"/>). Returns <c>new T()</c> if the section is empty or
    /// can't be read as <typeparamref name="T"/>.
    /// </summary>
    T Get<T>() where T : class, new();

    /// <summary>
    /// Replaces the section with <paramref name="value"/> and saves the file. Never throws for disk errors:
    /// those are reported to the store's error callback, the value stays in memory and the save is retried.
    /// </summary>
    void Set<T>(T value) where T : class;
}
