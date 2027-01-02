using MapleOverlay.Core.Alerts;
using Counting = MapleOverlay.Features.DamageGraph.Stats.Counting;
using SkillsView = MapleOverlay.Features.DamageGraph.Stats.SkillsView;

namespace MapleOverlay.Features.DamageGraph.Graph;

/// <summary>What can be shown, hidden and coloured in the graph, by key. The keys are in the settings file: never change one.</summary>
internal static class GraphKeys
{
    public const string Damage = "damage";
    public const string Total = "total";
    public const string BossHp = "boss-hp";
    public const string Burst = "burst";
    public const string MiniBurst = "mini-burst";

    /// <summary>A burst that Origin was used for. Origin's marks have its colour too.</summary>
    public const string Origin = "origin-burst";

    /// <summary>A burst or mini burst: which one wasn't read.</summary>
    public const string UnknownBurst = "unknown-burst";

    public const string Bind = "bind";
    public const string NoDamage = "no-damage";

    /// <summary>The veil under rows that lie over the chart. It only has an opacity.</summary>
    public const string RowVeil = "row-veil";

    private const string SkillPrefix = "skill:", BuffPrefix = "buff:", BarPrefix = "bar:";

    public static string Skill(string id) => SkillPrefix + id;

    /// <summary>
    /// The bind or a buff: its place in the rows and its colour; as something shown or see-through it means its shading in
    /// the chart (its bar has <see cref="Bar"/>).
    /// </summary>
    /// <param name="id">Null for the bind.</param>
    public static string Buff(string? id) => id is null ? Bind : BuffPrefix + id;

    /// <summary>The bar of the bind or a buff, from its <see cref="Buff"/> key.</summary>
    public static string Bar(string buff) => BarPrefix + (IdOf(buff) ?? Bind);

    /// <summary>The skill, buff or bind something belongs to: the <see cref="Buff"/> key of a <see cref="Bar"/>, else the key itself.</summary>
    public static string ThingOf(string key) =>
        !key.StartsWith(BarPrefix, StringComparison.Ordinal) ? key : key[BarPrefix.Length..] is Bind ? Bind : BuffPrefix + key[BarPrefix.Length..];

    /// <summary>What hides the thing with this key from its row.</summary>
    public static string InRow(string key) => IsSkill(key) ? key : Bar(key);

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

    /// <summary>How solid it is drawn at first, from 0 to 1: shading lets the lines through.</summary>
    public static double OpacityAtFirst(string key) => key switch
    {
        Burst or Origin or MiniBurst or UnknownBurst => 0.1,
        NoDamage => 0.22,
        RowVeil => 0.6,
        _ when key == Bind || IsBuff(key) => 0.16,
        _ => 1,
    };

    /// <summary>The bind's and the buffs' shading start hidden: the chart stays calm, and the bars show the times anyway.</summary>
    public static bool ShownAtFirst(string key) => key != Bind && !IsBuff(key);
}

/// <summary>How many lines and numbers the scales have. The numbers are in the settings file.</summary>
public enum GridLines
{
    Few = 0,
    Some = 1,
    Many = 2,

    /// <summary>The numbers of <see cref="Few"/> without their lines.</summary>
    None = 3,
}

/// <summary>What the fights in the Saved Fights window are under. The numbers are in the settings file.</summary>
[Flags]
public enum FightsBy
{
    Day = 0,
    Character = 1,
    Boss = 2,

    /// <summary>The bosses under each character.</summary>
    CharacterAndBoss = Character | Boss,
}

/// <summary>Where the graph window shows the fight's video. The numbers are in the settings file.</summary>
public enum VideoPlace
{
    /// <summary>Inside the chart, behind its lines.</summary>
    Behind = 0,

    /// <summary>Over the graph, which has the room under it.</summary>
    Above = 1,
}

/// <summary>A way to show fights that the player saved under a name.</summary>
public sealed class GraphSetup
{
    public string Name { get; set; } = "";

    /// <summary>Whose rows it holds; another character keeps its own.</summary>
    public string Character { get; set; } = "";

    public GraphOptions Look { get; set; } = new();
}

/// <summary>What the player said about a character's skills for the statistics. The ids are those of the fight's marks.</summary>
public sealed class StatChoices
{
    public const double MostBefore = 30, MostRorSeconds = 60, DefaultRorSeconds = 20, DefaultOriginBefore = 10;

    /// <summary>The skill whose use makes a burst an Origin burst; null if not chosen.</summary>
    public string? Origin { get; set; }

    /// <summary>A use up to this many seconds before a burst counts for it too: some classes use Origin first.</summary>
    public double OriginBefore { get; set; } = DefaultOriginBefore;

    /// <summary>The skill or buff that is Ring of Restraint; null if not chosen.</summary>
    public string? Ror { get; set; }

    /// <summary>How long it lasts, where its buff wasn't seen to disappear.</summary>
    public double RorSeconds { get; set; } = DefaultRorSeconds;
}

/// <summary>How the graph window shows a fight; remembered from one fight to the next.</summary>
public sealed class GraphOptions
{
    private Dictionary<string, bool> _shown = [];
    private Dictionary<string, string> _colors = [];
    private Dictionary<string, double> _opacities = [];
    private Dictionary<string, Dictionary<string, SkillShade>> _skillShades = [];
    private List<string> _recentColors = [];
    private Dictionary<string, List<GraphRow>> _rows = [];
    private HashSet<string> _unused = [], _openLists = [];
    private List<GraphSetup> _setups = [];
    private Dictionary<string, StatChoices> _stats = [];
    private Dictionary<string, string> _statsBuffs = [];
    private List<string> _bossNames = [];
    private Dictionary<string, BurstRules> _bursts = [];

    /// <summary>The boss's HP in a graph of its own under the damage instead of over it.</summary>
    public bool SeparateBossHp { get; set; }

    /// <summary>The scale of the damage per second upside down.</summary>
    public bool FlipDamage { get; set; }

    /// <summary>The scale of the total damage upside down.</summary>
    public bool FlipTotal { get; set; }

    /// <summary>The HP scale upside down.</summary>
    public bool FlipBossHp { get; set; }

    /// <summary>The HP counts down and the damage adds up over all phases, instead of both, and the DPS, starting over in each.</summary>
    public bool JoinPhases { get; set; } = true;

    /// <summary>The timeline leaves the transitions between phases out; with them it runs like a recording of the fight.</summary>
    public bool FoldTransitions { get; set; }

    public GridLines Grid { get; set; }

    /// <summary>The area under the damage per second is filled, not only its line drawn.</summary>
    public bool FillDamage { get; set; } = true;

    /// <summary>Each row has a thin line from one end to the other.</summary>
    public bool RowLines { get; set; }

    /// <summary>How wide the names right of the chart are: the chart has the rest.</summary>
    public double NamesWidth { get; set; } = FightGraphView.RightAtFirst;

    /// <summary>The chart's height; 0 for all there is room for.</summary>
    public double ChartHeight { get; set; }

    /// <summary>Graphs that share a window are beside each other instead of one under the other.</summary>
    public bool SideBySide { get; set; }

    /// <summary>Two graphs in a window show the same time at the same scale, and zoom and move together.</summary>
    public bool Sync { get; set; } = true;

    /// <summary>"Show and colours" opens in a window of its own instead of over the chart.</summary>
    public bool ShowInWindow { get; set; }

    /// <summary>The fight's linked video shows with the graph.</summary>
    public bool ShowVideo { get; set; }

    public VideoPlace VideoPlace { get; set; }

    /// <summary>How see-through the chart is over the video behind it, from 0 (as without a video) to 1 (gone).</summary>
    public double VideoTransparency { get; set; } = 0.5;

    /// <summary>The part of the height a video above the graph has.</summary>
    public double VideoShare { get; set; } = 0.55;

    // The settings file can be written by hand.
    internal double Transparency => double.IsNaN(VideoTransparency) ? 0.5 : Math.Clamp(VideoTransparency, 0, 1);

    internal double ShareOfVideo => double.IsNaN(VideoShare) ? 0.55 : Math.Clamp(VideoShare, 0.1, 0.9);

    /// <summary>The stats open in a window of their own instead of beside the graph.</summary>
    public bool StatsInWindow { get; set; }

    /// <summary>The stats leave out the time without damage.</summary>
    public bool StatsLeaveOut { get; set; } = true;

    /// <summary>The stats tell of the first seconds of each burst instead of all of it.</summary>
    public bool StatsFirst { get; set; }

    /// <summary>How many those are for bursts with Origin, and for all others.</summary>
    public double StatsOriginSeconds { get; set; } = Counting.OriginAtFirst;

    /// <inheritdoc cref="StatsOriginSeconds"/>
    public double StatsSeconds { get; set; } = Counting.AtFirst;

    /// <summary>How the stats show the skills.</summary>
    public SkillsView StatsSkills { get; set; }

    private List<string> _statsFolded = [];

    /// <summary>The sections of the stats that are folded to their heads.</summary>
    public List<string> StatsFolded { get => _statsFolded; set => _statsFolded = value ?? []; }

    internal Counting Counting => new(StatsLeaveOut, Seconds(StatsOriginSeconds, Counting.OriginAtFirst), Seconds(StatsSeconds, Counting.AtFirst));

    // The settings file can be written by hand.
    private static double Seconds(double chosen, double usual) => double.IsNaN(chosen) ? usual : Math.Clamp(chosen, Counting.Fewest, Counting.Most);

    /// <summary>Skills, buffs and the bind the player doesn't want in any graph, by key. They are recorded all the same.</summary>
    public HashSet<string> Unused { get => _unused; set => _unused = value ?? []; }

    /// <summary>The drop-downs of "Show and colours" that are open, by name.</summary>
    public HashSet<string> OpenLists { get => _openLists; set => _openLists = value ?? []; }

    /// <summary>The rows can't be moved, combined or resized, so nothing moves by accident.</summary>
    public bool Locked { get; set; }

    /// <summary>The damage per second is the average of the whole fight so far instead of the last <see cref="DpsSeconds"/>.</summary>
    public bool DpsOfWholeFight { get; set; }

    public double DpsSeconds { get; set; } = DpsWay.AtFirst;

    internal DpsWay Dps => DpsOfWholeFight ? DpsWay.WholeFight
        : new(double.IsNaN(DpsSeconds) ? DpsWay.AtFirst : Math.Clamp(DpsSeconds, DpsWay.Fewest, DpsWay.Most));

    /// <summary>The table under the graph is open.</summary>
    public bool TableOpen { get; set; }

    /// <summary>What the player showed or hid, by key; what isn't in it is as at first.</summary>
    public Dictionary<string, bool> Shown { get => _shown; set => _shown = value ?? []; }

    /// <summary>The colours the player picked, <c>#RRGGBB</c> by key.</summary>
    public Dictionary<string, string> Colors { get => _colors; set => _colors = value ?? []; }

    /// <summary>How solid the player wants things, from 0 to 1 by key; what isn't in it is as at first.</summary>
    public Dictionary<string, double> Opacities { get => _opacities; set => _opacities = value ?? []; }

    /// <summary>The colour each skill was given when it was first seen, by character id (empty for none) and skill id, so it keeps it from fight to fight.</summary>
    public Dictionary<string, Dictionary<string, SkillShade>> SkillShades { get => _skillShades; set => _skillShades = value ?? []; }

    /// <summary>The colours last picked in the colour picker, newest first.</summary>
    public List<string> RecentColors { get => _recentColors; set => _recentColors = value ?? []; }

    /// <summary>The rows as the player arranged them, by the character's id; a character without any has the usual ones.</summary>
    public Dictionary<string, List<GraphRow>> Rows { get => _rows; set => _rows = value ?? []; }

    /// <summary>What the statistics need to know, by character id (empty for none).</summary>
    public Dictionary<string, StatChoices> Stats { get => _stats; set => _stats = value ?? []; }

    /// <summary>The buff the stats tell each time of, by character id (empty for none). An empty one is the bind.</summary>
    public Dictionary<string, string> StatsBuffs { get => _statsBuffs; set => _statsBuffs = value ?? []; }

    /// <summary>How long a burst and a mini burst last from their button, where a character's own rules don't say otherwise.</summary>
    public double BurstSeconds { get; set; } = BurstWindows.BurstSeconds;

    public double MiniBurstSeconds { get; set; } = BurstWindows.MiniBurstSeconds;

    /// <summary>What counts as a burst, by character id (empty for none); a character without any has the usual.</summary>
    public Dictionary<string, BurstRules> Bursts { get => _bursts; set => _bursts = value ?? []; }

    /// <summary>What the Saved Fights window lists the fights under.</summary>
    public FightsBy FightsBy { get; set; }

    /// <summary>The names given to bosses so far, to pick from.</summary>
    public List<string> BossNames { get => _bossNames; set => _bossNames = value ?? []; }

    /// <summary>Remembers a boss's name. False if it was known.</summary>
    internal bool Remember(string? boss)
    {
        if (boss is null || BossNames.Contains(boss, StringComparer.CurrentCultureIgnoreCase))
        {
            return false;
        }
        BossNames.Add(boss);
        BossNames.Sort(StringComparer.CurrentCultureIgnoreCase);
        return true;
    }

    /// <summary>The setups the player saved, by name.</summary>
    public List<GraphSetup> Setups { get => _setups; set => _setups = value ?? []; }

    /// <summary>Saves how fights are shown now under a name, over a setup that has it already.</summary>
    internal void SaveSetup(string name, string character)
    {
        var look = new GraphOptions();
        look.TakeLook(this);
        if (Rows.TryGetValue(character, out var rows))
        {
            look.Rows[character] = Copy(rows);
        }
        DeleteSetup(name);
        Setups.Add(new GraphSetup { Name = name, Character = character, Look = look });
        Setups.Sort((a, b) => string.Compare(a.Name, b.Name, StringComparison.CurrentCultureIgnoreCase));
    }

    internal void DeleteSetup(string name) => Setups.RemoveAll(s => string.Equals(s.Name, name, StringComparison.CurrentCultureIgnoreCase));

    /// <summary>Shows fights as a saved setup does. Its rows are for its own character only: another one has other skills.</summary>
    internal void Use(GraphSetup setup, string character)
    {
        TakeLook(setup.Look);
        if (setup.Character != character)
        {
            return;
        }
        if (setup.Look.Rows.TryGetValue(character, out var rows))
        {
            Rows[character] = Copy(rows);
        }
        else
        {
            Rows.Remove(character);
        }
    }

    // Not what is about the windows rather than the graph, nor the rows.
    private void TakeLook(GraphOptions from)
    {
        (SeparateBossHp, FlipDamage, FlipTotal, FlipBossHp, JoinPhases) = (from.SeparateBossHp, from.FlipDamage, from.FlipTotal, from.FlipBossHp, from.JoinPhases);
        FoldTransitions = from.FoldTransitions;
        (Grid, FillDamage, RowLines, NamesWidth, ChartHeight) = (from.Grid, from.FillDamage, from.RowLines, from.NamesWidth, from.ChartHeight);
        (DpsOfWholeFight, DpsSeconds) = (from.DpsOfWholeFight, from.DpsSeconds);
        (Unused, Shown, Colors, Opacities) = ([.. from.Unused], new(from.Shown), new(from.Colors), new(from.Opacities));
    }

    private static List<GraphRow> Copy(IEnumerable<GraphRow> rows) =>
        [.. rows.Select(r => new GraphRow { Items = [.. r.Items], Place = r.Place, At = r.At, Height = r.Height, Dots = r.Dots, Stacked = r.Stacked, Hidden = r.Hidden })];

    /// <summary>
    /// The place of each buff among those it shares a line with now, so that they get different colours. Graphs open at the
    /// same time share the options: found anew by each before it takes its colours.
    /// </summary>
    internal Dictionary<string, int> SharedLines { get; } = new(StringComparer.Ordinal);

    internal void FindSharedLines(IEnumerable<GraphRow> rows)
    {
        SharedLines.Clear();
        foreach (var (key, place) in rows.Where(r => !r.Stacked && r.Items.Count > 1).SelectMany(r => r.Items.Where(GraphKeys.IsBuff).Select((key, i) => (key, i))))
        {
            SharedLines[key] = place;
        }
    }

    internal bool IsUnused(string key) => Unused.Contains(GraphKeys.ThingOf(key));

    /// <summary>Whether it was shown and is used.</summary>
    internal bool IsShown(string key) => !IsUnused(key) && (Shown.TryGetValue(key, out var shown) ? shown : GraphKeys.ShownAtFirst(key));

    internal double Opacity(string key) =>
        Opacities.TryGetValue(key, out var own) && !double.IsNaN(own) ? Math.Clamp(own, 0, 1) : GraphKeys.OpacityAtFirst(key);

    /// <summary>Gives each skill that has no colour yet its icon's, or another one away from the bursts' and the other skills'. True if one was given.</summary>
    /// <param name="iconColor">The colour of a skill's icon; null without an icon.</param>
    internal bool GiveColors(IReadOnlyList<string> skillIds, string character, Func<string, AlertColor?> iconColor)
    {
        if (!SkillShades.TryGetValue(character, out var own) || own is null)
        {
            SkillShades[character] = own = [];
        }
        // Those of both themes, so that a skill has one colour in both.
        string[] bursts = [.. new[] { GraphKeys.Burst, GraphKeys.Origin, GraphKeys.MiniBurst }.SelectMany(k => new[] { true, false }.Select(dark => new GraphColors(this, dark).Hex(k))).Distinct()];
        return Graph.SkillShades.Give(own, skillIds, iconColor, bursts);
    }
}
