using System.Text.Json;
using MapleOverlay.Core;
using MapleOverlay.Core.Settings;

namespace MapleOverlay.App.Characters;

/// <summary>One character: a short stable id and the player's name for it (kept only in the settings file).</summary>
public sealed class Character
{
    public string Id { get; set; } = "";

    public string Name { get; set; } = "";
}

/// <summary>The global <c>characters</c> settings section.</summary>
public sealed class CharacterList
{
    public const string SectionKey = "characters";

    public int NextNumber { get; set; } = 1;

    public string ActiveId { get; set; } = "";

    public List<Character> Characters { get; set; } = [];
}

/// <summary>
/// The player's characters and the data modules keep per character (one global settings section per character and
/// module). There is always at least one character, and one of them is active.
/// </summary>
internal sealed class CharacterStore
{
    public const int MaxNameLength = 40;

    private readonly ISettingsStore _store;
    private readonly IReadOnlyList<string> _moduleIds;
    private readonly ISettingsSection _section;
    private readonly CharacterList _list;

    /// <param name="moduleIds">The modules that keep data per character.</param>
    public CharacterStore(ISettingsStore store, IReadOnlyList<string> moduleIds)
    {
        _store = store ?? throw new ArgumentNullException(nameof(store));
        _moduleIds = moduleIds ?? throw new ArgumentNullException(nameof(moduleIds));
        _section = store.Global(CharacterList.SectionKey);
        _list = _section.Get<CharacterList>();
        _list.Characters = (_list.Characters ?? []).Where(c => c is { Id.Length: > 0 }).DistinctBy(c => c.Id).ToList();
        if (_list.Characters.Count == 0)
        {
            AddFirst();
        }
        else if (_list.Characters.All(c => c.Id != _list.ActiveId))
        {
            _list.ActiveId = _list.Characters[0].Id;
        }
    }

    /// <summary>Raised after any change to the list or the active character.</summary>
    public event EventHandler? Changed;

    public IReadOnlyList<Character> Characters => _list.Characters;

    public Character Active => _list.Characters.First(c => c.Id == _list.ActiveId);

    /// <summary>The module's data for whichever character is active.</summary>
    public ICharacterData DataFor(string moduleId) => new Data(this, moduleId);

    /// <summary>Every character's saved data for a module.</summary>
    public IEnumerable<ISettingsSection> SectionsFor(string moduleId) => _list.Characters.Select(c => SectionOf(c.Id, moduleId)).ToList();

    /// <summary>One character's saved data for a module, whether or not it is the active one.</summary>
    public ISettingsSection SectionFor(string characterId, string moduleId) => SectionOf(characterId, moduleId);

    public void Select(string id)
    {
        if (id != _list.ActiveId && _list.Characters.Any(c => c.Id == id))
        {
            _list.ActiveId = id;
            Save();
        }
    }

    /// <summary>Adds a character, empty or with a copy of another one's data, and switches to it.</summary>
    /// <param name="copyFromId">The character to copy; null or unknown starts empty.</param>
    public Character Create(string name, string? copyFromId = null)
    {
        var source = _list.Characters.Any(c => c.Id == copyFromId) ? copyFromId : null;
        var character = new Character { Id = $"character-{_list.NextNumber++}", Name = Clean(name) };
        foreach (var moduleId in _moduleIds)
        {
            var data = source is null ? [] : SectionOf(source, moduleId).Get<Dictionary<string, JsonElement>>();
            SectionOf(character.Id, moduleId).Set(data);
        }
        _list.Characters.Add(character);
        _list.ActiveId = character.Id;
        Save();
        return character;
    }

    public void Rename(string id, string name)
    {
        if (_list.Characters.FirstOrDefault(c => c.Id == id) is { } character)
        {
            character.Name = Clean(name);
            Save();
        }
    }

    /// <summary>
    /// Moves a character to <paramref name="newIndex"/> (clamped to the list) and saves the order. The active
    /// character stays active. Returns false when nothing moved.
    /// </summary>
    public bool Move(string id, int newIndex)
    {
        var from = _list.Characters.FindIndex(c => c.Id == id);
        if (from < 0)
        {
            return false;
        }
        var to = Math.Clamp(newIndex, 0, _list.Characters.Count - 1);
        if (to == from)
        {
            return false;
        }
        var character = _list.Characters[from];
        _list.Characters.RemoveAt(from);
        _list.Characters.Insert(to, character);
        Save();
        return true;
    }

    /// <summary>Removes a character and its data. The last one can't be removed.</summary>
    public bool Delete(string id)
    {
        if (_list.Characters.Count < 2 || _list.Characters.RemoveAll(c => c.Id == id) == 0)
        {
            return false;
        }
        foreach (var moduleId in _moduleIds)
        {
            SectionOf(id, moduleId).Set(new Dictionary<string, JsonElement>());
        }
        if (_list.ActiveId == id)
        {
            _list.ActiveId = _list.Characters[0].Id;
        }
        Save();
        return true;
    }

    /// <summary>
    /// Characters are new: the watched skills saved before them (in the module's own section) become the first
    /// character's, and are removed from there.
    /// </summary>
    private void AddFirst()
    {
        var first = new Character { Id = "character-1", Name = "Character 1" };
        _list.Characters.Add(first);
        _list.ActiveId = first.Id;
        _list.NextNumber = 2;
        foreach (var moduleId in _moduleIds)
        {
            var module = _store.Module(moduleId);
            var values = module.Get<Dictionary<string, JsonElement>>();
            if (values.TryGetValue("skills", out var skills))
            {
                SectionOf(first.Id, moduleId).Set(new Dictionary<string, JsonElement> { ["skills"] = skills });
                values.Remove("skills");
                module.Set(values);
            }
        }
        _section.Set(_list);
    }

    private static string Clean(string name)
    {
        var trimmed = (name ?? "").Trim();
        return trimmed.Length == 0 ? "Character" : trimmed[..Math.Min(trimmed.Length, MaxNameLength)];
    }

    private ISettingsSection SectionOf(string characterId, string moduleId) => _store.Global($"{characterId}-{moduleId}");

    private void Save()
    {
        _section.Set(_list);
        Changed?.Invoke(this, EventArgs.Empty);
    }

    private sealed class Data(CharacterStore store, string moduleId) : ICharacterData
    {
        public string Id => store.Active.Id;

        public string Name => store.Active.Name;

        public string? NameOf(string id) => store.Characters.FirstOrDefault(c => c.Id == id)?.Name;

        public ISettingsSection Settings => store.SectionOf(store.Active.Id, moduleId);

        public event EventHandler? Changed
        {
            add => store.Changed += value;
            remove => store.Changed -= value;
        }
    }
}
