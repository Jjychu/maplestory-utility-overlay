using MapleOverlay.Features.Common;
using MapleOverlay.Features.DamageGraph;
using MapleOverlay.Features.DamageGraph.Graph;
using MapleOverlay.Features.DamageGraph.Stats;

namespace MapleOverlay.Features.Tests.DamageGraph.Stats;

public class FightStatsTests
{
    private const string Burst = BurstCooldowns.BurstId, Mini = BurstCooldowns.MiniBurstId;

    /// <summary>A reading each second from 0; the damage of each second is that of the part it is in.</summary>
    private static List<DamageReading> Damage(params (int Until, long PerSecond)[] parts)
    {
        var readings = new List<DamageReading> { new(0, 0) };
        foreach (var (until, perSecond) in parts)
        {
            while (readings[^1].Seconds < until)
            {
                readings.Add(new(readings[^1].Seconds + 1, readings[^1].Damage + perSecond));
            }
        }
        return readings;
    }

    /// <summary>Takes the readings between two times away.</summary>
    private static List<DamageReading> Unread(List<DamageReading> readings, double from, double to) =>
        [.. readings.Where(r => r.Seconds <= from || r.Seconds >= to)];

    private static IEnumerable<HpReading> Falling(int from, int to, double first, double last) =>
        Enumerable.Range(from, to - from + 1).Select(s => new HpReading(s, first + ((last - first) * (s - from) / (to - from))));

    /// <summary>HP read all the time but from 40 to 50, a change of phase, and down 60 points in all.</summary>
    private static IEnumerable<HpReading> Transition40To50(int length) => [.. Falling(0, 40, 100, 60), .. Falling(50, length, 60, 40)];

    private static FightMark Use(double at, string id) => new(at, FightMarkTypes.SkillUsed, id);

    private static FightMark Ready(double at, string id = "a") => new(at, FightMarkTypes.SkillReady, id);

    private static FightMark Unseen(double at) => new(at, FightMarkTypes.SkillsUnseen, null);

    private static FightMark[] Bind(double from, double to) => [new(from, FightMarkTypes.BindAppeared, null), new(to, FightMarkTypes.BindEnded, null)];

    private static FightMark[] Buff(string id, double from, double to) => [new(from, FightMarkTypes.BuffAppeared, id), new(to, FightMarkTypes.BuffDisappeared, id)];

    private static FightGraph Graph(double seconds, IEnumerable<DamageReading>? damage = null, IEnumerable<HpReading>? hp = null, params FightMark[] marks) =>
        new(new SavedFight
        {
            Kind = FightKind.Boss, StartedUtc = DateTimeOffset.UnixEpoch, Seconds = seconds,
            Damage = [.. damage ?? []], BossHp = [.. hp ?? []], Marks = marks,
        });

    private static FightStats Stats(FightGraph graph, StatChoices? choices = null, Counting? counting = null) => FightStats.Of(graph, choices ?? new StatChoices(), counting: counting);

    private static readonly Counting Everything = new(LeaveOut: false);

    private static Amount Exact(double value) => new(value, Certainty.Exact);

    private static Amount AtLeast(double value) => new(value, Certainty.AtLeast);

    private static void Near(Amount expected, Amount? actual)
    {
        Assert.NotNull(actual);
        Assert.Equal(expected.Value, actual.Value.Value, 6);
        Assert.Equal(expected.Certainty, actual.Value.Certainty);
    }

    // Ignored bursts

    [Fact]
    public void An_ignored_burst_is_in_no_number_of_bursts_and_its_time_is_normal()
    {
        var graph = Graph(200, Damage((20, 1), (50, 10), (100, 1), (130, 4), (160, 1), (190, 20), (200, 1)), null, Use(20, Burst), Use(25, "a"), Use(100, Burst), Use(160, Burst));
        var before = Stats(graph);
        graph.Ignored = graph.Ignoring(20, true);

        var stats = Stats(graph);

        Assert.Equal([2, 3], stats.Bursts.Select(b => b.Number)); // called as before
        Assert.Equal((1, 20d), (Assert.Single(stats.Ignored).Number, stats.Ignored[0].Time.From));
        Assert.Equal((2, 60d), (stats.AllBursts!.Count, stats.AllBursts.Seconds));
        Near(Exact(720), stats.AllBursts.Damage);
        Assert.Equal((2, 360d, 600d, 120d), (stats.Groups[0].Count, stats.Groups[0].Average, stats.Groups[0].Best, stats.Groups[0].Worst));
        Assert.Equal((before.Damage, before.Length), (stats.Damage, stats.Length));
        Near(Exact(720 / before.Damage!.Value.Value), stats.InBursts);
        Assert.Equal((null, 1, new Span(0, 100)), (stats.Parts[0].Kind, stats.Parts[0].Number, stats.Parts[0].Time));
        Assert.Equal(1, stats.Parts.Sum(p => p.Share!.Value.Value), 6);
        Assert.Equal((1, 0), (before.Skills[0].InBurst, stats.Skills[0].InBurst));

        graph.Ignored = graph.Ignoring(20, false);
        Assert.Equal((3, 0), (Stats(graph).Bursts.Count, Stats(graph).Ignored.Count));
    }

    // Overview

    [Fact]
    public void Steady_damage_that_was_read_all_the_time()
    {
        var stats = Stats(Graph(60, Damage((60, 10))));

        Assert.Equal((60d, 1d, 0d), (stats.Length, stats.ReadShare, stats.WithoutDamage));
        Assert.Equal(Exact(600), stats.Damage);
        Assert.Equal((Exact(10), Exact(0)), (stats.Dps, stats.InBursts));
        Assert.Empty(stats.Groups);
    }

    [Fact]
    public void A_fight_without_a_reading_has_no_numbers_of_damage()
    {
        var stats = Stats(Graph(60, null, null, [Use(5, Burst), .. Bind(10, 20)]));

        Assert.Equal((0d, 0d, 60d), (stats.ReadShare, stats.WithoutDamage, stats.Length)); // not read is not without damage
        Assert.Equal((null, null, null), (stats.Damage, stats.Dps, stats.InBursts));
        Assert.Equal(new BuffStats(null, 10, 10 / 60d), Assert.Single(stats.Buffs));
        Assert.All(stats.Parts, p => Assert.Equal((null, null), (p.Damage, p.Share)));
        Assert.Null(Assert.Single(stats.Bursts).BelowBest);
        Assert.Empty(stats.Groups);
    }

    [Fact]
    public void Unread_time_counts_as_time_and_is_never_without_damage()
    {
        // 10 a second, but 40 a second from 20 to 30, which wasn't read.
        var stats = Stats(Graph(50, Unread(Damage((20, 10), (30, 40), (50, 10)), 20, 30)));

        Assert.Equal(0.8, stats.ReadShare, 9);
        Assert.Equal(Exact(800), stats.Damage);
        Assert.Equal((50d, 0d, Exact(16)), (stats.Length, stats.WithoutDamage, stats.Dps));
    }

    [Fact]
    public void An_unread_end_makes_the_damage_at_least()
    {
        var stats = Stats(Graph(50, Damage((40, 10))));

        Assert.Equal((AtLeast(400), 0.8, AtLeast(8)), (stats.Damage, stats.ReadShare, stats.Dps));
    }

    [Fact]
    public void Time_without_damage_is_left_out_of_time_and_dps_or_counted_and_never_changes_the_damage()
    {
        // Nothing done from 10 to 20, and nothing in the change of phase, which isn't a stretch without damage.
        var graph = Graph(70, Damage((10, 10), (20, 0), (40, 10), (50, 0), (70, 10)), Transition40To50(70));
        var (without, with) = (Stats(graph), Stats(graph, counting: Everything));

        Assert.Equal([new Span(10, 20)], graph.NoDamage);
        Assert.Equal((60d, 70d), (without.Length, with.Length));
        Assert.Equal((10d, 10d), (without.WithoutDamage, with.WithoutDamage)); // said in both
        Assert.Equal((Exact(500), Exact(500)), (without.Damage, with.Damage));
        Near(Exact(500 / 60d), without.Dps);
        Near(Exact(500 / 70d), with.Dps);
    }

    [Fact]
    public void Nothing_but_time_without_damage_has_no_dps()
    {
        var graph = Graph(60, Damage((10, 10), (30, 0), (60, 10)));

        var stats = Section(graph, 12, 28);

        Assert.Equal((0d, 16d, Exact(0), null), (stats.Length, stats.WithoutDamage, stats.Damage, stats.Dps));
    }

    [Fact]
    public void Hidden_phases_count_too()
    {
        var graph = Graph(70, Damage((70, 10)), Transition40To50(70));
        var before = Stats(graph);
        graph.Pick(0, false);

        Assert.Equal((before.Damage, before.Dps), (Stats(graph).Damage, Stats(graph).Dps));
    }

    // Bursts

    [Fact]
    public void The_share_in_bursts_and_the_damage_of_each_part()
    {
        // Burst 10-40 at 50, mini burst 60-80 at 30, else 10 a second.
        var stats = Stats(Graph(100, Damage((10, 10), (40, 50), (60, 10), (80, 30), (100, 10)), null, Use(10, Burst), Use(60, Mini)));

        Assert.Equal(Exact(2600), stats.Damage);
        Near(Exact(2100 / 2600d), stats.InBursts);
        Assert.Equal([Exact(100), Exact(1500), Exact(200), Exact(600), Exact(200)], stats.Parts.Select(p => p.Damage!.Value));
        Assert.Equal(1, stats.Parts.Sum(p => p.Share!.Value.Value), 9);
    }

    [Fact]
    public void A_burst_of_unknown_kind_is_compared_with_none()
    {
        var stats = Stats(Graph(100, Damage((10, 10), (30, 50), (100, 10)), null, Use(10, Burst), Use(10, Mini)));

        Near(Exact(1000 / 1800d), stats.InBursts);
        var burst = Assert.Single(stats.Bursts);
        Assert.Equal((BurstKind.Unknown, 1, null), (burst.Kind, burst.Number, burst.BelowBest));
        Assert.Empty(stats.Groups);
    }

    [Fact]
    public void A_gap_over_a_bursts_edge_makes_its_damage_and_that_of_the_next_part_at_least()
    {
        var stats = Stats(Graph(100, Unread(Damage((100, 10)), 35, 45), null, Use(10, Burst)));

        Near(AtLeast(0.25), stats.InBursts);
        Assert.Equal([Exact(100), AtLeast(250), AtLeast(550)], stats.Parts.Select(p => p.Damage!.Value));
        Assert.Equal((AtLeast(250), null), (stats.Bursts[0].Damage, stats.Bursts[0].BelowBest));
        Assert.Empty(stats.Groups);
    }

    [Fact]
    public void One_burst_that_was_not_read_makes_the_share_of_all_at_least()
    {
        var stats = Stats(Graph(200, Unread(Damage((200, 10)), 95, 135), null, Use(10, Burst), Use(100, Burst)));

        Assert.Null(stats.Bursts[1].Damage);
        Near(AtLeast(0.15), stats.InBursts);
    }

    [Fact]
    public void Bursts_have_numbers_of_their_own_kind_and_are_compared_with_the_best_of_it()
    {
        // 1500 and 1200 in the bursts, 400 in the mini burst, and a burst that the fight's end cut short.
        var stats = Stats(Graph(210, Damage((10, 10), (40, 50), (60, 10), (80, 20), (100, 10), (130, 40), (190, 10), (210, 90)), null,
            Use(10, Burst), Use(60, Mini), Use(100, Burst), Use(190, Burst)));

        Assert.Equal([(BurstKind.Burst, 1), (BurstKind.MiniBurst, 1), (BurstKind.Burst, 2), (BurstKind.Burst, 3)], stats.Bursts.Select(b => (b.Kind, b.Number)));
        Assert.Equal([0d, 0d, 0.2, null], stats.Bursts.Select(b => b.BelowBest is { } below ? Math.Round(below, 9) : (double?)null));
        Assert.Equal([Exact(1500), Exact(400), Exact(1200), Exact(1800)], stats.Bursts.Select(b => b.Damage!.Value));
        Assert.Equal([new BurstGroup(BurstKind.Burst, 2, 1350, 1500, 1200), new BurstGroup(BurstKind.MiniBurst, 1, 400, 400, 400)], stats.Groups);
    }

    // The bursts' starts: how many seconds, and the damage in them.
    private static IEnumerable<(double, Amount?)> Starts(FightStats stats) => stats.Bursts.Select(b => (Math.Round(b.Start.Seconds, 6), b.Start.Damage));

    [Fact]
    public void The_first_seconds_of_each_burst_are_those_of_its_kind()
    {
        // Bursts at 10 and 102, the last cut short by the fight's end, and a mini burst at 60; Origin in the first.
        var graph = Graph(110, Damage((24, 50), (110, 10)), null, Use(10, Burst), Use(12, "origin"), Use(60, Mini), Use(61, "origin"), Use(102, Burst));
        var choices = new StatChoices { Origin = "origin" };

        Assert.Equal([(24, Exact(800)), (14, Exact(140)), (8, Exact(80))], Starts(Stats(graph, choices))); // Origin in a mini burst changes nothing
        Assert.Equal([(14, Exact(700)), (14, Exact(140)), (8, Exact(80))], Starts(Stats(graph)));
        Assert.Equal([(5, Exact(250)), (20, Exact(200)), (8, Exact(80))], Starts(Stats(graph, choices, new Counting(OriginFirst: 5, First: 20))));
        var first = Stats(graph, choices).Bursts[0].Start;
        Near(Exact(800 / 2060d), first.Share);
        Near(Exact(800 / 24d), first.Dps);
    }

    [Fact]
    public void First_seconds_that_end_in_a_gap_have_at_least_their_damage()
    {
        var stats = Stats(Graph(150, Unread(Damage((150, 10)), 20, 32), null, Use(10, Burst), Use(100, Burst)));

        Assert.Equal([(14, AtLeast(100)), (14, Exact(140))], Starts(stats));
        Assert.Equal((28, AtLeast(240)), (stats.AllBursts!.Start.Seconds, stats.AllBursts.Start.Damage));
    }

    [Fact]
    public void A_burst_partly_without_damage_is_shorter_and_has_the_higher_dps()
    {
        // The burst is from 10 to 40; nothing is done from 15 to 25.
        var graph = Graph(100, Damage((15, 10), (25, 0), (100, 10)), null, Use(10, Burst));
        var (without, with) = (Assert.Single(Stats(graph).Bursts), Assert.Single(Stats(graph, counting: Everything).Bursts));

        Assert.Equal((20d, 30d), (without.Seconds, with.Seconds));
        Assert.Equal((Exact(200), without.Share), (without.Damage, with.Share));
        Assert.Equal((Exact(10), Exact(200 / 30d)), (Stats(graph).AllBursts!.Dps, Stats(graph, counting: Everything).AllBursts!.Dps));
        // The first 14 s are 10 to 15 and 25 to 34, or 10 to 24.
        Assert.Equal((14d, Exact(140)), (without.Start.Seconds, without.Start.Damage));
        Assert.Equal((14d, Exact(50)), (with.Start.Seconds, with.Start.Damage));
    }

    [Fact]
    public void A_section_has_what_it_shows_of_the_first_seconds()
    {
        var graph = Graph(100, Damage((100, 10)), null, Use(10, Burst), Use(60, Burst));

        Assert.Equal([(4, Exact(40)), (14, Exact(140))], Starts(Section(graph, 20, 100))); // from 10 to 24, seen from 20 on
        Assert.Equal([(5, Exact(50))], Starts(Section(graph, 0, 15)));
        var late = Section(graph, 30, 100);
        Assert.Equal([(0, Exact(0)), (14, Exact(140))], Starts(late)); // it begins after them
        Assert.Equal((24d, 14d, Exact(140)), (late.Bursts[0].Seconds + 14, late.AllBursts!.Start.Seconds, late.AllBursts.Start.Damage));
    }

    [Fact]
    public void Hp_lost_in_a_burst()
    {
        var stats = Stats(Graph(100, null, Falling(0, 100, 100, 0), Use(10, Burst)));

        Near(Exact(30), stats.Bursts[0].HpLost);
    }

    [Fact]
    public void Nothing_is_said_of_how_ascent_came_ready()
    {
        var stats = Stats(Graph(100, null, null, Use(10, "damage-graph-ascent"), Ready(20, "damage-graph-ascent"), Use(30, "damage-graph-ascent")));

        var ascent = Assert.Single(stats.Skills);
        Assert.Equal((2, true), (ascent.Uses, ascent.HasCharges));
        Assert.Equal((null, null, null), (ascent.OffCooldown, ascent.FromSkips, ascent.NotSeen));
        Assert.Null(ascent.Waits);
        Assert.All(stats.Uses, u => Assert.Equal(UseWay.Charge, u.Way));
    }

    // Origin

    [Theory]
    [InlineData(10, 0, true)]
    [InlineData(40, 0, true)]
    [InlineData(40.1, 0, false)]
    [InlineData(9.5, 0, true)]
    [InlineData(9.4, 0, false)]
    [InlineData(4.5, 5, true)]
    [InlineData(4.4, 5, false)]
    public void Origin_counts_in_the_burst_or_as_long_before_as_chosen(double use, double before, bool with)
    {
        var stats = Stats(Graph(100, null, null, Use(use, "origin"), Use(10, Burst)), new StatChoices { Origin = "origin", OriginBefore = before });

        Assert.Equal(with, Assert.Single(stats.Bursts).WithOrigin);
    }

    [Fact]
    public void Origin_used_in_one_burst_does_not_count_for_the_next()
    {
        var choices = new StatChoices { Origin = "origin", OriginBefore = 10 };

        // Bursts from 10 to 40 and 45 to 75.
        Assert.Equal([true, false], Stats(Graph(100, null, null, Use(10, Burst), Use(38, "origin"), Use(45, Burst)), choices).Bursts.Select(b => b.WithOrigin));
        Assert.Equal([false, true], Stats(Graph(100, null, null, Use(10, Burst), Use(42, "origin"), Use(45, Burst)), choices).Bursts.Select(b => b.WithOrigin));
        // The second mini burst cuts the first short; what is used at that moment is in the second.
        Assert.Equal([false, true], Stats(Graph(100, null, null, Use(10, Mini), Use(25, Mini), Use(25, "origin")), choices).Bursts.Select(b => b.WithOrigin));
    }

    [Fact]
    public void All_bursts_together_are_the_sum_of_the_bursts_and_no_mini_burst()
    {
        // Bursts from 10 to 40, 60 to 90 and 110 to 140, a mini burst from 150; Origin in the first and in the mini burst.
        var graph = Graph(200, Damage((50, 10), (200, 20)), null, Use(10, Burst), Use(12, "origin"), Use(60, Burst), Use(110, Burst), Use(150, Mini), Use(152, "origin"));
        var choices = new StatChoices { Origin = "origin" };

        // 24 s of the one with Origin and 14 s of each other.
        Assert.Equal(new BurstSum(3, 90, Exact(1500), Exact(1500 / 3500d), new BurstStart(52, Exact(800), Exact(800 / 3500d))), Stats(graph, choices).AllBursts);
        Assert.Equal(new BurstStart(42, Exact(700), Exact(700 / 3500d)), Stats(graph).AllBursts!.Start); // no skill was chosen as Origin
        Assert.Equal((2, 60d, 28d), Section(graph, 50, 145, choices).AllBursts is { } some ? (some.Count, some.Seconds, some.Start.Seconds) : default);
        Assert.Null(Section(graph, 145, 200, choices).AllBursts);
    }

    [Fact]
    public void Some_kinds_of_parts_alone_have_their_share_of_the_whole_fight()
    {
        var graph = Graph(200, Damage((50, 10), (200, 20)), null, Use(10, Burst), Use(12, "origin"), Use(60, Burst), Use(110, Burst), Use(150, Mini));
        var choices = new StatChoices { Origin = "origin" };
        var whole = Stats(graph, choices);
        Assert.Equal(PartKinds.All & ~PartKinds.Unsure, PartKind.In(whole));

        var bursts = FightStats.Of(graph, choices, PartKind.Times(whole, PartKinds.Origin | PartKinds.Mini), whole.Damage);

        Assert.Equal([new Span(10, 40), new Span(150, 170)], bursts.Sections);
        Assert.Equal((50, 700), (bursts.Length, bursts.Damage!.Value.Value));
        Assert.Equal([300 / 3500d, 400 / 3500d], bursts.Parts.Select(p => p.Share!.Value.Value));
        Assert.Equal(300 / 3500d, bursts.Bursts[0].Share!.Value.Value);
        // Every kind together is all of it.
        Assert.Equal(1, PartKind.Each.Sum(k => whole.Parts.Where(p => PartKind.Of(p, whole) == k).Sum(p => p.Share!.Value.Value)), 9);
    }

    [Fact]
    public void Each_time_of_a_buff_has_the_skills_used_in_it()
    {
        var graph = Graph(100, null, null, [.. Buff("one", 10, 20), .. Buff("one", 50, 60), Use(10, "a"), Use(15, "b"), Use(19, "a"), Use(20, "b"), Use(55, "b")]);

        var times = Stats(graph).Details.Single().Times;

        Assert.Equal([new PartUse("a", 2, 0), new PartUse("b", 1, 0)], times[0].Used); // one at the end is after it
        Assert.Equal([new PartUse("b", 1, 0)], times[1].Used);
    }

    // Bind, Ring of Restraint and buffs

    [Fact]
    public void Each_buff_has_its_time_and_the_damage_done_in_it_with_the_bind_and_the_ring_first()
    {
        var graph = Graph(100, Damage((50, 10), (100, 30)), null, [.. Buff("one", 0, 50), .. Buff("ring", 40, 60), .. Bind(35, 50), .. Bind(80, 90)]);
        var stats = Stats(graph, new StatChoices { Ror = "ring" });

        Assert.Equal(
            [
                new BuffStats(null, 25, 0.25) { Damage = Exact(450), DamageShare = Exact(0.225) },
                new BuffStats("ring", 20, 0.2) { Damage = Exact(400), DamageShare = Exact(0.2) },
                new BuffStats("one", 50, 0.5) { Damage = Exact(500), DamageShare = Exact(0.25) },
            ], stats.Buffs);
        Assert.Equal([null, "one", "ring"], Stats(graph).Buffs.Select(b => b.Id).Order());
    }

    [Fact]
    public void A_bind_that_was_not_read_makes_the_sum_at_least()
    {
        var bind = Assert.Single(Stats(Graph(100, Unread(Damage((100, 10)), 75, 95), null, [.. Bind(30, 40), .. Bind(80, 90)])).Buffs);

        Assert.Equal((AtLeast(100), AtLeast(0.1), 20d), (bind.Damage, bind.DamageShare, bind.Seconds));
    }

    [Fact]
    public void Without_a_bind_or_a_use_of_the_ring_there_is_no_line_for_them() =>
        Assert.Empty(Stats(Graph(100, Damage((100, 10))), new StatChoices { Ror = "ring" }).Buffs);

    [Fact]
    public void The_ring_lasts_as_its_buff_shows()
    {
        var graph = Graph(100, Damage((100, 10)), null, [Use(10, "ring"), .. Buff("ring", 11, 23), .. Buff("ring", 60, 70)]);

        var ring = Assert.Single(Stats(graph, new StatChoices { Ror = "ring" }).Buffs);
        Assert.Equal(("ring", 22d, Exact(220), Exact(0.22)), (ring.Id, ring.Seconds, ring.Damage, ring.DamageShare));
    }

    [Fact]
    public void A_time_whose_end_was_not_seen_says_so()
    {
        // The buff of the second use was never read; the last was still up as the fight ended.
        var graph = Graph(200, Damage((200, 10)), null, [Use(10, "ring"), .. Buff("ring", 10, 22), Use(70, "ring"), Use(170, "ring"), new FightMark(170, FightMarkTypes.BuffAppeared, "ring"), Use(100, BurstCooldowns.BurstId)]);

        var stats = Stats(graph, new StatChoices { Ror = "ring" });

        var times = stats.Details.Single().Times;
        Assert.Equal([new Span(10, 22), new Span(70, 90), new Span(170, 200)], times.Select(t => t.Time));
        Assert.Equal([null, GraphText.WhyNotSeen(90, 200), GraphText.WhyNotSeen(200, 200)], times.Select(t => t.Unseen));
        // With no icon of its own the burst lasts its set time, so its end is not in doubt.
        Assert.Null(Assert.Single(stats.Bursts).Unseen);
    }

    [Fact]
    public void Without_a_buff_the_ring_lasts_as_long_as_chosen_from_each_use()
    {
        var stats = Stats(Graph(100, Damage((100, 10)), null, Use(10, "ring"), Use(22, "ring"), Use(50, "other"), Use(95, "ring")), new StatChoices { Ror = "ring", RorSeconds = 20 });

        // From 10 to 42 and from 95 to the end.
        var ring = Assert.Single(stats.Buffs);
        Assert.Equal((37d, Exact(370)), (ring.Seconds, ring.Damage));
    }

    [Fact]
    public void A_buff_leaves_out_time_without_damage_only()
    {
        // Up from 0 to 10 and from 25 to 55, over the change of phase; nothing is done from 30 to 40.
        var graph = Graph(70, Damage((30, 10), (40, 0), (70, 10)), Transition40To50(70), [.. Buff("one", 0, 10), .. Buff("one", 25, 55)]);
        var (without, with) = (Assert.Single(Stats(graph).Details), Assert.Single(Stats(graph, counting: Everything).Details));

        Assert.Equal((30d, 0.5, Exact(300), Exact(10)), (without.All.Seconds, without.All.Share, without.All.Damage, without.All.Dps));
        Assert.Equal((40d, 40 / 70d, Exact(300), Exact(7.5)), (with.All.Seconds, with.All.Share, with.All.Damage, with.All.Dps));
        Assert.Equal([10d, 20d], without.Times.Select(t => t.Seconds));
        Assert.Equal([10d, 30d], with.Times.Select(t => t.Seconds));
    }

    // Skills

    private static SkillStats Skill(FightGraph graph) => Stats(graph).Skills.Single(s => s.Id == "a");

    [Fact]
    public void Uses_are_counted_and_how_many_were_in_a_burst_of_any_kind()
    {
        var stats = Stats(Graph(200, null, null, Use(5, "a"), Use(10, Burst), Use(12, "a"), Use(13, "b"), Use(60, Mini), Use(61, "a"), Use(90, "a")));

        Assert.Equal([new SkillStats("a", 4, 2), new SkillStats("b", 1, 1)], stats.Skills);
        Assert.False(stats.HasReadyTimes);
        Assert.True(Stats(Graph(60, null, null, Use(5, "a"), Ready(30))).HasReadyTimes);
    }

    private static FightMark Skip(double at, string id = "a") => new(at, FightMarkTypes.CooldownSkipped, id);

    private static (int? OffCooldown, int? FromSkips) Split(params FightMark[] marks) =>
        Skill(Graph(100, null, null, marks)) is var s ? (s.OffCooldown, s.FromSkips) : default;

    [Fact]
    public void Uses_are_told_apart_by_how_the_skill_came_ready()
    {
        // Ready from before the fight, skipped twice at once, then run out.
        Assert.Equal((2, 2), Split(Use(10, "a"), Ready(10), Use(12, "a"), Ready(12.5), Use(14, "a"), Ready(34), Use(40, "a")));
        // Reset some time after the use: only the mark tells it from a cooldown that ran out.
        Assert.Equal((1, 1), Split(Use(10, "a"), Skip(18), Ready(18), Use(20, "a")));
        Assert.Equal((2, 0), Split(Use(10, "a"), Ready(18), Use(20, "a")));
        // It is of that ready alone, and of that skill.
        Assert.Equal((2, 1), Split(Use(10, "a"), Skip(18), Ready(18), Use(20, "a"), Skip(40, "b"), Ready(40), Use(41, "a")));
    }

    [Fact]
    public void Uses_after_an_unseen_ready_are_neither_kind()
    {
        Assert.Equal((1, 0), Split(Use(10, "a"), Unseen(20), Use(40, "a"), Ready(60)));
        Assert.Equal((1, 0), Split(Use(10, "a"), Use(30, "a"), Ready(50)));
        Assert.Equal((null, null), Split(Use(10, "a"), Use(30, "a"))); // a fight saved without ready times
    }

    [Fact]
    public void The_first_use_of_a_skill_is_off_cooldown_though_it_is_never_seen_coming_ready()
    {
        Assert.Equal((1, 0), Split(Use(10, "a"), Use(12, "b"), Ready(20, "b"))); // once a fight, like Ascent
        Assert.Equal((1, 0), Split(Unseen(1), Use(10, "a"), Use(12, "b"), Ready(20, "b"))); // the quickslots were out of view at the start
        Assert.Equal((1, 0), Split(Use(10, "a"), Use(60, "a"), Use(12, "b"), Ready(20, "b"))); // the second may have been from a reset
        Assert.Equal((0, 1), Split(Unseen(1), Skip(5), Ready(5), Use(10, "a")));
    }

    [Fact]
    public void Each_use_says_how_the_skill_came_ready()
    {
        var graph = Graph(100, null, null, Use(10, "a"), Skip(18), Ready(18), Use(20, "a"), Use(25, "b"), Unseen(30), Use(40, "a"));

        Assert.Equal([new SkillUsed("a", 10, UseWay.NaturalCooldown), new("a", 20, UseWay.Skip), new("b", 25, UseWay.NaturalCooldown), new("a", 40, UseWay.NotSeen)], Stats(graph).Uses);
        Assert.Equal([new SkillUsed("a", 20, UseWay.Skip), new("b", 25, UseWay.NaturalCooldown)], Section(graph, 15, 30).Uses);
        Assert.Equal([new SkillUsed("a", 10, UseWay.NotSeen)], Stats(Graph(100, null, null, Use(10, "a"))).Uses); // saved without ready times
    }

    [Fact]
    public void How_long_a_skill_waited_is_from_coming_ready_to_its_use()
    {
        SkillWaits? Waits(params FightMark[] marks) => Skill(Graph(100, null, null, marks)).Waits;

        // The first use wasn't seen coming ready. Then held for 4 s, used 0.5 s after a skip, and after 6 s.
        Assert.Equal(new SkillWaits(3.5, 6, 1, 0, 1, 1), Waits(Use(10, "a"), Ready(30), Use(34, "a"), Skip(35), Ready(35), Use(35.5, "a"), Ready(60), Use(66, "a")));
        // After exactly 1 s, 2 s, 5 s and 3 s.
        Assert.Equal(new SkillWaits(2.75, 5, 0, 1, 3, 0), Waits(Use(1, "a"), Ready(10), Use(11, "a"), Ready(20), Use(22, "a"), Ready(30), Use(35, "a"), Ready(40), Use(43, "a")));
        Assert.Null(Waits(Use(10, "a"), Ready(30), Unseen(31), Use(34, "a"))); // the quickslots were out of view: it may have been used
        Assert.Null(Waits(Use(10, "a"), Ready(30)));
        Assert.Null(Waits(Use(10, "a"), Use(30, "a"))); // a fight saved without ready times
    }

    [Fact]
    public void A_wait_leaves_out_changes_of_phase_and_time_without_damage()
    {
        // Nothing is done from 30 to 40, a change of phase is from 40 to 50; ready at 25, used at 53.
        var graph = Graph(70, Damage((30, 10), (40, 0), (70, 10)), Transition40To50(70), Use(5, "a"), Ready(25), Use(53, "a"));

        Assert.Equal(8, Skill(graph).Waits!.Value.Average);
        Assert.Equal(18, Assert.Single(Stats(graph, counting: Everything).Skills).Waits!.Value.Average);
        Assert.Equal(8, Assert.Single(Section(graph, 51, 60).Skills).Waits!.Value.Average); // all of it, though it began before the section
        Assert.Null(Assert.Single(Section(graph, 0, 50).Skills).Waits);
    }

    // Ready 10 s after each of the uses at 0, 12 and 24, then used at 36.
    private static readonly FightMark[] Steady = [Use(0, "a"), Ready(10), Use(12, "a"), Ready(22.2), Use(24, "a"), Ready(34), Use(36, "a")];

    [Fact]
    public void A_skill_that_is_never_reset_was_off_cooldown_also_after_the_quickslots_were_gone()
    {
        Assert.Equal((5, 0), Split([.. Steady, Ready(46), Unseen(47), Use(50, "a")]));
        Assert.Equal((5, 0), Split([.. Steady, Unseen(40), Use(50, "a")])); // came ready while they were gone
        Assert.Equal((4, 0), Split([.. Steady, Unseen(40), Use(43, "a")])); // too soon: something wasn't seen
        Assert.Equal((4, 0), Split([.. Steady, Skip(40), Ready(40), Unseen(41), Use(60, "a")])); // it can be reset, so it may have been used unseen
    }

    [Fact]
    public void Coming_ready_after_the_quickslots_were_gone_is_no_use()
    {
        FightMark[] Seen(double at) => [Use(at, "a"), Skip(at), Ready(at)];
        FightMark[] marks = [.. Steady, Unseen(40), .. Seen(46.1), Use(50, "a")];

        Assert.Equal([0, 12, 24, 36, 50], Graph(100, null, null, marks).Uses.Select(u => u.Seconds));
        Assert.Equal((5, 0), Split(marks));
        Assert.Equal(5, Graph(100, null, null, [.. Steady, .. Seen(46.1)]).Uses.Count); // the quickslots were seen all the time
        Assert.Equal(5, Graph(100, null, null, [.. Steady, Unseen(40), .. Seen(42)]).Uses.Count); // too soon to have come ready by itself
    }

    [Fact]
    public void A_skill_whose_cooldown_varies_tells_nothing_of_what_was_not_seen()
    {
        FightMark[] marks = [Use(0, "a"), Ready(5), Use(10, "a"), Ready(19), Use(20, "a"), Ready(33), Use(40, "a"), Unseen(41), Use(49, "a"), Skip(49), Ready(49)];

        Assert.Equal(5, Graph(100, null, null, marks).Uses.Count);
        Assert.Equal(1, Skill(Graph(100, null, null, marks)).NotSeen);
    }

    // Parts and sections

    [Fact]
    public void Each_burst_and_the_time_between_has_the_skills_used_in_it()
    {
        var stats = Stats(Graph(200, Damage((200, 10)), null,
            Use(5, "a"), Use(20, Burst), Use(20, "b"), Use(21, "a"), Use(30, "b"), Use(50, "a"), Use(100, Mini), Use(110, "c"), Use(200, "a")));

        Assert.Equal(
            [(null, 1, new Span(0, 20)), (BurstKind.Burst, 1, new Span(20, 50)), (null, 2, new Span(50, 100)), (BurstKind.MiniBurst, 1, new Span(100, 120)), (null, 3, new Span(120, 200))],
            stats.Parts.Select(p => (p.Kind, p.Number, p.Time)));
        Assert.Equal(["a1", "b2 a1", "a1", "c1", "a1"], stats.Parts.Select(p => string.Join(" ", p.Used.Select(u => u.Id + u.Uses))));
        Assert.Equal([20d, 30, 50, 20, 80], stats.Parts.Select(p => p.Seconds));
    }

    [Fact]
    public void Each_part_tells_which_uses_came_from_skips()
    {
        var graph = Graph(100, null, null, Use(5, "a"), Ready(5), Use(8, "a"), Ready(18), Use(20, Burst), Use(21, "a"), Ready(21), Use(22, "a"), Ready(22), Use(23, "a"));

        Assert.Equal([new PartUse("a", 2, 1)], Stats(graph).Parts[0].Used);
        Assert.Equal([new PartUse("a", 3, 2)], Stats(graph).Parts[1].Used);
        Assert.Equal([new PartUse("a", 2, 2)], Assert.Single(Section(graph, 22, 40).Parts).Used);
    }

    [Fact]
    public void Bursts_right_after_each_other_have_no_part_between()
    {
        var stats = Stats(Graph(60, Damage((60, 10)), null, Use(0, Burst), Use(30.4, Burst)));

        Assert.Equal([(BurstKind.Burst, 1), (BurstKind.Burst, 2)], stats.Parts.Select(p => (p.Kind!.Value, p.Number)));
    }

    private static FightStats Section(FightGraph graph, double from, double to, StatChoices? choices = null) => FightStats.Of(graph, choices ?? new StatChoices(), [new Span(from, to)]);

    [Fact]
    public void A_section_has_only_its_own_numbers()
    {
        var graph = Graph(200, Damage((100, 10), (200, 30)), Falling(0, 200, 100, 0),
            [Use(10, Burst), Use(120, Burst), Use(5, "a"), Use(130, "a"), Use(160, "b"), .. Bind(90, 110), .. Buff("up", 50, 125)]);

        var stats = Section(graph, 100, 180);

        Assert.Equal((80d, 1d, Exact(2400), Exact(30)), (stats.Length, stats.ReadShare, stats.Damage, stats.Dps));
        var burst = Assert.Single(stats.Bursts);
        Assert.Equal((2, new Span(120, 150), Exact(900), Exact(0.375), 0d), (burst.Number, burst.Time, burst.Damage, burst.Share, burst.BelowBest));
        Assert.Equal(Exact(0.375), stats.InBursts);
        Assert.Equal([(null, 10d, Exact(300), Exact(0.125)), ("up", 25d, Exact(750), Exact(750 / 2400d))],
            stats.Buffs.Select(b => (b.Id, b.Seconds, b.Damage!.Value, b.DamageShare!.Value)));
        Assert.Equal([("a", 1, 1), ("b", 1, 0)], stats.Skills.Select(s => (s.Id, s.Uses, s.InBurst)));
        Assert.Equal([(null, 2, new Span(100, 120)), (BurstKind.Burst, 2, new Span(120, 150)), (null, 3, new Span(150, 180))], stats.Parts.Select(p => (p.Kind, p.Number, p.Time)));
    }

    [Fact]
    public void A_burst_the_section_cuts_is_not_compared()
    {
        var graph = Graph(100, Damage((100, 10)), null, Use(10, Burst), Use(60, Burst));

        var stats = Section(graph, 20, 100);

        Assert.Equal([(new Span(20, 40), Exact(200), null), (new Span(60, 90), Exact(300), 0d)], stats.Bursts.Select(b => (b.Time, b.Damage!.Value, b.BelowBest)));
        Assert.Equal(1, Assert.Single(stats.Groups).Count);
        Assert.Empty(Section(graph, 41, 59).Bursts);
    }

    [Fact]
    public void Skips_in_a_section_go_by_what_came_before_it()
    {
        // Ready at 30, 60 and, by a skip, 80.
        var graph = Graph(130, null, null, Use(10, "a"), Ready(30), Use(40, "a"), Ready(60), Use(80, "a"), Ready(80), Use(81, "a"));

        var skill = Assert.Single(Section(graph, 50, 90).Skills);
        Assert.Equal((2, 1, 1), (skill.Uses, skill.OffCooldown!.Value, skill.FromSkips!.Value));
        Assert.Empty(Section(graph, 41, 79).Skills);
    }

    [Fact]
    public void Several_sections_count_together()
    {
        // Bursts from 10 to 40 and from 60 to 90, "up" from the first into the time after it and in the second.
        var graph = Graph(100, Damage((50, 10), (100, 30)), null, [Use(10, Burst), Use(60, Burst), Use(20, "a"), Use(50, "a"), Use(60, "b"), .. Buff("up", 30, 45), .. Buff("up", 70, 80), .. Bind(75, 95)]);
        FightStats Of(params Span[] sections) => FightStats.Of(graph, new StatChoices(), sections);
        var (first, between, second) = (new Span(10, 40), new Span(40, 60), new Span(60, 90));

        var both = Of(second, first); // in any order
        Assert.Equal([first, second], both.Sections);
        Assert.Equal((60d, Exact(1200), Exact(20), Exact(1)), (both.Length, both.Damage, both.Dps, both.InBursts));
        Assert.Equal([(1, Exact(0.25)), (2, Exact(0.75))], both.Bursts.Select(b => (b.Number, b.Share!.Value)));
        Assert.Equal([("a", 1), ("b", 1)], both.Skills.Select(s => (s.Id, s.Uses)));
        Assert.Equal([new Span(30, 40), new Span(70, 80)], both.Details.Single(d => d.All.Id == "up").Times.Select(t => t.Time));
        Assert.Equal((20d, 20 / 60d, Exact(400)), both.Buffs.Where(b => b.Id == "up").Select(b => (b.Seconds, b.Share, b.Damage!.Value)).Single());

        // One after the other: up from one to the next is up once. A use where the next part begins is of that part.
        Assert.Equal(new Span(30, 45), Assert.Single(Of(first, between).Details).Times.Single().Time);
        Assert.Equal([("a", 2)], Of(first, between).Skills.Select(s => (s.Id, s.Uses)));
        Assert.Equal(Stats(graph).Damage, Of([.. FightStats.PartsOf(graph).Select(p => p.Time)]).Damage);
    }

    [Fact]
    public void All_of_the_fight_as_a_section_is_the_fight()
    {
        var graph = Graph(100, Damage((40, 10), (50, 0), (100, 20)), Transition40To50(100), [Use(10, Burst), Use(12, "a"), Ready(30), Use(35, "a"), Ready(70), .. Bind(15, 25)]);
        var (all, section) = (Stats(graph), Section(graph, 0, 100));

        Assert.Equal((all.Damage, all.Dps, all.InBursts), (section.Damage, section.Dps, section.InBursts));
        Assert.Equal(all.Skills, section.Skills);
        Assert.Equal(all.Buffs, section.Buffs);
        Assert.Equal(all.Parts.Select(p => p.Time), section.Parts.Select(p => p.Time));
    }

    [Fact]
    public void Each_time_of_a_buff_and_the_bind_has_its_damage_and_how_much_of_it_was_in_a_burst()
    {
        // Bursts from 10 to 40; the ring is up in it, and half in the next one.
        var graph = Graph(100, Damage((50, 10), (100, 30)), null, [Use(10, Burst), Use(60, Burst), .. Buff("ring", 12, 27), .. Buff("ring", 50, 70), .. Bind(20, 30)]);
        var stats = Stats(graph, new StatChoices { Ror = "ring" });

        Assert.Equal([null, "ring"], stats.Details.Select(d => d.All.Id));
        var (bind, ring) = (stats.Details[0], stats.Details[1]);
        Assert.Equal(
            [
                new BuffTime(new Span(12, 27), 15, Exact(150), Exact(0.075), 15, (BurstKind.Burst, 1)),
                new BuffTime(new Span(50, 70), 20, Exact(600), Exact(0.3), 10, (BurstKind.Burst, 2)),
            ], ring.Times.Select(t => t with { Used = [] }));
        Assert.Equal([Exact(10), Exact(30)], ring.Times.Select(t => t.Dps!.Value));
        Assert.Equal((7d, Exact(70)), (ring.InBind!.Seconds, ring.InBind.Damage));
        Assert.Null(bind.InBind);
        Assert.Equal([null, "ring"], Stats(graph).Details.Select(d => d.All.Id)); // any buff has them, not only a chosen ring
    }
}
