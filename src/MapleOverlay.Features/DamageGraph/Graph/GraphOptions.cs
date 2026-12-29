namespace MapleOverlay.Features.DamageGraph.Graph;

/// <summary>What can be shown, hidden and coloured in the graph, by key. The keys are in the settings file: never change one.</summary>
internal static class GraphKeys
{
    public const string Damage = "damage";
    public const string Total = "total";
    public const string BossHp = "boss-hp";
    public const string Burst = "burst";
    public const string MiniBurst = "mini-burst";

    /// <summary>A burst or mini burst: which one wasn't read.</summary>
    public const string UnknownBurst = "unknown-burst";

    public const string Bind = "bind";
    public const string NoDamage = "no-damage";

    private const string SkillPrefix = "skill:", BuffPrefix = "buff:";

    public static string Skill(string id) => SkillPrefix + id;

    /// <param name="id">Null for the bind.</param>
    public static string Buff(string? id) => id is null ? Bind : BuffPrefix + id;

    public static string Of(BurstKind kind) => kind switch
    {
        BurstKind.Burst => Burst,
        BurstKind.MiniBurst => MiniBurst,
        _ => UnknownBurst,
    };

    public static bool IsSkill(string key) => key.StartsWith(SkillPrefix, StringComparison.Ordinal);

    /// <summary>The id a skill's, a buff's or the bind's key was made from.</summary>
    public static string? IdOf(string key) => key == Bind ? null : key[(key.IndexOf(':') + 1)..];

    public static bool IsBuff(string key) => key.StartsWith(BuffPrefix, StringComparison.Ordinal);

    /// <summary>The bind's and the buffs' shading and the total start hidden: the chart stays calm, and the bars show the times anyway.</summary>
    public static bool ShownAtFirst(string key) => key is not (Total or Bind) && !IsBuff(key);
}

/// <summary>How the graph window shows a fight; remembered from one fight to the next.</summary>
public sealed class GraphOptions
{
    private Dictionary<string, bool> _shown = [];
    private Dictionary<string, string> _colors = [];
    private Dictionary<string, int> _skillColors = [];
    private List<string> _recentColors = [];
    private Dictionary<string, List<GraphRow>> _rows = [];

    /// <summary>The boss's HP in a graph of its own under the damage instead of over it.</summary>
    public bool SeparateBossHp { get; set; }

    /// <summary>The scale of the damage per second upside down.</summary>
    public bool FlipDamage { get; set; }

    /// <summary>The scale of the total damage upside down.</summary>
    public bool FlipTotal { get; set; }

    /// <summary>The HP scale upside down.</summary>
    public bool FlipBossHp { get; set; }

    /// <summary>The HP counts down over all phases instead of starting again at 100% in each.</summary>
    public bool JoinPhases { get; set; } = true;

    /// <summary>The table under the graph is open.</summary>
    public bool TableOpen { get; set; }

    /// <summary>What the player showed or hid, by key; what isn't in it is as at first.</summary>
    public Dictionary<string, bool> Shown { get => _shown; set => _shown = value ?? []; }

    /// <summary>The colours the player picked, <c>#RRGGBB</c> by key.</summary>
    public Dictionary<string, string> Colors { get => _colors; set => _colors = value ?? []; }

    /// <summary>Which ready-made colour each skill was given when it was first seen, so it keeps it from fight to fight.</summary>
    public Dictionary<string, int> SkillColors { get => _skillColors; set => _skillColors = value ?? []; }

    /// <summary>The colours last picked in the colour picker, newest first.</summary>
    public List<string> RecentColors { get => _recentColors; set => _recentColors = value ?? []; }

    /// <summary>The rows as the player arranged them, by the character's id; a character without any has the usual ones.</summary>
    public Dictionary<string, List<GraphRow>> Rows { get => _rows; set => _rows = value ?? []; }

    internal bool IsShown(string key) => Shown.TryGetValue(key, out var shown) ? shown : GraphKeys.ShownAtFirst(key);

    /// <summary>Gives each skill without a colour the one that the fewest others in this fight have. True if one was given.</summary>
    internal bool GiveColors(IReadOnlyList<string> skillIds)
    {
        var given = false;
        foreach (var id in skillIds.Where(id => !SkillColors.ContainsKey(id)).ToList())
        {
            SkillColors[id] = Enumerable.Range(0, GraphColors.SkillCount)
                .MinBy(i => (skillIds.Count(other => SkillColors.TryGetValue(other, out var index) && index == i), i));
            given = true;
        }
        return given;
    }
}
