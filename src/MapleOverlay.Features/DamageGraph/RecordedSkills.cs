using System.Text.Json;
using System.Text.Json.Serialization;
using MapleOverlay.Core;
using MapleOverlay.Features.Common;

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

    /// <summary>
    /// The slots picked here for the bursts, Origin and Ascent. The bursts have ids of their own, so that no other feature takes
    /// their events for those of a button it watches; a fight has them under the usual ids (<see cref="IdInFight"/>).
    /// </summary>
    public const string BurstId = IdPrefix + "burst", MiniBurstId = IdPrefix + "mini-burst", OriginId = IdPrefix + "origin", AscentId = IdPrefix + "ascent";

    public static string IdInFight(string id) => id switch { BurstId => BurstCooldowns.BurstId, MiniBurstId => BurstCooldowns.MiniBurstId, _ => id };

    public string Id { get; set; } = "";

    public string Name { get; set; } = "";

    public QuickslotSlot? Slot { get; set; }

    /// <summary>
    /// The slot shows how many uses are left in its corner and doesn't go dark on every use: each step that number goes
    /// down is a use, and the slot going dark is not looked at.
    /// </summary>
    public bool HasCharges { get; set; }

    public const int ChargesLimit = 20;

    /// <summary>How many every Ascent has.</summary>
    public const int AscentCharges = 3;

    /// <summary>The most charges it can have: a higher number read on its slot is wrong.</summary>
    public int MostCharges { get; set; } = 3;

    /// <summary>The quickslot cell as it looked when picked.</summary>
    public RecordedPicture? Picture { get; set; }
}

/// <summary>One buff or summon recorded in fights that never alerts, known by its calibrated icon.</summary>
public sealed class RecordedBuff
{
    /// <summary>The ids of icons boxed for this list start with this. Ids are in saved fights: never change it.</summary>
    public const string IdPrefix = "damage-graph-buff-";

    /// <summary>The icon's id: one of this list's own, or that of a feature it is switched off in, whose icon is used.</summary>
    public string Id { get; set; } = "";

    public string Name { get; set; } = "";

    internal static bool HasWord(string name, string word) =>
        name.Split(' ', '-', '(', ')').Select(w => w.TrimEnd('0', '1', '2', '3', '4', '5', '6', '7', '8', '9')).Contains(word, StringComparer.OrdinalIgnoreCase);
}

/// <summary>An Oz ring or a pot: a row that is always there, with a buff icon all characters share.</summary>
/// <param name="Key">It is in the settings: never change it.</param>
/// <param name="Says">Whether a buff's name says that it is this ring.</param>
internal sealed record OzRing(string Key, string Name, Func<string, bool> Says)
{
    /// <summary>"Restraint" or "RoR", also with a level as in "RoR4".</summary>
    public static OzRing Restraint { get; } = new("restraint", "Ring of Restraint",
        name => RecordedBuff.HasWord(name, "ror") || RecordedBuff.HasWord(name, "restraint"));

    /// <summary>Listed with the bursts.</summary>
    public static IReadOnlyList<OzRing> Rings { get; } = [Restraint];

    /// <summary>Listed first among the buffs.</summary>
    public static IReadOnlyList<OzRing> Pots { get; } =
    [
        new("sayram", "Sayram's Pot", name => name.Contains("sayram", StringComparison.OrdinalIgnoreCase)),
        new("collector", "Collector's Pot", name => name.Contains("collector", StringComparison.OrdinalIgnoreCase)),
    ];

    public static IReadOnlyList<OzRing> All { get; } = [.. Rings, .. Pots];
}

/// <summary>A character's recorded skills and buffs.</summary>
public sealed class RecordedSkillsSettings
{
    public List<RecordedSkill> Skills { get; set; } = [];

    public List<RecordedBuff> Buffs { get; set; } = [];

    /// <summary>The slots of the burst, the mini burst, Origin and Ascent, as far as they were picked.</summary>
    public List<RecordedSkill> Bursts { get; set; } = [];

    /// <summary>The ids of what other features have on and the player doesn't want in fights.</summary>
    public HashSet<string> LeftOut { get; set; } = [];

    /// <summary>The <see cref="OzRing.Key"/>s of the rings the character has had: one that was removed isn't given again.</summary>
    public HashSet<string> HadRings { get; set; } = [];

    /// <summary>Whatever else is in the section, kept as it is when this is saved.</summary>
    [JsonExtensionData]
    public Dictionary<string, JsonElement>? Others { get; set; }
}

/// <summary>
/// Shared by all characters: the number of the next skill or buff, so that an id is never given out twice, and the icons of
/// the Oz rings.
/// </summary>
public sealed class RecordedSkillsShared
{
    public int NextNumber { get; set; } = 1;

    /// <summary>For each <see cref="OzRing.Key"/> the id of the icon every character records, once one is known.</summary>
    public Dictionary<string, string> Rings { get; set; } = [];

    /// <summary>Whatever else is in the module's section, kept as it is when this is saved.</summary>
    [JsonExtensionData]
    public Dictionary<string, JsonElement>? Others { get; set; }
}

/// <summary>
/// Whose use a <c>SkillUsed</c> is, when more than one feature watches the same quickslot: a fight gets each use once.
/// </summary>
/// <param name="own">The module's own skills now.</param>
/// <param name="others">What the other features have set up now.</param>
/// <param name="ownBuffs">The module's own buffs now.</param>
internal sealed class UseSources(
    Func<IReadOnlyList<RecordedSkill>> own, Func<IReadOnlyList<WatchedFeature>> others, Func<IReadOnlyList<RecordedBuff>> ownBuffs)
{
    /// <summary>
    /// False for a slot of an own skill with charges, or of another feature's whose count tells its uses, for all but that
    /// skill, and for any feature but the first
    /// that watches the slot: the other features come before this module, so a skill in both keeps the id it always had.
    /// </summary>
    public bool Counts(string skillId)
    {
        var ownSkill = own().FirstOrDefault(s => s.Id == skillId);
        var on = others().Where(f => f.IsOn).ToList();
        // Watched all the same if it is only left out of fights. A burst that is off there can have its slot picked here.
        if (ownSkill is null && !IsBurstButton(skillId) && on.SelectMany(f => f.Items).FirstOrDefault(i => i.Id == skillId) is { IsOn: false })
        {
            return false;
        }
        var slot = ownSkill is not null ? ownSkill.Slot : on.SelectMany(f => f.Items).FirstOrDefault(i => i.Id == skillId)?.Slot;
        if (slot is null)
        {
            return true;
        }
        // The slot picked for Origin or Ascent is theirs, whatever else watches it.
        if (own().FirstOrDefault(s => s.Slot == slot && s.Id is RecordedSkill.OriginId or RecordedSkill.AscentId) is { } picked)
        {
            return picked.Id == skillId && !picked.HasCharges;
        }
        if (own().Any(s => s.HasCharges && s.Slot == slot))
        {
            return false;
        }
        if (on.SelectMany(f => f.Items).FirstOrDefault(i => i is { IsOn: true, TicksDown: true } && i.Slot == slot) is { } counted)
        {
            return counted.Id == skillId;
        }
        var first = on.FirstOrDefault(f => f.Items.Any(i => i.Slot == slot));
        return first is null || first.Items.Any(i => i.Id == skillId);
    }

    private static bool IsBurstButton(string id) => id is BurstCooldowns.BurstId or BurstCooldowns.MiniBurstId;

    /// <summary>
    /// Whether a buff is recorded: one that is switched on where it is set up, or in the module's own list. Any other icon may
    /// be seen all the same (one the Charge Tracker follows). The bursts' buffs always count, as they tell which burst it was.
    /// </summary>
    public bool CountsBuff(string id)
    {
        return BurstCooldowns.IsBurstBuff(id) || ownBuffs().Any(b => b.Id == id) || others().Any(f => f.IsOn && f.Items.Any(i => i.Id == id && i.IsOn));
    }

    /// <summary>What another feature has set up under an id, if both are switched on.</summary>
    public WatchedItem? OnElsewhere(string id) => others().Where(f => f.IsOn).SelectMany(f => f.Items).FirstOrDefault(i => i.Id == id && i.IsOn);

    public string? NameOf(string id) => Find(id)?.Name;

    /// <summary>The skill, buff or summon with an id, as it is set up now; null if nothing is.</summary>
    public WatchedItem? Find(string id) =>
        own().FirstOrDefault(s => s.Id == id) is { } skill
            ? new WatchedItem(skill.Id, skill.Name, skill.Slot, Picture: skill.Picture?.ToImage())
            : ownBuffs().FirstOrDefault(b => b.Id == id) is { } buff
            ? new WatchedItem(buff.Id, buff.Name, IsBuff: true, Picture: Elsewhere(id)?.Picture)
            : Elsewhere(id);

    private WatchedItem? Elsewhere(string id) => others().SelectMany(f => f.Items).FirstOrDefault(i => i.Id == id);
}
