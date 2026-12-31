using MapleOverlay.Core.Settings;

namespace MapleOverlay.App.Quickslots;

/// <summary>
/// The quickslot bar of the active character, as each can have it set differently in the game. A character who hasn't
/// confirmed one goes by the shared section: the bar as it was before characters had their own, or the first one confirmed.
/// </summary>
/// <param name="own">The active character's section; null while there is no character yet.</param>
internal sealed class CharacterBarSection(ISettingsSection shared, Func<ISettingsSection?> own) : ISettingsSection
{
    public string Key => shared.Key;

    public T Get<T>() where T : class, new() =>
        own()?.Get<T>() is { } mine && mine is QuickslotBarSettings { Confirmed: true } ? mine : shared.Get<T>();

    public void Set<T>(T value) where T : class
    {
        var section = own();
        section?.Set(value);
        if (section is null || !shared.Get<QuickslotBarSettings>().Confirmed)
        {
            shared.Set(value);
        }
    }
}
