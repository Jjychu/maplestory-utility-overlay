using System.Text.Json;
using System.Text.Json.Serialization;
using MapleOverlay.Core;

namespace MapleOverlay.Features.DamageGraph;

/// <summary>A picture of a quickslot cell as it is saved.</summary>
public sealed class RecordedPicture
{
    public int Width { get; set; }

    public int Height { get; set; }

    public byte[] Bgra { get; set; } = [];

    public static RecordedPicture? From(TemplateImageData? image) =>
        image is null ? null : new RecordedPicture { Width = image.Width, Height = image.Height, Bgra = image.Bgra.ToArray() };

    public TemplateImageData? ToImage() =>
        Width > 0 && Height > 0 && Bgra is not null && Bgra.Length == Width * Height * 4 ? new TemplateImageData(Width, Height, Bgra) : null;
}

/// <summary>One skill whose uses are recorded in fights and that never alerts.</summary>
public sealed class RecordedSkill
{
    /// <summary>Every id starts with this. Ids are in saved fights: never change it.</summary>
    public const string IdPrefix = "damage-graph-";

    public string Id { get; set; } = "";

    public string Name { get; set; } = "";

    public QuickslotSlot? Slot { get; set; }

    /// <summary>
    /// The slot shows how many uses are left in its corner and doesn't go dark on every use: each step that number goes
    /// down is a use, and the slot going dark is not looked at.
    /// </summary>
    public bool HasCharges { get; set; }

    /// <summary>The quickslot cell as it looked when picked.</summary>
    public RecordedPicture? Picture { get; set; }
}

/// <summary>A character's recorded skills.</summary>
public sealed class RecordedSkillsSettings
{
    public List<RecordedSkill> Skills { get; set; } = [];

    /// <summary>Whatever else is in the section, kept as it is when this is saved.</summary>
    [JsonExtensionData]
    public Dictionary<string, JsonElement>? Others { get; set; }
}

/// <summary>Shared by all characters: the number of the next skill, so that an id is never given out twice.</summary>
public sealed class RecordedSkillsShared
{
    public int NextNumber { get; set; } = 1;

    /// <summary>Whatever else is in the module's section, kept as it is when this is saved.</summary>
    [JsonExtensionData]
    public Dictionary<string, JsonElement>? Others { get; set; }
}

/// <summary>
/// Whose use a <c>SkillUsed</c> is, when more than one feature watches the same quickslot: a fight gets each use once.
/// </summary>
/// <param name="own">The module's own skills now.</param>
/// <param name="others">What the other features have set up now.</param>
internal sealed class UseSources(Func<IReadOnlyList<RecordedSkill>> own, Func<IReadOnlyList<WatchedFeature>> others)
{
    /// <summary>
    /// False for a slot of an own skill with charges (its count is what tells a use), and for any feature but the first
    /// that watches the slot: the other features come before this module, so a skill in both keeps the id it always had.
    /// </summary>
    public bool Counts(string skillId)
    {
        var ownSkill = own().FirstOrDefault(s => s.Id == skillId);
        var on = others().Where(f => f.IsOn).ToList();
        var slot = ownSkill is not null ? ownSkill.Slot : on.SelectMany(f => f.Items).FirstOrDefault(i => i.Id == skillId)?.Slot;
        if (slot is null)
        {
            return true;
        }
        if (own().Any(s => s.HasCharges && s.Slot == slot))
        {
            return false;
        }
        var first = on.FirstOrDefault(f => f.Items.Any(i => i.Slot == slot));
        return first is null || first.Items.Any(i => i.Id == skillId);
    }

    public string? NameOf(string id) => Find(id)?.Name;

    /// <summary>The skill, buff or summon with an id, as it is set up now; null if nothing is.</summary>
    public WatchedItem? Find(string id) =>
        own().FirstOrDefault(s => s.Id == id) is { } skill
            ? new WatchedItem(skill.Id, skill.Name, skill.Slot, Picture: skill.Picture?.ToImage())
            : others().SelectMany(f => f.Items).FirstOrDefault(i => i.Id == id);
}
