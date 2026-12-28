using MapleOverlay.Core.Settings;

namespace MapleOverlay.App.Modules;

/// <summary>
/// The order the player gave the features, kept in the global <c>module-order</c> section as a list of module ids.
/// It only changes how they are listed (the window's sidebar and the quick menu), never how they run. A module with no
/// saved position comes after the ones that have one, in registration order, so a new feature shows up at the end.
/// </summary>
internal sealed class ModuleOrder(ISettingsSection section)
{
    public const string SectionKey = "module-order";

    private readonly ISettingsSection _section = section ?? throw new ArgumentNullException(nameof(section));

    public IReadOnlyList<T> Sort<T>(IEnumerable<T> items, Func<T, string> id)
    {
        var saved = _section.Get<SavedOrder>().Ids;
        // OrderBy is stable, so the items with no position keep the order they came in.
        return items.OrderBy(i => saved.IndexOf(id(i)) is var at && at < 0 ? int.MaxValue : at).ToList();
    }

    /// <summary>
    /// Saves the features as they are now listed. A saved id that isn't among them (a feature this version doesn't have)
    /// is kept, after whichever one it followed, so going back to a version with it finds it where it was.
    /// </summary>
    public void Save(IReadOnlyList<string> shown)
    {
        ArgumentNullException.ThrowIfNull(shown);
        var saved = _section.Get<SavedOrder>();
        var ids = shown.ToList();
        var insertAt = 0;
        foreach (var id in saved.Ids)
        {
            var at = ids.IndexOf(id);
            if (at < 0)
            {
                ids.Insert(insertAt, id);
                at = insertAt;
            }
            insertAt = at + 1;
        }
        saved.Ids = ids;
        _section.Set(saved);
    }

    /// <summary>The JSON shape of the section: <c>{ "ids": ["summon-timers", "fatal"] }</c>.</summary>
    public sealed class SavedOrder
    {
        public List<string> Ids { get; set; } = [];
    }
}
