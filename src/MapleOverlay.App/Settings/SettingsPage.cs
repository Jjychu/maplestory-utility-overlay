using MapleOverlay.Core;

namespace MapleOverlay.App.Settings;

/// <summary>One entry in the settings window: a title and the content shown when it is selected.</summary>
internal sealed record SettingsPage(string Title, object Content)
{
    public override string ToString() => Title;

    /// <summary>
    /// One page per module, in registration order. A module without a settings view, or whose view throws,
    /// gets a short text page instead so the window always opens.
    /// </summary>
    public static IReadOnlyList<SettingsPage> FromModules(IEnumerable<IFeatureModule> modules)
    {
        ArgumentNullException.ThrowIfNull(modules);
        return modules.Select(FromModule).ToList();
    }

    private static SettingsPage FromModule(IFeatureModule module)
    {
        object? view;
        try
        {
            view = module.CreateSettingsView();
        }
        catch (Exception ex)
        {
            return new SettingsPage(module.DisplayName, $"Couldn't open the settings for {module.DisplayName}: {ex.Message}");
        }
        return new SettingsPage(module.DisplayName, view ?? $"{module.DisplayName} has no settings.");
    }
}
