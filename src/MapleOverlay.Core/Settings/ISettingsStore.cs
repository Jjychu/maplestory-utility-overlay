namespace MapleOverlay.Core.Settings;

/// <summary>
/// The settings file: global sections used by the App (overlay layout, update check, ...) plus one
/// section per module keyed by module id. Modules only see their own section, via
/// <see cref="IModuleContext.Settings"/>.
/// </summary>
public interface ISettingsStore
{
    /// <summary>A global section, e.g. <c>Global("updates")</c>. Keys follow the module id rules.</summary>
    ISettingsSection Global(string key);

    /// <summary>The section belonging to the module with this id.</summary>
    ISettingsSection Module(string moduleId);
}
