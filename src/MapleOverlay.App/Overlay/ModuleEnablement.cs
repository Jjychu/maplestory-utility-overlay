using MapleOverlay.Core.Settings;

namespace MapleOverlay.App.Overlay;

/// <summary>
/// Which modules the player turned off, stored in the global <c>module-states</c> section as a list of
/// disabled module ids. Modules are enabled unless listed, so new modules start enabled. A module in
/// <see cref="OffByDefault"/> is the other way round: off until the player turns it on, which the section keeps in an
/// <c>enabled</c> list.
/// </summary>
internal sealed class ModuleEnablement(ISettingsSection section)
{
    public const string SectionKey = "module-states";

    /// <summary>Modules that start off: one that needs its own calibration, costs extra reading or only suits some players.</summary>
    public static readonly IReadOnlySet<string> OffByDefault = new HashSet<string>(StringComparer.Ordinal) { "boss-bind", "damage-graph" };

    private readonly ISettingsSection _section = section ?? throw new ArgumentNullException(nameof(section));

    public bool IsEnabled(string moduleId)
    {
        var states = _section.Get<ModuleStates>();
        return OffByDefault.Contains(moduleId) ? states.Enabled.Contains(moduleId) : !states.Disabled.Contains(moduleId);
    }

    public void SetEnabled(string moduleId, bool enabled)
    {
        ArgumentNullException.ThrowIfNull(moduleId);
        var states = _section.Get<ModuleStates>();
        var list = OffByDefault.Contains(moduleId) ? states.Enabled : states.Disabled;
        // On means listed for a module that starts off, and not listed for the others.
        var listed = OffByDefault.Contains(moduleId) ? enabled : !enabled;
        var changed = listed ? !list.Contains(moduleId) : list.Remove(moduleId);
        if (listed && changed)
        {
            list.Add(moduleId);
        }
        if (changed)
        {
            _section.Set(states);
        }
    }

    /// <summary>The JSON shape of the section: <c>{ "disabled": ["sample"], "enabled": ["boss-bind"] }</c>.</summary>
    public sealed class ModuleStates
    {
        public List<string> Disabled { get; set; } = [];

        /// <summary>Modules of <see cref="OffByDefault"/> the player turned on.</summary>
        public List<string> Enabled { get; set; } = [];
    }
}
