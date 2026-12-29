using MapleOverlay.Features.DamageGraph.Stats;

namespace MapleOverlay.Features.DamageGraph.Graph;

/// <summary>Steps through the saved fights, skipping files that can't be read. Looks at the folder anew at each step.</summary>
/// <param name="figures">What was worked out of fights read before, to compare with; shared by all that show the same fights.</param>
internal sealed class FightBrowser(IFightStore store, FightFiguresCache? figures = null)
{
    private string? _name;

    public IFightStore Store => store;

    public FightFiguresCache Figures { get; } = figures ?? new FightFiguresCache();

    /// <summary>The name of the fight shown now, or null.</summary>
    public string? Name => _name;

    /// <summary>The names of all fights, newest first.</summary>
    public IReadOnlyList<string> Names => store.List();

    /// <summary>The fight shown now, or null.</summary>
    public SavedFight? Current { get; private set; }

    /// <summary>False once a step that way found nothing; a newly saved fight makes a newer one possible again.</summary>
    public bool HasOlder { get; private set; }

    public bool HasNewer { get; private set; }

    /// <summary>Goes to the newest fight. False, with nothing changed, if there is none.</summary>
    public bool Newest() => MoveTo(store.List());

    public bool Older() => MoveTo(store.List().Where(IsOlder));

    public bool Newer() => MoveTo(store.List().Where(IsNewer).Reverse());

    /// <summary>One more for the same fights, not at any yet.</summary>
    public FightBrowser Another() => new(store, Figures);

    /// <summary>One fight without going to it; null if it can't be read.</summary>
    public SavedFight? Read(string name) => store.Load(name);

    /// <summary>Goes to a fight. False, with nothing changed, if it can't be read.</summary>
    public bool Go(string name)
    {
        if (store.Load(name) is not { } fight)
        {
            return false;
        }
        (_name, Current) = (name, fight);
        Refresh();
        return true;
    }

    /// <summary>Looks again whether there are fights on both sides, after one was saved.</summary>
    public void Refresh()
    {
        var names = store.List();
        HasOlder = names.Any(IsOlder);
        HasNewer = names.Any(IsNewer);
    }

    private bool IsOlder(string name) => _name is not null && string.CompareOrdinal(name, _name) < 0;

    private bool IsNewer(string name) => _name is not null && string.CompareOrdinal(name, _name) > 0;

    private bool MoveTo(IEnumerable<string> names)
    {
        var found = false;
        var tried = names.ToList();
        foreach (var name in tried)
        {
            if (store.Load(name) is { } fight)
            {
                (_name, Current, found) = (name, fight, true);
                break;
            }
        }
        Refresh();
        if (!found && tried.Count > 0 && _name is not null)
        {
            // Only unreadable files that way: nothing to go to.
            HasOlder &= !tried.TrueForAll(IsOlder);
            HasNewer &= !tried.TrueForAll(IsNewer);
        }
        return found;
    }
}
