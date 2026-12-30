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
        Length = 286, ReadShare = 0.96, Damage = Exact(1286.4 * Trillion), ActiveDps = 5.42 * Trillion, ActiveSeconds = 237, InBursts = Exact(0.727),
        Bursts =
        [
            new(BurstKind.Burst, 1, new Span(5, 35), true, Exact(231.8 * Trillion), Exact(0.18), Opening(121, 163, 190), Exact(41.2), 0.146) { NormalShare = Exact(0.094), OriginShare = Exact(0.148) },
            new(BurstKind.MiniBurst, 1, new Span(64, 84), false, Exact(102.4 * Trillion), Exact(0.08), Opening(78, 102, null), Exact(17.9), 0),
            new(BurstKind.Burst, 2, new Span(126, 156), false, Exact(271.3 * Trillion), Exact(0.211), Opening(148, 196, 224), Exact(39.5), 0) { NormalShare = Exact(0.115) },
            new(BurstKind.Unknown, 1, new Span(190, 210), false, new Amount(78.2 * Trillion, Certainty.AtLeast), new Amount(0.061, Certainty.AtLeast), Opening(null, null, null), new Amount(12.4, Certainty.AtLeast), null),
            new(BurstKind.Burst, 3, new Span(248, 278), true, Exact(171 * Trillion), Exact(0.133), Opening(93, 122, 143), Exact(26.1), 0.37) { NormalShare = Exact(0.072), OriginShare = Exact(0.111) },
        ],
        Groups = [new(BurstKind.Burst, 3, 224.7 * Trillion, 271.3 * Trillion, 171 * Trillion), new(BurstKind.MiniBurst, 1, 102.4 * Trillion, 102.4 * Trillion, 102.4 * Trillion)],
        Split =
        [
            new(BurstSet.Origin, 2, 60, Exact(402.8 * Trillion), Exact(0.313), 201.4 * Trillion) { NormalShare = Exact(0.166), OriginShare = Exact(0.259) }, new(BurstSet.Normal, 1, 30, Exact(271.3 * Trillion), Exact(0.211), 271.3 * Trillion) { NormalShare = Exact(0.115) },
            new(BurstSet.All, 3, 90, Exact(674.1 * Trillion), Exact(0.524), 224.7 * Trillion) { NormalShare = Exact(0.281) },
        ],
        HasReadyTimes = true,
        Parts =
        [
            Part(BurstKind.Burst, 1, 5, 35, Exact(231.8), new("skill-notifier-33", 1, 0), new("charge-3", 1, 0), new("skill-notifier-1", 5, 2), new("skill-notifier-2", 2, 0)),
            Part(null, 1, 35, 64, Exact(81.3), new("skill-notifier-1", 3, 0), new("skill-notifier-4", 1, 0)),
            Part(BurstKind.MiniBurst, 1, 64, 84, Exact(102.4), new("skill-notifier-2", 2, 1), new("skill-notifier-1", 2, 0)),
            Part(null, 2, 84, 126, Exact(96)),
            Part(BurstKind.Burst, 2, 126, 156, Exact(271.3), new("skill-notifier-1", 6, 3), new("skill-notifier-2", 3, 1), new("skill-notifier-4", 1, 0)),
            Part(null, 3, 156, 190, Exact(88.1), new PartUse("skill-notifier-1", 3, 0)),
            Part(BurstKind.Unknown, 1, 190, 210, new Amount(78.2, Certainty.AtLeast), new PartUse("skill-notifier-1", 1, 0)),
            Part(null, 4, 210, 248, Exact(80.2), new PartUse("skill-notifier-4", 2, 0)),
            Part(BurstKind.Burst, 3, 248, 278, Exact(171), new("skill-notifier-33", 1, 0), new("skill-notifier-1", 4, 2)),
        ],
        Skills =
        [
            new("skill-notifier-1", 24, 18) { OffCooldown = 17, FromSkips = 7 }, new("skill-notifier-2", 13, 6) { OffCooldown = 9, FromSkips = 3 },
            new("skill-notifier-4", 8, 3) { OffCooldown = 8, FromSkips = 0 }, new("charge-3", 10, 4) { OffCooldown = 10, FromSkips = 0 }, new("skill-notifier-33", 2, 2) { OffCooldown = 1, FromSkips = 0 }, new("skill-notifier-34", 1, 1) { OffCooldown = 1, FromSkips = 0 },
        ],
        Buffs =
        [
            new(null, 20, 0.077) { Damage = Exact(214.8 * Trillion), DamageShare = Exact(0.167) },
            new("charge-3", 30, 0.115) { Damage = Exact(296.4 * Trillion), DamageShare = Exact(0.23) },
            new("fatal", 95, 0.364) { Damage = Exact(610.2 * Trillion), DamageShare = Exact(0.474) },
            new("charge-1", 90, 0.346) { Damage = new Amount(402 * Trillion, Certainty.AtLeast), DamageShare = new Amount(0.312, Certainty.AtLeast) },
            new("summon-janus", 180, 0.692) { Damage = Exact(901.7 * Trillion), DamageShare = Exact(0.701) },
        ],
        Details =
        [
            new(new("charge-3", 30, 0.115) { Damage = Exact(296.4 * Trillion), DamageShare = Exact(0.23) },
            [
                new(new Span(8, 23), 15, Exact(143.2 * Trillion), Exact(0.111), 15, (BurstKind.Burst, 1)) { Used = [new("skill-notifier-33", 1, 0), new("skill-notifier-1", 3, 1)] },
                new(new Span(150, 165), 15, Exact(153.2 * Trillion), Exact(0.119), 6, (BurstKind.Burst, 2)) { Used = [new("skill-notifier-1", 2, 1)] },
            ]) { InBind = new("charge-3", 10, 0.038) { Damage = Exact(110.6 * Trillion), DamageShare = Exact(0.086) } },
            new(new(null, 20, 0.077) { Damage = Exact(214.8 * Trillion), DamageShare = Exact(0.167) },
            [
                new(new Span(10, 20), 10, Exact(110.6 * Trillion), Exact(0.086), 10, (BurstKind.Burst, 1)),
                new(new Span(170, 180), 10, Exact(104.2 * Trillion), Exact(0.081), 0, null),
            ]),
            new(new("fatal", 95, 0.364) { Damage = Exact(610.2 * Trillion), DamageShare = Exact(0.474) }, [new(new Span(100, 195), 95, Exact(610.2 * Trillion), Exact(0.474), 35, (BurstKind.Burst, 2))]),
        ],
    }, new StatChoices { Origin = "skill-notifier-33", OriginBefore = 3, Ror = "charge-3" });

    /// <summary>An older boss fight of which little was read, with nothing chosen.</summary>
    public static StatsPage Little() => Page(InventedFights.OnePhase() with { StartedUtc = new DateTimeOffset(2026, 1, 1, 12, 0, 0, TimeSpan.Zero) }, new FightStats
    {
        Length = 112, ReadShare = 0.41, Damage = new Amount(190.2 * Trillion, Certainty.AtLeast), ActiveDps = 4.1 * Trillion, ActiveSeconds = 46,
        Bursts = [new(BurstKind.Burst, 1, new Span(6, 36), null, new Amount(91 * Trillion, Certainty.AtLeast), null, Opening(null, null, null), null, null)],
        Parts =
        [
            Part(BurstKind.Burst, 1, 6, 36, new Amount(91, Certainty.AtLeast), new PartUse("skill-notifier-1", 3, 0)) with { Share = null },
            Part(null, 1, 36, 112, null, new("skill-notifier-1", 6, 0), new("skill-notifier-2", 5, 0)),
        ],
        Skills = [new("skill-notifier-1", 9, 3), new("skill-notifier-2", 5, 0)],
    }, new StatChoices());

    /// <summary>A run without a boss and without a burst.</summary>
    public static StatsPage Run() => Page(InventedFights.SharedBar() with { Kind = FightKind.Run, BossHp = [], StartedUtc = new DateTimeOffset(2026, 1, 3, 12, 0, 0, TimeSpan.Zero) }, new FightStats
    {
        Length = 120, ReadShare = 1, Damage = Exact(320 * Trillion), ActiveDps = 2.7 * Trillion, ActiveSeconds = 120, InBursts = Exact(0),
        Parts = [Part(null, 1, 0, 120, Exact(320)) with { Share = Exact(1) }],
    }, new StatChoices { Ror = "charge-3" });

    private static FightPart Part(BurstKind? kind, int number, double from, double to, Amount? trillions, params PartUse[] used) => new(kind, number, new Span(from, to), used)
    {
        Damage = trillions is { } t ? t with { Value = t.Value * Trillion } : null, Share = trillions is { } s ? s with { Value = s.Value / 1286.4 } : null,
    };

    private static IReadOnlyDictionary<string, string> Names { get; } = new Dictionary<string, string>
    {
        ["skill-notifier-1"] = "Quick Slash", ["skill-notifier-2"] = "Falling Star", ["skill-notifier-4"] = "Moon Gate", ["skill-notifier-33"] = "Big Finish", ["skill-notifier-34"] = "Once a Fight", ["charge-3"] = "Ring",
    };

    private static StatsPage Page(SavedFight fight, FightStats stats, StatChoices choices)
    {
        var graph = new FightGraph(fight);
        var options = new GraphOptions();
        options.GiveColors(graph.SkillIds);
        return new StatsPage(fight, stats, stats, choices, graph.SkillIds, [.. graph.Bars.Where(b => b.Id is not null).Select(b => b.Id!)], new GraphColors(options, dark: true));
    }

    private static Amount Exact(double value) => new(value, Certainty.Exact);

    private static IReadOnlyList<Amount?> Opening(params double?[] trillions) => [.. trillions.Select(t => t is { } v ? Exact(v * Trillion) : (Amount?)null)];
}
