using System.ComponentModel;
using MapleOverlay.Core;

namespace MapleOverlay.App.Settings;

/// <summary>One entry in the window's sidebar: a title and the content shown when it is selected.</summary>
internal sealed record SettingsPage(string Title, object Content)
{
    /// <summary>The group heading above this entry, for the first one of a group.</summary>
    public string? Group { get; init; }

    /// <summary>A heading only the Better dark look shows above this entry (the other looks list Home and Detection without one).</summary>
    public string? WorkspaceHeading { get; init; }

    /// <summary>The heading Better dark shows: the group's, or the workspace one.</summary>
    public string? ThemedGroup => Group ?? WorkspaceHeading;

    /// <summary>The on/off switch beside a feature; null for pages without one.</summary>
    public PageSwitch? Switch { get; init; }

    /// <summary>The module's id, for a module's page.</summary>
    public string? ModuleId { get; init; }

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
            return new SettingsPage(module.DisplayName, $"Couldn't open the settings for {module.DisplayName}: {ex.Message}")
            {
                ModuleId = module.Id,
            };
        }
        return new SettingsPage(module.DisplayName, view ?? $"{module.DisplayName} has no settings.") { ModuleId = module.Id };
    }
}

/// <summary>A feature's on/off switch in the sidebar.</summary>
internal sealed class PageSwitch(Func<bool> isOn, Action<bool> set) : INotifyPropertyChanged
{
    public event PropertyChangedEventHandler? PropertyChanged;

    public bool IsOn
    {
        get => isOn();
        set
        {
            if (value != isOn())
            {
                set(value);
            }
        }
    }

    /// <summary>It was switched somewhere else (the tray or the quick menu).</summary>
    public void Refresh() => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(IsOn)));
}
