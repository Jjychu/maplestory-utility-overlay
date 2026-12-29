using MapleOverlay.Features.DamageGraph;
using MapleOverlay.Features.DamageGraph.Graph;
using MapleOverlay.Features.DamageGraph.Stats;

namespace MapleOverlay.App.Tests.DamageGraph;

/// <summary>Made-up statistics to show. They don't add up with the readings of the invented fights.</summary>
internal static class InventedStats
{
    private const double Trillion = 1e12;

    /// <summary>A boss fight with everything chosen and nearly everything read.</summary>
    public static StatsPage Full() => Page(InventedFights.ThreePhases() with { Names = Names, Boss = "Pink Bean" }, new FightStats
    {
        Length = 286, ReadShare = 0.96, Damage = Exact(1286.4 * Trillion), Dps = 4.9 * Trillion, ActiveDps = 5.42 * Trillion, ActiveSeconds = 237,
        BurstShare = Exact(0.524), MiniBurstShare = Exact(0.142), UnknownShare = Exact(0.061), OutsideShare = Exact(0.273),
        BurstDps = 8.6 * Trillion, MiniBurstDps = 5.1 * Trillion, NormalDps = 2.8 * Trillion,
        Bursts =
        [
            new(BurstKind.Burst, 1, new Span(5, 35), true, Exact(231.8 * Trillion), Exact(0.18), Opening(121, 163, 190), Exact(41.2), 0.146),
            new(BurstKind.MiniBurst, 1, new Span(64, 84), false, Exact(102.4 * Trillion), Exact(0.08), Opening(78, 102, null), Exact(17.9), 0),
            new(BurstKind.Burst, 2, new Span(126, 156), false, Exact(271.3 * Trillion), Exact(0.211), Opening(148, 196, 224), Exact(39.5), 0),
            new(BurstKind.Unknown, 1, new Span(190, 210), false, new Amount(78.2 * Trillion, Certainty.AtLeast), new Amount(0.061, Certainty.AtLeast), Opening(null, null, null), new Amount(12.4, Certainty.AtLeast), null),
            new(BurstKind.Burst, 3, new Span(248, 278), true, Exact(171 * Trillion), Exact(0.133), Opening(93, 122, 143), Exact(26.1), 0.37),
        ],
        Groups =
        [
            new("Bursts", 3, 224.7 * Trillion, 271.3 * Trillion, 171 * Trillion, Average(120.7, 160.3, 185.7)),
            new("With Origin", 2, 201.4 * Trillion, 231.8 * Trillion, 171 * Trillion, Average(107, 142.5, 166.5)),
            new("Without Origin", 1, 271.3 * Trillion, 271.3 * Trillion, 271.3 * Trillion, Average(148, 196, 224)),
            new("Mini bursts", 1, 102.4 * Trillion, 102.4 * Trillion, 102.4 * Trillion, Average(78, 102, null)),
        ],
        Binds =
        [
            new(new Span(7, 17), Exact(96.1 * Trillion), Exact(0.075)) { InBurst = 10 },
            new(new Span(128, 138), Exact(118.7 * Trillion), Exact(0.092)) { InBurst = 7.4 },
        ],
        BindSeconds = 20, BindDamage = Exact(214.8 * Trillion), BindShare = Exact(0.167),
        Ror =
        [
            new(new Span(8, 23), Exact(134.5 * Trillion), Exact(0.105)) { InBurst = 15 },
            new(new Span(127, 142), Exact(161.9 * Trillion), Exact(0.126)) { InBurst = 15 },
        ],
        RorDamage = Exact(296.4 * Trillion), RorShare = Exact(0.23),
        NoDamage = [new(41, 45.5), new(98, 106.2), new(220, 223)],
        HasReadyTimes = true,
        Parts =
        [
            new(BurstKind.Burst, 1, new Span(5, 35), Exact(231.8 * Trillion), Exact(0.18), 7.7 * Trillion, [("skill-notifier-33", 1), ("charge-3", 1), ("skill-notifier-1", 5), ("skill-notifier-2", 2)]),
            new(null, 1, new Span(35, 64), Exact(70.1 * Trillion), Exact(0.054), 2.7 * Trillion, [("skill-notifier-1", 3), ("skill-notifier-4", 1)]),
            new(BurstKind.MiniBurst, 1, new Span(64, 84), Exact(102.4 * Trillion), Exact(0.08), 5.1 * Trillion, [("skill-notifier-2", 2), ("skill-notifier-1", 2)]),
            new(null, 2, new Span(84, 126), new Amount(64 * Trillion, Certainty.AtLeast), new Amount(0.05, Certainty.AtLeast), null, []),
        ],
        Skills =
        [
            new("skill-notifier-1", 24, 11, 0.6, 0) { OffCooldown = 17, FromSkips = 7 }, new("skill-notifier-2", 13, 6, 1.8, 1) { OffCooldown = 9, FromSkips = 3 },
            new("skill-notifier-4", 8, 3, 6.2, 2) { OffCooldown = 8, FromSkips = 0 }, new("charge-3", 10, 4, 2.4, 1) { OffCooldown = 10, FromSkips = 0 }, new("skill-notifier-33", 4, 2, null, null),
        ],
        Buffs = [new("fatal", 95, 0.365), new("charge-1", 90, 0.346), new("summon-janus", 180, 0.692)],
    }, new StatChoices { Origin = "skill-notifier-33", OriginBefore = 3, Ror = "charge-3" });

    /// <summary>An older boss fight of which little was read, with nothing chosen.</summary>
    public static StatsPage Little() => Page(InventedFights.OnePhase() with { StartedUtc = new DateTimeOffset(2026, 1, 1, 12, 0, 0, TimeSpan.Zero) }, new FightStats
    {
        Length = 112, ReadShare = 0.41, Damage = new Amount(190.2 * Trillion, Certainty.AtLeast), ActiveDps = 4.1 * Trillion, ActiveSeconds = 46,
        BurstShare = new Amount(0.48, Certainty.AtMost), MiniBurstShare = null, OutsideShare = new Amount(0.52, Certainty.AtLeast),
        BurstDps = 6.6 * Trillion, NormalDps = 2.9 * Trillion,
        Bursts = [new(BurstKind.Burst, 1, new Span(6, 36), null, new Amount(91 * Trillion, Certainty.AtLeast), new Amount(0.48, Certainty.AtMost), Opening(null, null, null), null, null)],
        Groups = [new("Bursts", 0, null, null, null, [null, null, null])],
        Skills = [new("skill-notifier-1", 9, 3, null, null), new("skill-notifier-2", 5, 2, null, null)],
    }, new StatChoices());

    /// <summary>A run without a boss, without a burst and without a character's name.</summary>
    public static StatsPage Run() => Page(InventedFights.SharedBar() with { Kind = FightKind.Run, BossHp = [], StartedUtc = new DateTimeOffset(2026, 1, 3, 12, 0, 0, TimeSpan.Zero) }, new FightStats
    {
        Length = 120, ReadShare = 1, Damage = Exact(320 * Trillion), Dps = 2.7 * Trillion, ActiveDps = 2.7 * Trillion, ActiveSeconds = 120, OutsideShare = Exact(1),
    }, new StatChoices { Ror = "charge-3" }) with { CharacterName = null };

    private static IReadOnlyDictionary<string, string> Names { get; } = new Dictionary<string, string>
    {
        ["skill-notifier-1"] = "Quick Slash", ["skill-notifier-2"] = "Falling Star", ["skill-notifier-4"] = "Moon Gate", ["skill-notifier-33"] = "Big Finish", ["charge-3"] = "Ring",
    };

    private static StatsPage Page(SavedFight fight, FightStats stats, StatChoices choices)
    {
        var graph = new FightGraph(fight);
        var options = new GraphOptions();
        options.GiveColors(graph.SkillIds);
        return new StatsPage(fight, "Hero", stats, choices, graph.SkillIds, [.. graph.Bars.Where(b => b.Id is not null).Select(b => b.Id!)],
            new GraphColors(options, dark: true), ["Pink Bean", "Slime King"]);
    }

    private static Amount Exact(double value) => new(value, Certainty.Exact);

    private static IReadOnlyList<Amount?> Opening(params double?[] trillions) => [.. trillions.Select(t => t is { } v ? Exact(v * Trillion) : (Amount?)null)];

    private static IReadOnlyList<double?> Average(params double?[] trillions) => [.. trillions.Select(t => t * Trillion)];
}
