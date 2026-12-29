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

    private static FightStats Stats(FightGraph graph, StatChoices? choices = null) => FightStats.Of(graph, choices ?? new StatChoices());

    private static Amount Exact(double value) => new(value, Certainty.Exact);

    private static Amount AtLeast(double value) => new(value, Certainty.AtLeast);

    private static void Near(Amount expected, Amount? actual)
    {
        Assert.NotNull(actual);
        Assert.Equal(expected.Value, actual.Value.Value, 6);
        Assert.Equal(expected.Certainty, actual.Value.Certainty);
    }

    // Overview

    [Fact]
    public void Steady_damage_that_was_read_all_the_time()
    {
        var stats = Stats(Graph(60, Damage((60, 10))));

        Assert.Equal((60d, 1d, 60d), (stats.Length, stats.ReadShare, stats.ActiveSeconds));
        Assert.Equal(Exact(600), stats.Damage);
        Assert.Equal((10d, 10d, 10d), (stats.Dps, stats.ActiveDps, stats.NormalDps));
        Assert.Equal((Exact(0), Exact(0), null, Exact(1)), (stats.BurstShare, stats.MiniBurstShare, stats.UnknownShare, stats.OutsideShare));
        Assert.Null(stats.BurstDps);
        Assert.Null(stats.MiniBurstDps);
        Assert.Empty(stats.NoDamage);
        Assert.Empty(stats.Groups);
    }

    [Fact]
    public void A_fight_without_a_reading_has_no_numbers_of_damage()
    {
        var stats = Stats(Graph(60, null, null, [Use(5, Burst), .. Bind(10, 20)]));

        Assert.Equal((0d, 0d), (stats.ReadShare, stats.ActiveSeconds));
        Assert.Equal((null, null, null), (stats.Damage, stats.Dps, stats.ActiveDps));
        Assert.Equal((null, null, null), (stats.BurstShare, stats.MiniBurstShare, stats.OutsideShare));
        Assert.Equal((null, null, 10d), (stats.BindDamage, stats.BindShare, stats.BindSeconds));
        Assert.Null(Assert.Single(stats.Bursts).BelowBest);
        Assert.Empty(stats.Groups);
    }

    [Fact]
    public void Unread_time_is_neither_active_nor_without_damage()
    {
        // 10 a second, but 40 a second from 20 to 30, which wasn't read.
        var stats = Stats(Graph(50, Unread(Damage((20, 10), (30, 40), (50, 10)), 20, 30)));

        Assert.Equal(0.8, stats.ReadShare, 9);
        Assert.Equal(Exact(800), stats.Damage);
        Assert.Equal((16d, 40d, 10d), (stats.Dps, stats.ActiveSeconds, stats.ActiveDps));
        Assert.Empty(stats.NoDamage);
    }

    [Fact]
    public void An_unread_end_makes_the_damage_at_least()
    {
        var stats = Stats(Graph(50, Damage((40, 10))));

        Assert.Equal((AtLeast(400), 0.8, 10d), (stats.Damage, stats.ReadShare, stats.ActiveDps));
        Assert.Null(stats.OutsideShare);
    }

    [Fact]
    public void No_dps_counts_the_changes_of_phase_and_the_active_one_no_stretch_without_damage_either()
    {
        // Nothing done from 10 to 20, and in the change of phase one hit of 100.
        var damage = Damage((10, 10), (20, 0), (40, 10), (41, 100), (50, 0), (70, 10));
        var stats = Stats(Graph(70, damage, Transition40To50(70)));

        Assert.Equal(Exact(600), stats.Damage);
        Assert.Equal(10, stats.Dps!.Value, 9); // 600 in 60 s
        Assert.Equal([new Span(10, 20)], stats.NoDamage);
        Assert.Equal((50d, 10d), (stats.ActiveSeconds, stats.ActiveDps));
    }

    [Fact]
    public void Dps_leaves_out_only_the_changes_of_phase()
    {
        var stats = Stats(Graph(70, Damage((10, 10), (20, 0), (40, 10), (50, 0), (70, 10)), Transition40To50(70)));

        Assert.Equal(500 / 60d, stats.Dps!.Value, 9);
        Assert.Equal(10, stats.ActiveDps!.Value, 9);
    }

    [Fact]
    public void Less_than_a_second_gives_no_active_rate()
    {
        Assert.Null(Stats(Graph(0.9, [new(0, 0), new(0.9, 10)])).ActiveDps);
        Assert.Equal(10, Stats(Graph(1, [new(0, 0), new(1, 10)])).ActiveDps);
    }

    [Fact]
    public void Hidden_phases_count_too()
    {
        var graph = Graph(70, Damage((70, 10)), Transition40To50(70));
        var before = Stats(graph);
        graph.Pick(0, false);

        Assert.Equal((before.Damage, before.ActiveDps), (Stats(graph).Damage, Stats(graph).ActiveDps));
    }

    // Bursts

    [Fact]
    public void Shares_and_rates_of_each_sort_of_burst()
    {
        // Burst 10-40 at 50, mini burst 60-80 at 30, else 10 a second.
        var stats = Stats(Graph(100, Damage((10, 10), (40, 50), (60, 10), (80, 30), (100, 10)), null, Use(10, Burst), Use(60, Mini)));

        Assert.Equal(Exact(2600), stats.Damage);
        Near(Exact(1500 / 2600d), stats.BurstShare);
        Near(Exact(600 / 2600d), stats.MiniBurstShare);
        Near(Exact(500 / 2600d), stats.OutsideShare);
        Assert.Null(stats.UnknownShare);
        Assert.Equal((50d, 30d, 10d), (stats.BurstDps, stats.MiniBurstDps, stats.NormalDps));
    }

    [Fact]
    public void A_burst_of_unknown_kind_is_in_no_other_number()
    {
        var stats = Stats(Graph(100, Damage((10, 10), (30, 50), (100, 10)), null, Use(10, Burst), Use(10, Mini)));

        Near(Exact(1000 / 1800d), stats.UnknownShare);
        Assert.Equal((Exact(0), Exact(0)), (stats.BurstShare, stats.MiniBurstShare));
        Assert.Equal((null, null, 10d), (stats.BurstDps, stats.MiniBurstDps, stats.NormalDps));
        var burst = Assert.Single(stats.Bursts);
        Assert.Equal((BurstKind.Unknown, 1, null), (burst.Kind, burst.Number, burst.BelowBest));
        Assert.Empty(stats.Groups);
    }

    [Fact]
    public void A_gap_over_a_bursts_edge_makes_its_share_at_least_and_the_rest_at_most()
    {
        var stats = Stats(Graph(100, Unread(Damage((100, 10)), 35, 45), null, Use(10, Burst)));

        Near(AtLeast(0.25), stats.BurstShare);
        Near(new Amount(0.75, Certainty.AtMost), stats.OutsideShare);
        Assert.Equal((10d, 10d), (stats.BurstDps, stats.NormalDps));
        Assert.Equal((AtLeast(250), null), (stats.Bursts[0].Damage, stats.Bursts[0].BelowBest));
        Assert.Empty(stats.Groups);
    }

    [Fact]
    public void One_burst_that_was_not_read_makes_the_share_of_all_at_least()
    {
        var stats = Stats(Graph(200, Unread(Damage((200, 10)), 95, 135), null, Use(10, Burst), Use(100, Burst)));

        Assert.Null(stats.Bursts[1].Damage);
        Near(AtLeast(0.15), stats.BurstShare);
        Assert.Null(stats.OutsideShare);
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
        Assert.Equal(["Bursts", "Mini bursts"], stats.Groups.Select(g => g.Name));
        var group = stats.Groups[0];
        Assert.Equal((2, 1350d, 1500d, 1200d), (group.Count, group.Average, group.Best, group.Worst));
        Assert.Equal([630d, 900, 1080], group.AverageOpening);
        Assert.Equal([280d, 400, null], stats.Groups[1].AverageOpening);
    }

    [Fact]
    public void The_opening_of_a_burst_is_only_told_where_it_lasted_that_long()
    {
        var stats = Stats(Graph(120, Damage((24, 50), (120, 10)), null, Use(10, Burst), Use(60, Mini), Use(102, Burst)));

        Assert.Equal([Exact(700), Exact(14 * 50 + 6 * 10), Exact(14 * 50 + 10 * 10)], stats.Bursts[0].Opening.Select(o => o!.Value));
        Assert.Equal([Exact(140), Exact(200), null], stats.Bursts[1].Opening);
        Assert.Equal([Exact(140), null, null], stats.Bursts[2].Opening);
    }

    [Fact]
    public void An_opening_that_ends_in_a_gap_is_at_least_and_not_in_the_average()
    {
        var stats = Stats(Graph(150, Unread(Damage((150, 10)), 20, 32), null, Use(10, Burst), Use(100, Burst)));

        Assert.Equal([AtLeast(100), AtLeast(100), Exact(240)], stats.Bursts[0].Opening.Select(o => o!.Value));
        Assert.Equal(2, stats.Groups[0].Count);
        Assert.Equal([140d, 200, 240], stats.Groups[0].AverageOpening);
    }

    [Fact]
    public void Hp_lost_in_a_burst()
    {
        var stats = Stats(Graph(100, null, Falling(0, 100, 100, 0), Use(10, Burst)));

        Near(Exact(30), stats.Bursts[0].HpLost);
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
    public void Bursts_with_and_without_origin_are_groups_where_there_are_both()
    {
        var graph = Graph(200, Damage((10, 10), (40, 50), (100, 10), (130, 40), (200, 10)), null, Use(10, Burst), Use(12, "origin"), Use(100, Burst), Use(150, Mini));

        var stats = Stats(graph, new StatChoices { Origin = "origin" });
        Assert.Equal([("Bursts", 2, 1350d), ("With Origin", 1, 1500d), ("Without Origin", 1, 1200d), ("Mini bursts", 1, 200d)],
            stats.Groups.Select(g => (g.Name, g.Count, g.Average!.Value)));

        Assert.Equal(["Bursts", "Mini bursts"], Stats(graph).Groups.Select(g => g.Name));
        Assert.All(Stats(graph).Bursts, b => Assert.Null(b.WithOrigin));
        Assert.Equal(["Bursts", "Mini bursts"], Stats(graph, new StatChoices { Origin = "never used" }).Groups.Select(g => g.Name));
    }

    // Bind and Ring of Restraint

    [Fact]
    public void Binds_with_their_damage_and_how_much_of_them_was_in_a_burst()
    {
        var stats = Stats(Graph(100, Damage((100, 10)), null, [Use(10, Burst), Use(45, Mini), .. Bind(35, 50), .. Bind(80, 90)]));

        Assert.Equal([new Span(35, 50), new Span(80, 90)], stats.Binds.Select(b => b.Time));
        Assert.Equal([Exact(150), Exact(100)], stats.Binds.Select(b => b.Damage!.Value));
        Assert.Equal([10d, 0], stats.Binds.Select(b => b.InBurst)); // 5 s in each burst
        Assert.Equal((25d, Exact(250), Exact(0.25)), (stats.BindSeconds, stats.BindDamage, stats.BindShare));
    }

    [Fact]
    public void A_bind_that_was_not_read_makes_the_sum_at_least()
    {
        var stats = Stats(Graph(100, Unread(Damage((100, 10)), 75, 95), null, [.. Bind(30, 40), .. Bind(80, 90)]));

        Assert.Null(stats.Binds[1].Damage);
        Assert.Equal((AtLeast(100), AtLeast(0.1), 20d), (stats.BindDamage, stats.BindShare, stats.BindSeconds));
    }

    [Fact]
    public void Without_a_bind_or_ring_there_is_no_damage_in_one()
    {
        var stats = Stats(Graph(100, Damage((100, 10))), new StatChoices { Ror = "ring" });

        Assert.Equal((0d, null, null), (stats.BindSeconds, stats.BindDamage, stats.BindShare));
        Assert.Empty(stats.Ror);
        Assert.Equal((null, null), (stats.RorDamage, stats.RorShare));
    }

    [Fact]
    public void The_ring_lasts_as_its_buff_shows()
    {
        var graph = Graph(100, Damage((100, 10)), null, [Use(10, "ring"), .. Buff("ring", 11, 23), .. Buff("ring", 60, 70)]);
        var stats = Stats(graph, new StatChoices { Ror = "ring" });

        Assert.Equal([new Span(11, 23), new Span(60, 70)], stats.Ror.Select(r => r.Time));
        Assert.Equal((Exact(220), Exact(0.22)), (stats.RorDamage, stats.RorShare));
        Assert.Empty(Stats(graph).Ror);
    }

    [Fact]
    public void Without_a_buff_the_ring_lasts_as_long_as_chosen_from_each_use()
    {
        var stats = Stats(Graph(100, Damage((100, 10)), null, Use(10, "ring"), Use(22, "ring"), Use(50, "other"), Use(95, "ring")), new StatChoices { Ror = "ring", RorSeconds = 20 });

        Assert.Equal([new Span(10, 22), new Span(22, 42), new Span(95, 100)], stats.Ror.Select(r => r.Time));
        Assert.Equal(Exact(370), stats.RorDamage);
    }

    // Skills

    private static SkillStats Skill(FightGraph graph) => Stats(graph).Skills.Single(s => s.Id == "a");

    private static (string Id, int Uses, int InBurst, double? Delay, int? Missed) Numbers(FightGraph graph) =>
        Skill(graph) is var s ? (s.Id, s.Uses, s.InBurst, s.Delay, s.Missed) : default;

    [Fact]
    public void Uses_are_counted_and_how_many_were_in_a_burst_of_any_kind()
    {
        var stats = Stats(Graph(200, null, null, Use(5, "a"), Use(10, Burst), Use(12, "a"), Use(13, "b"), Use(60, Mini), Use(61, "a"), Use(90, "a")));

        Assert.Equal([new SkillStats("a", 4, 2, null, null), new SkillStats("b", 1, 1, null, null)], stats.Skills);
        Assert.False(stats.HasReadyTimes);
    }

    [Fact]
    public void Delay_and_missed_uses_from_the_times_it_stood_ready()
    {
        // Cooldown 20: ready at 30 and 60, used 10 s and 30 s later: 40 s are 2 uses.
        var graph = Graph(100, null, null, Use(10, "a"), Ready(30), Use(40, "a"), Ready(60), Use(90, "a"));

        Assert.Equal(("a", 3, 0, 20, 2), Numbers(graph));
        Assert.True(Stats(graph).HasReadyTimes);
    }

    [Fact]
    public void A_skill_that_stands_ready_at_the_end_misses_uses_but_has_no_delay()
    {
        Assert.Equal(("a", 1, 0, null, 3), Numbers(Graph(90, null, null, Use(10, "a"), Ready(30))));
        Assert.Equal(("a", 1, 0, null, 2), Numbers(Graph(89, null, null, Use(10, "a"), Ready(30))));
    }

    [Fact]
    public void Changes_of_phase_are_no_delay()
    {
        // Ready at 30 and used at 60, but nothing was there to hit from 40 to 50; then ready for the last 10 s.
        var graph = Graph(90, null, Transition40To50(90), Use(10, "a"), Ready(30), Use(60, "a"), Ready(80));

        Assert.Equal(("a", 2, 0, 20, 1), Numbers(graph)); // 30 s of a cooldown of 20
    }

    [Fact]
    public void What_was_unseen_between_ready_and_used_gives_no_delay_and_no_cooldown()
    {
        Assert.Equal(("a", 2, 0, null, null), Numbers(Graph(100, null, null, Use(10, "a"), Unseen(20), Ready(30), Unseen(35), Use(40, "a"))));
        // Ready twice: a use between wasn't seen. Only the second time counts.
        Assert.Equal(("a", 2, 0, 5, 0), Numbers(Graph(100, null, null, Use(10, "a"), Ready(30), Ready(60), Use(65, "a"))));
        // Unseen at the end: nobody knows whether it still stood ready.
        Assert.Equal(("a", 1, 0, null, null), Numbers(Graph(100, null, null, Use(10, "a"), Ready(30), Unseen(35))));
    }

    [Fact]
    public void Without_a_cooldown_no_missed_uses_are_told()
    {
        Assert.Equal(("a", 1, 0, 25, null), Numbers(Graph(100, null, null, Ready(5), Use(30, "a"))));
    }

    [Fact]
    public void A_skipped_cooldown_is_not_taken_for_a_short_one()
    {
        // The use at 40 made it ready at once.
        var graph = Graph(100, null, null, Use(10, "a"), Ready(30), Use(40, "a"), Ready(40), Use(50, "a"));

        Assert.Equal(("a", 3, 0, 10, 1), Numbers(graph));
    }

    [Fact]
    public void The_cooldown_is_the_middle_one()
    {
        // 20, 20 and 50 s; ready for 60 s in all.
        var graph = Graph(150, null, null, Use(0, "a"), Ready(20), Use(20, "a"), Ready(40), Use(40, "a"), Ready(90));

        Assert.Equal(("a", 3, 0, 0, 3), Numbers(graph));
    }

    [Fact]
    public void Another_skills_marks_do_not_come_between()
    {
        var graph = Graph(100, null, null, Use(10, "a"), Use(12, "b"), Ready(30), Ready(32, "b"), Use(35, "b"), Use(50, "a"));

        Assert.Equal(("a", 2, 0, 20, 1), Numbers(graph));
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
        Assert.Equal((null, null), Split(Use(10, "a"), Use(30, "a")));
    }

    [Fact]
    public void A_reset_is_not_taken_for_a_short_cooldown()
    {
        // The middle of 20 and 25 s, without the 5; ready for 40 s.
        var skill = Skill(Graph(100, null, null, Use(10, "a"), Ready(30), Use(30, "a"), Skip(35), Ready(35), Use(35, "a"), Ready(60)));

        Assert.Equal((2, 1, 1), (skill.OffCooldown, skill.FromSkips, skill.Missed));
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

    private static FightStats Section(FightGraph graph, double from, double to, StatChoices? choices = null) => FightStats.Of(graph, choices ?? new StatChoices(), new Span(from, to));

    [Fact]
    public void A_section_has_only_its_own_numbers()
    {
        var graph = Graph(200, Damage((100, 10), (200, 30)), Falling(0, 200, 100, 0),
            [Use(10, Burst), Use(120, Burst), Use(5, "a"), Use(130, "a"), Use(160, "b"), .. Bind(90, 110), .. Buff("up", 50, 125)]);

        var stats = Section(graph, 100, 180);

        Assert.Equal((80d, 1d, Exact(2400), 30d, 30d), (stats.Length, stats.ReadShare, stats.Damage, stats.Dps, stats.ActiveDps));
        var burst = Assert.Single(stats.Bursts);
        Assert.Equal((2, new Span(120, 150), Exact(900), Exact(0.375), 0d), (burst.Number, burst.Time, burst.Damage, burst.Share, burst.BelowBest));
        Assert.Equal((Exact(0.375), Exact(0.625)), (stats.BurstShare, stats.OutsideShare));
        var bind = Assert.Single(stats.Binds);
        Assert.Equal((new Span(100, 110), Exact(300), Exact(0.125)), (bind.Time, bind.Damage, bind.Share));
        Assert.Equal([("a", 1, 1), ("b", 1, 0)], stats.Skills.Select(s => (s.Id, s.Uses, s.InBurst)));
        Assert.Equal(25, Assert.Single(stats.Buffs).Seconds);
        Assert.Equal([(null, 2, new Span(100, 120)), (BurstKind.Burst, 2, new Span(120, 150)), (null, 3, new Span(150, 180))], stats.Parts.Select(p => (p.Kind, p.Number, p.Time)));
    }

    [Fact]
    public void A_burst_the_section_cuts_is_not_compared()
    {
        var graph = Graph(100, Damage((100, 10)), null, Use(10, Burst), Use(60, Burst));

        var stats = Section(graph, 20, 100);

        Assert.Equal([(new Span(20, 40), Exact(200), null), (new Span(60, 90), Exact(300), 0d)], stats.Bursts.Select(b => (b.Time, b.Damage!.Value, b.BelowBest)));
        Assert.All(stats.Bursts[0].Opening, Assert.Null); // its first seconds aren't in it
        Assert.Equal(1, Assert.Single(stats.Groups).Count);
        Assert.Empty(Section(graph, 41, 59).Bursts);
    }

    [Fact]
    public void Waiting_and_skips_in_a_section_go_by_what_came_before_it()
    {
        // Cooldown 20; ready at 30, 60 and, by a skip, 80.
        var graph = Graph(130, null, null, Use(10, "a"), Ready(30), Use(40, "a"), Ready(60), Use(80, "a"), Ready(80), Use(81, "a"));

        var skill = Assert.Single(Section(graph, 50, 90).Skills);
        Assert.Equal((2, 1, 1, 10.5, 1), (skill.Uses, skill.OffCooldown!.Value, skill.FromSkips!.Value, skill.Delay!.Value, skill.Missed!.Value));

        // Not used, but it could have been.
        Assert.Equal(("a", 0, (double?)null, 1), Assert.Single(Section(Graph(100, null, null, Use(10, "a"), Ready(30), Use(90, "a")), 35, 60).Skills) is var s ? (s.Id, s.Uses, s.Delay, s.Missed!.Value) : default);
    }

    [Fact]
    public void All_of_the_fight_as_a_section_is_the_fight()
    {
        var graph = Graph(100, Damage((40, 10), (50, 0), (100, 20)), Transition40To50(100), [Use(10, Burst), Use(12, "a"), Ready(30), Use(35, "a"), Ready(70), .. Bind(15, 25)]);
        var (all, section) = (Stats(graph), Section(graph, 0, 100));

        Assert.Equal((all.Damage, all.Dps, all.ActiveDps, all.BurstShare, all.OutsideShare, all.BindDamage), (section.Damage, section.Dps, section.ActiveDps, section.BurstShare, section.OutsideShare, section.BindDamage));
        Assert.Equal(all.Skills, section.Skills);
        Assert.Equal(all.NoDamage, section.NoDamage);
        Assert.Equal(all.Parts.Select(p => p.Time), section.Parts.Select(p => p.Time));
    }

    // Buffs

    [Fact]
    public void Uptime_of_buffs_leaves_out_changes_of_phase_and_the_bind()
    {
        var stats = Stats(Graph(70, null, Transition40To50(70), [.. Buff("one", 0, 10), .. Buff("one", 35, 55), .. Bind(5, 15)]));

        var buff = Assert.Single(stats.Buffs);
        Assert.Equal(("one", 20d), (buff.Id, buff.Seconds));
        Assert.Equal(20 / 60d, buff.Share, 9);
    }
}
