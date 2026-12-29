using MapleOverlay.Features.Common;
using MapleOverlay.Features.DamageGraph;
using MapleOverlay.Features.DamageGraph.Graph;

namespace MapleOverlay.Features.Tests.DamageGraph.Graph;

public class FightGraphTests
{
    private const string Burst = BurstCooldowns.BurstId, Mini = BurstCooldowns.MiniBurstId;

    /// <summary>A reading each second from <paramref name="from"/> to <paramref name="to"/>.</summary>
    private static IEnumerable<DamageReading> Steady(int from, int to, long perSecond, long start = 0) =>
        Enumerable.Range(from, to - from + 1).Select(s => new DamageReading(s, start + ((s - from) * perSecond)));

    private static IEnumerable<HpReading> Falling(int from, int to, double first, double last) =>
        Enumerable.Range(from, to - from + 1).Select(s => new HpReading(s, first + ((last - first) * (s - from) / (to - from))));

    private static FightMark Use(double at, string id) => new(at, FightMarkTypes.SkillUsed, id);

    private static FightGraph Graph(double seconds, IEnumerable<DamageReading>? damage = null, IEnumerable<HpReading>? hp = null, params FightMark[] marks) =>
        new(new SavedFight
        {
            Kind = FightKind.Boss, StartedUtc = DateTimeOffset.UnixEpoch, Seconds = seconds,
            Damage = [.. damage ?? []], BossHp = [.. hp ?? []], Marks = marks,
        });

    // Damage

    [Fact]
    public void Steady_damage_gives_the_same_rate_once_a_second_was_read()
    {
        var graph = Graph(20, Steady(0, 20, 50));

        var line = Assert.Single(graph.PerSecond);
        Assert.Equal((1, 20), (line[0].Seconds, line[^1].Seconds));
        Assert.All(line, p => Assert.Equal(50, p.Value, 6));
        Assert.Empty(graph.Total.Gaps);
    }

    [Fact]
    public void A_hit_counts_in_the_last_seconds_the_player_chose()
    {
        // 300 between seconds 10 and 11, nothing else.
        var graph = Graph(20, Enumerable.Range(0, 21).Select(s => new DamageReading(s, s <= 10 ? 0 : 300)));

        double[] At(params double[] times) => [.. times.Select(t => Math.Round(graph.At(t).PerSecond!.Value, 6))];
        Assert.Equal([0, 30, 60, 60, 30, 0], At(10, 10.5, 11, 15, 15.5, 16)); // 5 s at first
        graph.Count(new DpsWay(1));
        Assert.Equal([0, 150, 300, 150, 0], At(10, 10.5, 11, 11.5, 12));
        Assert.Equal(300, graph.PerSecond.Single().Max(p => p.Value), 6);
        Assert.Null(graph.At(0.5).PerSecond);
    }

    [Fact]
    public void The_whole_fights_average_counts_the_damage_over_a_gap_too()
    {
        var graph = Graph(40, [.. Steady(0, 10, 10), .. Steady(20, 40, 10, start: 600)]);
        graph.Count(DpsWay.WholeFight);

        Assert.Equal((10d, 30d, 20d), (graph.At(5).PerSecond, graph.At(20).PerSecond, graph.At(40).PerSecond));
        Assert.Null(graph.At(15).PerSecond);
        Assert.Equal(2, graph.PerSecond.Count);

        // A late first total of 0 may be where the counting began.
        var late = Graph(20, Steady(10, 20, 50));
        late.Count(DpsWay.WholeFight);
        Assert.Equal(50, late.At(15).PerSecond!.Value, 6);
    }

    [Fact]
    public void A_silence_is_a_gap_and_nothing_is_drawn_or_read_in_it()
    {
        var graph = Graph(40, [.. Steady(0, 10, 10), .. Steady(20, 40, 10, start: 600)]);

        Assert.Equal([new Span(10, 20)], graph.Total.Gaps);
        Assert.Equal(2, graph.PerSecond.Count);
        Assert.Equal(10, graph.PerSecond[0][^1].Value, 6); // the jump over the gap isn't in the rate beside it
        Assert.Equal(10, graph.PerSecond[1][0].Value, 6);
        Assert.Null(graph.At(15).PerSecond);
        Assert.Null(graph.At(15).Total);
        Assert.Equal(100, graph.At(10).Total);
        Assert.Equal(50, graph.AverageOver(new Span(10, 20)));
    }

    [Fact]
    public void Two_seconds_between_readings_is_no_gap()
    {
        Assert.Empty(Graph(4, [new(0, 0), new(2, 10), new(4, 20)]).Total.Gaps);
        Assert.Equal([new Span(0, 2.1)], Graph(3, [new(0, 0), new(2.1, 10), new(3, 20)]).Total.Gaps);
    }

    [Fact]
    public void A_late_first_and_an_early_last_reading_are_gaps_without_an_average()
    {
        var graph = Graph(30, Steady(5, 20, 10, start: 40));

        Assert.Equal([new Span(0, 5), new Span(20, 30)], graph.Total.Gaps);
        Assert.All(graph.Total.Gaps, g => Assert.Null(graph.AverageOver(g)));
        Assert.Null(graph.At(0).Total);
        Assert.Null(graph.At(30).Total);
        Assert.Equal(40, graph.At(5).Total);
    }

    [Fact]
    public void A_single_reading_between_gaps_gives_a_total_but_no_rate()
    {
        var graph = Graph(20, [.. Steady(0, 5, 10), new(10, 80), .. Steady(15, 20, 10, start: 100)]);

        Assert.Equal(2, graph.PerSecond.Count);
        Assert.Equal((80d, null), (graph.At(10).Total, graph.At(10).PerSecond));
    }

    [Fact]
    public void A_fight_with_nothing_read_has_an_empty_graph()
    {
        var graph = Graph(20);

        Assert.True(graph.Total.IsEmpty && graph.Hp.IsEmpty);
        Assert.Empty(graph.PerSecond);
        Assert.Empty(graph.Total.Gaps);
        Assert.Equal(1, graph.TotalScale(true));
        var row = Assert.Single(graph.Rows);
        Assert.Equal((RowKind.Whole, null, null, null), (row.Kind, row.Damage, row.Share, row.HpLost));
        Assert.Null(graph.At(5).BossHp);
    }

    // Phases

    [Fact]
    public void Hp_that_jumps_up_by_more_than_twenty_points_begins_a_phase()
    {
        var graph = Graph(31, hp: [.. Falling(0, 10, 100, 1), .. Falling(11, 20, 100, 2), .. Falling(21, 31, 100, 0)]);

        Assert.Equal([0d, 11, 21], graph.Hp.Phases.Select(p => p.First.Seconds));
        Assert.Equal((300d, 100d), (graph.Hp.Full(true), graph.Hp.Full(false)));
        Assert.Equal([200d, 100, 0], Enumerable.Range(0, 3).Select(i => graph.Hp.Added(i, joined: true)));
        Assert.Equal(0, graph.Hp.Added(0, joined: false));
        Assert.Equal((1, 100d), graph.At(11).BossHp);
        Assert.Equal((0, 1d), graph.At(10.5).BossHp);
    }

    [Fact]
    public void Healing_by_twenty_points_or_less_is_the_same_phase()
    {
        var graph = Graph(3, hp: [new(0, 60), new(1, 50), new(2, 70), new(3, 65)]);

        Assert.Single(graph.Hp.Phases);
    }

    [Fact]
    public void Hp_lost_adds_up_over_the_phases()
    {
        var graph = Graph(21, hp: [.. Falling(0, 10, 100, 0), .. Falling(11, 21, 100, 0)]);

        var (lost, complete) = graph.Hp.Lost(new Span(5, 16))!.Value;
        Assert.Equal(100, lost, 6);
        Assert.True(complete);
        Assert.Equal(200, graph.Rows[^1].HpLost!.Value.Value, 6);
    }

    [Fact]
    public void A_gap_inside_a_phase_hides_no_hp_but_one_over_the_edge_or_between_phases_does()
    {
        var inside = Graph(30, hp: [.. Falling(0, 10, 100, 80), .. Falling(20, 30, 50, 40)]);
        Assert.Equal((60, true), inside.Hp.Lost(new Span(0, 30)));
        Assert.Equal((20, false), inside.Hp.Lost(new Span(0, 15)));
        Assert.Null(inside.Hp.Lost(new Span(12, 18)));

        var between = Graph(30, hp: [.. Falling(0, 10, 100, 5), .. Falling(20, 30, 100, 90)]);
        Assert.Equal((105, false), between.Hp.Lost(new Span(0, 30)));
    }

    // Bursts

    [Fact]
    public void Burst_windows_run_thirty_and_twenty_seconds_from_the_use()
    {
        var graph = Graph(200, null, null, Use(5, Burst), Use(65, Mini), Use(190, Mini));

        Assert.Equal(
            [new(BurstKind.Burst, new Span(5, 35)), new(BurstKind.MiniBurst, new Span(65, 85)), new BurstWindow(BurstKind.MiniBurst, new Span(190, 200))],
            graph.Bursts);
        Assert.Empty(graph.Uses);
    }

    [Fact]
    public void Both_buttons_marked_within_a_second_and_a_half_are_one_use_of_unknown_kind()
    {
        Assert.Equal([new BurstWindow(BurstKind.Unknown, new Span(10, 30))], Graph(100, null, null, Use(10, Mini), Use(11.5, Burst)).Bursts);
        Assert.Equal([new BurstWindow(BurstKind.Burst, new Span(11.6, 41.6))], Graph(100, null, null, Use(10, Mini), Use(11.6, Burst)).Bursts); // two uses
    }

    [Fact]
    public void A_burst_wins_over_a_mini_burst_that_overlaps_it()
    {
        Assert.Equal([new BurstWindow(BurstKind.Burst, new Span(10, 40))], Graph(100, null, null, Use(10, Burst), Use(25, Mini)).Bursts);
        Assert.Equal([new BurstWindow(BurstKind.Burst, new Span(25, 55))], Graph(100, null, null, Use(10, Mini), Use(25, Burst)).Bursts);
        Assert.Equal([new Span(10, 25), new Span(25, 45)], Graph(100, null, null, Use(10, Mini), Use(25, Mini)).Bursts.Select(b => b.Time));
    }

    private static FightMark[] Buff(string id, double from, double to) =>
        [new(from, FightMarkTypes.BuffAppeared, id + "-character-1"), new(to, FightMarkTypes.BuffDisappeared, id + "-character-1")];

    [Fact]
    public void The_bursts_buffs_tell_which_burst_it_was_and_have_no_bars_of_their_own()
    {
        // As read in a real fight: both slots go dark with the burst, and the mini burst's buff shows during it too.
        var graph = Graph(114, null, null, [Use(2.8, Burst), Use(3, Mini), .. Buff(BurstCooldowns.MiniBurstBuff, 3.8, 20.9), .. Buff(BurstCooldowns.BurstBuff, 4.6, 33.6),
            Use(79.2, Mini), .. Buff(BurstCooldowns.MiniBurstBuff, 79.2, 94.6)]);

        Assert.Equal([BurstKind.Burst, BurstKind.MiniBurst], graph.Bursts.Select(b => b.Kind));
        Assert.Equal([2.8, 79.2], graph.Bursts.Select(b => b.Time.From));
        Assert.Empty(graph.Bars);
    }

    [Fact]
    public void A_burst_whose_use_was_not_read_is_known_from_its_buff()
    {
        var graph = Graph(200, null, null, [.. Buff(BurstCooldowns.BurstBuff, 10, 39), .. Buff(BurstCooldowns.MiniBurstBuff, 9, 26), .. Buff(BurstCooldowns.MiniBurstBuff, 70, 88)]);

        Assert.Equal([new(BurstKind.Burst, new Span(10, 39)), new BurstWindow(BurstKind.MiniBurst, new Span(70, 88))], graph.Bursts);
    }

    [Fact]
    public void The_mini_bursts_buff_alone_does_not_tell_where_the_bursts_was_never_read()
    {
        Assert.Equal(BurstKind.Unknown, Assert.Single(Graph(60, null, null, [Use(3, Burst), Use(3, Mini), .. Buff(BurstCooldowns.MiniBurstBuff, 4, 20)]).Bursts).Kind);
    }

    // Bars and uses

    [Fact]
    public void Bars_have_the_bind_first_and_run_from_the_start_or_to_the_end_where_no_mark_says_otherwise()
    {
        var graph = Graph(100, null, null,
            new(5, FightMarkTypes.BuffAppeared, "summon-4"), new(8, FightMarkTypes.BuffDisappeared, "fatal"), new(20, FightMarkTypes.BindAppeared, null),
            new(25, FightMarkTypes.BuffDisappeared, "summon-4"), new(30, FightMarkTypes.BindEnded, null), new(90, FightMarkTypes.BuffAppeared, "fatal"));

        Assert.Equal([null, "fatal", "summon-4"], graph.Bars.Select(b => b.Id));
        Assert.Equal([new Span(20, 30)], graph.Bars[0].Bars);
        Assert.Equal([new Span(0, 8), new Span(90, 100)], graph.Bars[1].Bars);
        Assert.Equal([new Span(5, 25)], graph.Bars[2].Bars);
    }

    [Fact]
    public void A_moment_lists_the_skills_used_around_it()
    {
        var graph = Graph(100, null, null, Use(10, "b"), Use(10.4, "a"), Use(12, "b"));

        Assert.Equal(["b", "a"], graph.At(10.1).Uses.Select(u => u.Id));
        Assert.Equal(["a", "b"], graph.SkillIds);
    }

    [Fact]
    public void Skills_are_in_the_order_of_their_numbers()
    {
        var graph = Graph(100, null, null, Use(10, "skill-notifier-33"), Use(11, "skill-notifier-4"), Use(12, "charge-3"));

        Assert.Equal(["charge-3", "skill-notifier-4", "skill-notifier-33"], graph.SkillIds);
    }

    // Table

    [Fact]
    public void The_table_has_each_burst_the_rest_and_the_whole_fight()
    {
        var graph = Graph(100, Steady(0, 100, 10), Falling(0, 100, 100, 0), Use(10, Burst), Use(60, Mini));

        Assert.Equal([RowKind.Burst, RowKind.Burst, RowKind.Rest, RowKind.Whole], graph.Rows.Select(r => r.Kind));
        Assert.Equal([300d, 200, 500, 1000], graph.Rows.Select(r => Math.Round(r.Damage!.Value.Value, 6)));
        Assert.Equal([0.3, 0.2, 0.5, 1], graph.Rows.Select(r => Math.Round(r.Share!.Value.Value, 6)));
        Assert.Equal([30d, 20, 50, 100], graph.Rows.Select(r => Math.Round(r.HpLost!.Value.Value, 6)));
        Assert.All(graph.Rows, r => Assert.Equal((Certainty.Exact, 0d), (r.Damage!.Value.Certainty, r.NotRead)));
    }

    [Fact]
    public void A_gap_inside_a_burst_is_marked_but_its_damage_is_known()
    {
        var graph = Graph(60, [.. Steady(0, 15, 10), .. Steady(25, 60, 10, start: 400)], null, Use(10, Burst));

        Assert.Equal(new Amount(450, Certainty.Exact), graph.Rows[0].Damage);
        Assert.Equal(10, graph.Rows[0].NotRead);
    }

    [Fact]
    public void A_gap_over_a_bursts_edge_makes_its_damage_a_lower_limit_and_the_rest_an_upper_one()
    {
        var graph = Graph(60, [.. Steady(0, 30, 10), .. Steady(50, 60, 10, start: 500)], null, Use(10, Burst));

        Assert.Equal(new Amount(200, Certainty.AtLeast), graph.Rows[0].Damage);
        Assert.Equal((10, 20), (graph.Rows[0].NotRead, graph.Rows[^1].NotRead));
        Assert.Equal(new Amount(400, Certainty.AtMost), graph.Rows[1].Damage);
        Assert.Equal(new Amount(600, Certainty.Exact), graph.Rows[2].Damage);
    }

    [Fact]
    public void A_burst_wholly_in_a_gap_has_no_damage_and_so_has_the_rest()
    {
        var graph = Graph(100, [.. Steady(0, 10, 10), .. Steady(60, 100, 10, start: 900)], null, Use(20, Mini));

        Assert.Null(graph.Rows[0].Damage);
        Assert.Null(graph.Rows[0].Share);
        Assert.Null(graph.Rows[1].Damage);
        Assert.Equal(1300, graph.Rows[2].Damage!.Value.Value);
    }

    [Fact]
    public void Damage_before_the_first_total_counts_but_a_late_first_total_of_zero_leaves_it_open()
    {
        Assert.Equal(new Amount(190, Certainty.Exact), Graph(20, Steady(5, 20, 10, start: 40)).Rows[^1].Damage);
        Assert.Equal(new Amount(150, Certainty.AtLeast), Graph(20, Steady(5, 20, 10)).Rows[^1].Damage);
        Assert.Equal(new Amount(150, Certainty.AtLeast), Graph(20, Steady(0, 15, 10)).Rows[^1].Damage);
        Assert.Null(Graph(20, Steady(0, 15, 10)).Rows[^1].Share);
    }

    // Scales

    [Fact]
    public void The_totals_scale_makes_damage_and_flipped_hp_meet_at_the_end()
    {
        Assert.Equal(1000, Graph(100, Steady(0, 100, 10), Falling(0, 100, 100, 0)).TotalScale(true), 6);
        Assert.Equal(2000, Graph(100, Steady(0, 100, 10), Falling(0, 100, 100, 50)).TotalScale(true), 6); // half the boss
        Assert.Equal(1000, Graph(100, Steady(0, 100, 10), Falling(0, 100, 100, 99)).TotalScale(true), 6);
        var phases = Graph(21, Steady(0, 21, 10), [.. Falling(0, 10, 100, 0), .. Falling(11, 21, 100, 50)]);
        Assert.Equal((280, 210), (Math.Round(phases.TotalScale(true)), Math.Round(phases.TotalScale(false))));
    }

    [Theory]
    [InlineData(100, 4, 25)]
    [InlineData(37, 4, 10)]
    [InlineData(3.1e12, 5, 8e11)]
    [InlineData(0, 5, 1)]
    public void Steps_are_round(double max, int steps, double expected) => Assert.Equal(expected, Scale.Step(max, steps));

    [Theory]
    [InlineData(0, "0")]
    [InlineData(373.6e12, "374T")]
    [InlineData(1120.7e12, "1,120T")]
    [InlineData(1.25e12, "1.3T")]
    [InlineData(85.44e9, "85.4B")]
    public void Numbers_of_a_scale_are_short(double damage, string expected) => Assert.Equal(expected, GraphText.OnScale(damage));

    // Without damage

    [Fact]
    public void Three_seconds_without_damage_are_a_stretch_but_a_gap_or_less_is_not()
    {
        DamageReading[] damage = [.. Steady(0, 10, 10), .. Steady(11, 14, 0, start: 100), .. Steady(15, 20, 10, start: 110), new(21, 160), new(22, 160), .. Steady(30, 33, 0, start: 160), new(34, 200)];

        Assert.Equal([new Span(10, 14), new Span(30, 33)], Graph(34, damage).NoDamage);
    }

    [Fact]
    public void Damage_during_the_bind_is_counted_for_each_row()
    {
        var graph = Graph(100, Steady(0, 100, 10), null, Use(10, Burst),
            new(35, FightMarkTypes.BindAppeared, null), new(45, FightMarkTypes.BindEnded, null), new(60, FightMarkTypes.BindAppeared, null), new(70, FightMarkTypes.BindEnded, null));

        Assert.Equal([50d, 150, 200], graph.Rows.Select(r => Math.Round(r.Bound!.Value.Value, 6)));
    }

    // Options

    [Fact]
    public void Skills_of_a_fight_get_colours_of_their_own_and_keep_them()
    {
        var options = new GraphOptions();

        Assert.True(options.GiveColors(["a", "b"]));
        Assert.True(options.GiveColors(["c", "b"]));
        Assert.False(options.GiveColors(["a", "c"]));
        Assert.Equal((0, 1, 0), (options.SkillColors["a"], options.SkillColors["b"], options.SkillColors["c"]));
    }

    [Fact]
    public void Only_the_shading_of_the_bind_and_buffs_start_hidden()
    {
        var options = new GraphOptions();

        Assert.All([GraphKeys.Damage, GraphKeys.Total, GraphKeys.BossHp, GraphKeys.Burst, GraphKeys.NoDamage, GraphKeys.Skill("a")], k => Assert.True(options.IsShown(k)));
        Assert.All([GraphKeys.Buff(null), GraphKeys.Buff("fatal")], k => Assert.False(options.IsShown(k)));
        options.Shown[GraphKeys.Buff("fatal")] = true;
        Assert.True(options.IsShown(GraphKeys.Buff("fatal")));
    }

    [Fact]
    public void Fights_are_listed_under_the_day_they_were()
    {
        var today = new DateTime(2026, 1, 2);
        Assert.Equal(["Today", "Yesterday", "Wed 31 Dec 2025"], new[] { 0, 1, 2 }.Select(d => FightList.Day(today.AddDays(-d), today)));
    }
}
