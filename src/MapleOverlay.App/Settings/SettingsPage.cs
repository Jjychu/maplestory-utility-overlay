using System.ComponentModel;
using MapleOverlay.Core;

namespace MapleOverlay.App.Settings;

/// <summary>One entry in the window's sidebar: a title and the content shown when it is selected.</summary>
internal sealed record SettingsPage(string Title, object Content) : INotifyPropertyChanged
{
    private string? _group;

    public event PropertyChangedEventHandler? PropertyChanged;

    /// <summary>The group heading above this entry, for the first one of a group. It moves when the features are reordered.</summary>
    public string? Group
    {
        get => _group;
        set
        {
            if (_group != value)
            {
                _group = value;
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Group)));
            }
        }
    }

    private SettingsPage(SettingsPage original)
    {
        (Title, Content, _group) = (original.Title, original.Content, original._group);
        (Switch, ModuleId) = (original.Switch, original.ModuleId);
    }

    // A page is itself, not its values: the sidebar finds and selects it by this while its heading changes.
    public bool Equals(SettingsPage? other) => ReferenceEquals(this, other);

    public override int GetHashCode() => System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(this);

    /// <summary>The page's picture in the Compact rail.</summary>
    public string Glyph => PageIcons.For(Title);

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
