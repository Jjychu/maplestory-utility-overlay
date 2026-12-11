using MapleOverlay.Core.Settings;

namespace MapleOverlay.App.Overlay;

/// <summary>
/// Which modules the player turned off, stored in the global <c>module-states</c> section as a list of
/// disabled module ids. Modules are enabled unless listed, so new modules start enabled.
/// </summary>
internal sealed class ModuleEnablement(ISettingsSection section)
{
    public const string SectionKey = "module-states";

    private readonly ISettingsSection _section = section ?? throw new ArgumentNullException(nameof(section));

    public bool IsEnabled(string moduleId) => !_section.Get<ModuleStates>().Disabled.Contains(moduleId);

    public void SetEnabled(string moduleId, bool enabled)
    {
        ArgumentNullException.ThrowIfNull(moduleId);
        var states = _section.Get<ModuleStates>();
        var changed = enabled ? states.Disabled.Remove(moduleId) : !states.Disabled.Contains(moduleId);
        if (!enabled && changed)
        {
            states.Disabled.Add(moduleId);
        }
        if (changed)
        {
            _section.Set(states);
        }
    }

    /// <summary>The JSON shape of the section: <c>{ "disabled": ["sample"] }</c>.</summary>
    public sealed class ModuleStates
    {
        public List<string> Disabled { get; set; } = [];
    }
}
