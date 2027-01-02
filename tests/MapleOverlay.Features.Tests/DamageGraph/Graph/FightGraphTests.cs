using MapleOverlay.Features.Common;
using MapleOverlay.Features.DamageGraph;
using MapleOverlay.Features.DamageGraph.Graph;

namespace MapleOverlay.Features.Tests.DamageGraph.Graph;

public class FightGraphTests
{
    [Fact]
    public void With_the_restarts_kept_only_they_part_phases_and_marked_stretches_are_transitions()
    {
        // The bar is hidden twice; Battle Analysis was started again only after the second time.
        IReadOnlyList<HpReading> hp = [new(0, 100), new(1, 90), new(10, 80), new(11, 70), new(20, 60), new(21, 50)];
        var fight = new SavedFight
        {
            Kind = FightKind.Boss, StartedUtc = default, Seconds = 30, BossHp = hp, RestartsRecorded = true,
            Marks = [new(22, FightMarkTypes.AnalysisRestarted, null)],
        };

        var graph = new FightGraph(fight);
        Assert.Equal(2, graph.Phases.Count);
        Assert.Equal((11d, 20d), (Assert.Single(graph.Hp.Transitions).From, graph.Hp.Transitions[0].To));
        Assert.Single(new FightGraph(fight with { Marks = [] }).Phases);

        var marked = new FightGraph(fight with { MarkedTransitions = graph.Marking(new(2, 8)) });
        Assert.Equal(2, marked.Hp.Transitions.Count);
        Assert.Equal(2, marked.Phases.Count);
        Assert.Empty(marked.Unmarking(5));

        var named = new FightGraph(fight with { PhaseNames = graph.Renamed(1, " Second form ") });
        Assert.Equal((null, "Second form"), (named.NameOfPhase(0), named.NameOfPhase(1)));
        Assert.Empty(named.Renamed(1, " "));
    }

    [Fact]
    public void Phases_the_player_merges_or_deletes_are_one()
    {
        // Silences of 9 s make three phases.
        IReadOnlyList<HpReading> hp = [new(0, 100), new(1, 90), new(10, 80), new(11, 70), new(20, 60), new(21, 50)];
        var fight = new SavedFight { Kind = FightKind.Boss, StartedUtc = default, Seconds = 30, BossHp = hp };
        var graph = new FightGraph(fight);
        Assert.Equal(3, graph.Phases.Count);

        var (joined, deleted) = graph.Merged(1);
        var merged = new FightGraph(fight with { JoinedPhases = joined, DeletedPhases = deleted });
        Assert.Equal(2, merged.Phases.Count);
        Assert.Single(merged.Hp.Transitions);

        var (left, gone) = graph.Without(1);
        var without = new FightGraph(fight with { JoinedPhases = left, DeletedPhases = gone });
        Assert.Single(without.Phases);
        Assert.Empty(without.Hp.Transitions);
        Assert.Equal((0d, 21d), (without.Hp.Phases[0].First.Seconds, without.Hp.Phases[0].Last.Seconds));
    }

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
        Assert.Equal([0, 50, 100, 100, 50, 0], At(10, 10.5, 11, 13, 13.5, 14)); // 3 s at first
        graph.Count(new DpsWay(1));
        Assert.Equal([0, 150, 300, 150, 0], At(10, 10.5, 11, 11.5, 12));
        Assert.Equal(300, graph.PerSecond.Single().Max(p => p.Value), 6);
        Assert.Null(graph.At(0.5).PerSecond);
    }

    [Fact]
    public void A_burst_button_ready_again_within_seconds_was_not_used()
    {
        const string Mini = "skill-notifier-mini-burst";
        var fight = Graph(200, []).Fight with
        {
            Marks =
            [
                new(10, FightMarkTypes.SkillReady, Mini),
                new(14, FightMarkTypes.SkillUsed, Mini), new(18, FightMarkTypes.SkillReady, Mini), // scenery taken for a cooldown
                new(50, FightMarkTypes.SkillUsed, Mini), new(50.1, FightMarkTypes.SkillReady, Mini), new(50.2, FightMarkTypes.SkillUsed, Mini),
                new(103, FightMarkTypes.SkillReady, Mini),
                new(120, FightMarkTypes.SkillUsed, "other"), new(121, FightMarkTypes.SkillReady, "other"), // other skills can be that quick
            ],
        };
        var graph = new FightGraph(fight);
        Assert.Equal([new BurstWindow(BurstKind.MiniBurst, new Span(50.2, 70.2))], graph.Bursts);
        Assert.Equal(["other"], graph.Uses.Select(u => u.Id));
        Assert.Equal(5, graph.Fight.Marks.Count);
    }

    private const string BurstButton = "skill-notifier-burst", MiniButton = "skill-notifier-mini-burst";

    private static IEnumerable<string?> BurstsOf(FightKind kind, params FightMark[] marks) =>
        new FightGraph(Graph(200, []).Fight with { Kind = kind, Marks = marks }).Fight.Marks.Where(m => m.Type == FightMarkTypes.SkillUsed).Select(m => m.Id);

    [Fact]
    public void A_mini_burst_after_which_only_its_own_button_came_ready_was_the_burst() =>
        Assert.Equal([BurstButton, MiniButton], BurstsOf(FightKind.Boss,
            // As logged: an Origin burst whose slot showed 54 before 110.
            new(22.824, FightMarkTypes.SkillUsed, MiniButton), new(57.362, FightMarkTypes.SkillsUnseen, null),
            new(80.155, FightMarkTypes.SkillReady, MiniButton), new(83.958, FightMarkTypes.SkillUsed, MiniButton),
            new(140.483, FightMarkTypes.SkillReady, MiniButton), new(140.483, FightMarkTypes.SkillReady, BurstButton)));

    [Fact]
    public void Bursts_pressed_as_they_came_ready_are_kept_and_what_looked_like_a_mini_burst_before_one_is_not() =>
        Assert.Equal([(9.765, BurstKind.Burst), (65.531, BurstKind.MiniBurst), (120.932, BurstKind.Burst), (177.255, BurstKind.MiniBurst)],
            new FightGraph(Graph(200, []).Fight with
            {
                Marks = // as logged
                [
                    new(6.398, FightMarkTypes.SkillUsed, MiniButton), new(9.765, FightMarkTypes.SkillUsed, MiniButton), new(64.663, FightMarkTypes.SkillReady, MiniButton),
                    new(65.531, FightMarkTypes.SkillUsed, MiniButton), new(120.331, FightMarkTypes.SkillReady, MiniButton),
                    new(120.932, FightMarkTypes.SkillUsed, BurstButton), new(121.132, FightMarkTypes.SkillReady, BurstButton), new(176.588, FightMarkTypes.SkillReady, MiniButton),
                    new(177.255, FightMarkTypes.SkillUsed, MiniButton),
                ],
            }).Bursts.Select(b => (b.Time.From, b.Kind)));

    [Theory]
    [InlineData(50.0, true)] // the burst's button was cooling until then
    [InlineData(null, false)] // it may have been up all along: scenery taken for a cooldown
    public void A_last_burst_pressed_as_it_came_ready_is_kept(double? earlier, bool kept)
    {
        FightMark[] before = earlier is { } at ? [new(at, FightMarkTypes.SkillUsed, BurstButton), new(at + 55, FightMarkTypes.SkillReady, MiniButton)] : [new(105, FightMarkTypes.SkillReady, MiniButton)];
        Assert.Equal(kept ? [BurstButton, BurstButton] : [], BurstsOf(FightKind.Boss,
            [.. before, new(161, FightMarkTypes.SkillUsed, BurstButton), new(162, FightMarkTypes.SkillReady, BurstButton)]));
    }

    [Fact]
    public void A_mini_burst_while_the_burst_was_cooling_stays_one() =>
        Assert.Equal([BurstButton, MiniButton], BurstsOf(FightKind.Boss,
            new(10, FightMarkTypes.SkillUsed, BurstButton), new(60, FightMarkTypes.SkillReady, MiniButton),
            new(61, FightMarkTypes.SkillUsed, MiniButton), new(116, FightMarkTypes.SkillReady, MiniButton), new(129, FightMarkTypes.SkillReady, BurstButton)));

    [Theory]
    [InlineData(FightKind.Boss, 84, 75, MiniButton)] // the bar was gone when the burst may have come ready
    [InlineData(FightKind.Boss, 80.4, 30, MiniButton)] // used again at once: the burst may have been a moment behind
    [InlineData(FightKind.Run, 84, 30, MiniButton)] // a burst before the log started may still have been cooling
    [InlineData(FightKind.Run, 110, 30, BurstButton)] // too long for that
    public void A_mini_burst_stays_one_unless_the_cooldowns_rule_it_out(FightKind kind, double again, double unseen, string expected) =>
        Assert.Equal([expected, MiniButton], BurstsOf(kind,
            new(23, FightMarkTypes.SkillUsed, MiniButton), new(unseen, FightMarkTypes.SkillsUnseen, null), new(80, FightMarkTypes.SkillReady, MiniButton),
            new(again, FightMarkTypes.SkillUsed, MiniButton), new(again + 56, FightMarkTypes.SkillReady, BurstButton)));

    [Fact]
    public void Transitions_never_count_for_the_rate_and_take_no_time_once_folded()
    {
        // 10 a second but for a transition from 10 to 20, all of it read.
        var damage = Enumerable.Range(0, 31).Select(s => new DamageReading(s, 10 * (s <= 10 ? s : Math.Max(10, s - 10))));
        var graph = Graph(30, damage, [.. Falling(0, 10, 100, 50), .. Falling(20, 30, 50, 0)]);
        Assert.Equal((new Span(0, 30), 22d, false), (graph.Shown.Single(), graph.Clock(22), graph.IsCut));
        Assert.All(graph.PerSecond.SelectMany(l => l), p => Assert.Equal(10, p.Value, 6));
        graph.Count(DpsWay.WholeFight);
        Assert.Equal(10, graph.At(30).PerSecond!.Value, 6);

        graph.Count(DpsWay.WholeFight, fold: true);
        Assert.Equal([new Span(0, 10), new Span(20, 30)], graph.Shown);
        Assert.Equal((2, 2, 12d, true), (graph.PerSecond.Count, graph.Totals.Count, graph.Clock(22), graph.IsCut));
        Assert.Equal(10, graph.At(30).PerSecond!.Value, 6);
        graph.Pick(0, false);
        Assert.Equal([new Span(20, 30)], graph.Shown);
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
        Assert.Equal(1, graph.TotalScale());
        var row = Assert.Single(graph.Rows);
        Assert.Equal((RowKind.Whole, null, null, null), (row.Kind, row.Damage, row.Share, row.HpLost));
        Assert.Null(graph.At(5).BossHp);
    }

    // Phases

    private static FightGraph TwoPhases(IEnumerable<DamageReading>? damage = null) =>
        Graph(40, damage ?? [.. Steady(0, 20, 10), .. Steady(21, 40, 30, start: 230)], [.. Falling(0, 19, 100, 5), .. Falling(20, 40, 100, 0)]);

    [Fact]
    public void Damage_and_dps_start_over_in_each_phase_on_request()
    {
        var graph = TwoPhases();
        Assert.Equal((350d, 350 / 25d), (graph.At(25).Total, Whole(true)));

        Assert.Equal(150 / 5d, Whole(false));
        Assert.True(graph.StartsOver);
        Assert.Equal((150d, false), (graph.At(25).Total, graph.At(25).AtLeast));
        Assert.Equal([new Span(0, 20), new Span(20, 40)], graph.Phases);
        Assert.Equal([(0d, 200d), (0d, 600d)], graph.Totals.Select(l => (l[0].Value, l[^1].Value)));
        // The last seconds don't reach back into the phase before.
        graph.Count(new DpsWay(10), joined: false);
        Assert.Equal((10d, 30d), (graph.At(19).PerSecond, graph.At(22).PerSecond));
        Assert.Null(graph.At(20.5).PerSecond);
        Assert.True(graph.PerSecond[1][0].Seconds >= 21);

        double? Whole(bool joined)
        {
            graph.Count(DpsWay.WholeFight, joined);
            return graph.At(25).PerSecond;
        }
    }

    [Fact]
    public void A_phase_that_began_unread_counts_at_least_what_was_read()
    {
        var graph = TwoPhases([.. Steady(0, 15, 10), .. Steady(24, 40, 30, start: 320)]);
        graph.Count(DpsWay.WholeFight, joined: false);

        Assert.Equal((30d, true, 30d), (graph.At(25).Total, graph.At(25).AtLeast, graph.At(25).PerSecond));
        Assert.Equal((100d, false), (graph.At(10).Total, graph.At(10).AtLeast));
        Assert.Null(graph.At(22).Total);
    }

    [Fact]
    public void Phases_can_be_left_out_but_not_all()
    {
        var graph = TwoPhases();

        graph.Pick(0, false);
        graph.Pick(1, false);

        Assert.Equal([0], graph.Hidden);
        Assert.Equal([new Span(20, 40)], graph.Shown);
        Assert.Equal((100d, 0d), (graph.Hp.Full(true, graph.Hidden), graph.Hp.Added(1, true, graph.Hidden)));
        Assert.Equal((200d, 800d), (graph.Totals.Single()[0].Value, graph.Totals.Single()[^1].Value)); // still the total of the fight
        Assert.All(graph.PerSecond.SelectMany(l => l), p => Assert.InRange(p.Seconds, 20, 40));
        graph.Pick(0, true);
        Assert.Equal([new Span(0, 40)], graph.Shown);
        Assert.Equal(800, graph.TotalScale(), 6);
    }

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
    public void Hp_unread_for_five_seconds_is_a_transition_also_when_the_bar_goes_on_where_it_was()
    {
        // Phases 1 and 2 share a bar, phase 3 has one of its own; 3 s without a reading are no transition.
        var graph = Graph(70, [.. Steady(0, 20, 10), .. Enumerable.Range(21, 11).Select(s => new DamageReading(s, 200)), .. Steady(32, 70, 10, 210)],
            [.. Falling(0, 10, 100, 80), .. Falling(13, 20, 75, 60), .. Falling(30, 40, 58, 2), .. Falling(50, 70, 100, 0)]);

        Assert.Equal([new Span(20, 30), new Span(40, 50)], graph.Hp.Transitions);
        Assert.Equal([new Span(0, 30), new Span(30, 50), new Span(50, 70)], graph.Phases);
        Assert.Equal((200d, 100d), (graph.Hp.Full(true), graph.Hp.Full(false)));
        Assert.Equal([100d, 100, 0], Enumerable.Range(0, 3).Select(i => graph.Hp.Added(i, joined: true)));
        Assert.Equal((200d, 100d), (graph.Hp.Full(true, new HashSet<int> { 0 }), graph.Hp.Full(true, new HashSet<int> { 0, 1 })));
        Assert.Equal((42, true), graph.Hp.Lost(new Span(0, 30)));
        Assert.Equal((1, 58d), graph.At(30).BossHp);
        Assert.Empty(graph.NoDamage); // only in the transition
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

        Assert.Equal([new(BurstKind.Burst, new Span(9, 39)), new BurstWindow(BurstKind.MiniBurst, new Span(70, 88))], graph.Bursts);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_burst_whose_icon_is_read_late_is_no_mini_burst(bool byIcons)
    {
        // As read in a real fight. The first burst's icon came 21 s late and was seen too long; the last one's came 20 s late.
        var graph = Graph(172, null, null, [Use(10.385, Burst), .. Buff(BurstCooldowns.MiniBurstBuff, 11.485, 28.703), .. Buff(BurstCooldowns.BurstBuff, 31.142, 65.489),
            Use(64.145, Mini), .. Buff(BurstCooldowns.MiniBurstBuff, 64.309, 80.228),
            Use(121.093, Burst), .. Buff(BurstCooldowns.MiniBurstBuff, 123.094, 140.191), .. Buff(BurstCooldowns.BurstBuff, 141.541, 158.019)]);

        if (byIcons)
        {
            BurstRule Icon(string buff, double seconds) => new() { Start = $"buff:{buff}-character-1", EndsWith = $"buff:{buff}-character-1", Seconds = seconds };
            graph.Define(new BurstRules { Burst = Icon(BurstCooldowns.BurstBuff, 35), MiniBurst = Icon(BurstCooldowns.MiniBurstBuff, 0) });
        }

        Assert.Equal([BurstKind.Burst, BurstKind.MiniBurst, BurstKind.Burst], graph.Bursts.Select(b => b.Kind));
        Assert.Equal([10.385, 64.145, 121.093], graph.Bursts.Select(b => b.Time.From));
        // The first icon was still up at the mini burst, so it was misread and the default counts.
        Assert.Equal([byIcons ? 45.385 : 50.385, 80.228, 158.019], graph.Bursts.Select(b => Math.Round(b.Time.To, 3)));
    }

    [Theory]
    [InlineData(13, 14)]
    [InlineData(13, 33)]
    [InlineData(35, 36)]
    public void A_mini_burst_pressed_too_early_does_not_take_the_bursts_icon(double burst, double icon)
    {
        var graph = Graph(130, null, null, [Use(10, Mini), .. Buff(BurstCooldowns.MiniBurstBuff, 10.5, 28), Use(burst, Burst), .. Buff(BurstCooldowns.BurstBuff, icon, burst + 32)]);

        // One that runs into the burst isn't told apart: the burst counts from its own use.
        var expected = new BurstWindow(BurstKind.Burst, new Span(burst, burst + 32));
        Assert.Equal(burst < 30 ? [expected] : [new BurstWindow(BurstKind.MiniBurst, new Span(10, 28)), expected], graph.Bursts);
    }

    [Fact]
    public void A_burst_read_as_a_mini_burst_is_told_by_its_late_icon()
    {
        var graph = Graph(130, null, null, [Use(109.8, Mini), .. Buff(BurstCooldowns.MiniBurstBuff, 110.7, 125.2), .. Buff(BurstCooldowns.BurstBuff, 115, 129)]);

        Assert.Equal(new BurstWindow(BurstKind.Burst, new Span(109.8, 129)), Assert.Single(graph.Bursts));
    }

    [Fact]
    public void The_mini_bursts_buff_alone_does_not_tell_where_the_bursts_was_never_read()
    {
        Assert.Equal(BurstKind.Unknown, Assert.Single(Graph(60, null, null, [Use(3, Burst), Use(3, Mini), .. Buff(BurstCooldowns.MiniBurstBuff, 4, 20)]).Bursts).Kind);
    }

    private static BurstRules Rules(string? burst = null, double seconds = 0, bool whileUp = false, string? mini = null) =>
        new() { Burst = new() { Start = burst, Seconds = seconds, WhileUp = whileUp }, MiniBurst = new() { Start = mini } };

    [Fact]
    public void The_player_chooses_how_long_a_burst_lasts()
    {
        var graph = Graph(200, Steady(0, 200, 10), null, Use(5, Burst), Use(65, Mini));

        Assert.True(graph.Define(Rules(seconds: 40)));
        Assert.False(graph.Define(Rules(seconds: 40)));

        Assert.Equal([new Span(5, 45), new Span(65, 85)], graph.Bursts.Select(b => b.Time));
        Assert.Equal(new Amount(400, Certainty.Exact), graph.Rows[0].Damage);
        Assert.True(graph.IsWhole(BurstKind.Burst, new Span(5, 45)));
        Assert.False(graph.IsWhole(BurstKind.Burst, new Span(5, 35)));
        graph.Define(Rules(seconds: double.NaN)); // a spoiled settings file
        Assert.Equal(new Span(5, 35), graph.Bursts[0].Time);
    }

    [Fact]
    public void A_burst_can_start_with_a_skill_and_then_its_button_does_not_count()
    {
        // The skill is used again during the burst; the mini burst keeps its button.
        var graph = Graph(200, null, null, Use(5, "a"), Use(20, "a"), Use(35, "a"), Use(80, Burst), Use(150, Mini));

        graph.Define(Rules("skill:a"));

        Assert.Equal([new(BurstKind.Burst, new Span(5, 35)), new(BurstKind.Burst, new Span(35, 65)), new BurstWindow(BurstKind.MiniBurst, new Span(150, 170))], graph.Bursts);
        Assert.Equal(["a"], graph.SkillIds); // it stays in its row
        graph.Define(Rules("skill:never used"));
        Assert.Equal([BurstKind.MiniBurst], graph.Bursts.Select(b => b.Kind));
    }

    [Fact]
    public void A_burst_can_last_as_long_as_a_buff()
    {
        var graph = Graph(200, null, null, [new(12, FightMarkTypes.BuffDisappeared, "b"), new(50, FightMarkTypes.BuffAppeared, "b"), new(68, FightMarkTypes.BuffDisappeared, "b"),
            new(190, FightMarkTypes.BuffAppeared, "b"), Use(60, "a")]);

        graph.Define(Rules("buff:b", whileUp: true, mini: "skill:a"));
        Assert.Equal([new Span(0, 12), new Span(50, 68), new Span(190, 200)], graph.Bursts.Select(b => b.Time)); // the mini burst is during one
        Assert.Equal([false, true, false], graph.Bursts.Select(b => graph.IsWhole(b.Kind, b.Time))); // the first and last go on outside of the fight

        graph.Define(Rules("buff:b", seconds: 15));
        Assert.Equal([new Span(0, 12), new Span(50, 65), new Span(190, 200)], graph.Bursts.Select(b => b.Time));
    }

    private static FightMark[] Icon(string id, double from, double to) => [new(from, FightMarkTypes.BuffAppeared, id), new(to, FightMarkTypes.BuffDisappeared, id)];

    [Fact]
    public void A_burst_can_end_when_an_icon_disappears()
    {
        // Up from before the first burst's start; coming up during the second; not seen in the third; still up at the end.
        var graph = Graph(400, null, null, [Use(10, Burst), .. Icon("b", 8, 33), Use(100, Burst), .. Icon("b", 104, 145), Use(200, Burst), Use(300, Mini), new(390, FightMarkTypes.BuffAppeared, "b"), Use(388, Burst)]);

        graph.Define(new BurstRules { Burst = new() { EndsWith = "buff:b", Seconds = 50 } });

        Assert.Equal([new Span(10, 33), new Span(100, 145), new Span(200, 250), new Span(300, 330), new Span(388, 400)], graph.Bursts.Select(b => b.Time));
        Assert.Equal([true, true, true, true, false], graph.Bursts.Select(b => graph.IsWhole(b.Kind, b.Time)));
    }

    [Fact]
    public void By_default_a_burst_ends_as_its_own_icon_goes_or_after_40_or_30_s_where_that_was_not_seen()
    {
        var graph = Graph(500, null, null, [Use(10, Burst), .. Buff(BurstCooldowns.BurstBuff, 11, 44), Use(100, Burst), .. Buff(BurstCooldowns.BurstBuff, 101, 170),
            Use(200, Mini), .. Buff(BurstCooldowns.MiniBurstBuff, 200, 216), Use(300, Mini), .. Buff(BurstCooldowns.MiniBurstBuff, 300, 360), Use(400, Burst), Use(450, Mini), new(451, FightMarkTypes.BuffAppeared, BurstCooldowns.MiniBurstBuff + "-character-1")]);

        Assert.Equal([new Span(10, 44), new Span(100, 170), new Span(200, 216), new Span(300, 360), new Span(400, 440), new Span(450, 500)], graph.Bursts.Select(b => b.Time));
        // Guessed, and still up as the fight ended.
        Assert.Equal([new Span(400, 440), new Span(450, 500)], graph.UnseenEnds.OrderBy(t => t.From));
        Assert.False(graph.Define(BurstRules.Usual));
        // With no icon of theirs, the button for a set time comes to the same times, and their ends are not in doubt.
        var plain = Graph(200, null, null, Use(10, Burst), Use(100, Mini));
        var before = plain.Bursts.ToList();
        plain.Define(BurstRules.UsualWith(burstIcon: false, miniIcon: false));
        Assert.Equal(before, plain.Bursts);
        Assert.Empty(plain.UnseenEnds);
    }

    [Fact]
    public void A_burst_that_lasts_a_set_time_has_a_known_end_unless_the_fight_ended_first()
    {
        var graph = Graph(200, null, null, Use(10, Burst), Use(100, Mini), Use(190, Burst));

        graph.Define(new BurstRules { Burst = new() { Seconds = 20 }, MiniBurst = new() { Seconds = 15 } });

        Assert.Equal([new Span(190, 200)], graph.UnseenEnds);
    }

    [Fact]
    public void A_burst_that_goes_by_its_button_gets_no_window_from_its_icon()
    {
        var fight = new SavedFight
        {
            Kind = FightKind.Boss, StartedUtc = default, Seconds = 200,
            Marks =
            [
                new(20, FightMarkTypes.BuffAppeared, BurstCooldowns.MiniBurstBuff), new(25, FightMarkTypes.BuffDisappeared, BurstCooldowns.MiniBurstBuff),
                new(90, FightMarkTypes.SkillUsed, BurstCooldowns.MiniBurstId),
            ],
        };

        var graph = new FightGraph(fight, BurstRules.ByButton(30, 15));

        var window = Assert.Single(graph.Bursts);
        Assert.Equal((BurstKind.MiniBurst, 90.0, 105.0), (window.Kind, window.Time.From, window.Time.To));
    }

    [Fact]
    public void A_mini_burst_icon_that_seems_up_for_minutes_does_not_swallow_the_mini_bursts()
    {
        var graph = Graph(320, null, null, [.. Buff(BurstCooldowns.MiniBurstBuff, 13, 313), Use(29, Burst), .. Buff(BurstCooldowns.BurstBuff, 29, 50),
            Use(92, Mini), Use(164, Burst), .. Buff(BurstCooldowns.BurstBuff, 164, 185), Use(221, Mini)]);

        Assert.Equal([29, 92, 164, 221], graph.Bursts.Select(b => b.Time.From));
        Assert.All(graph.Bursts, b => Assert.InRange(b.Time.Seconds, 1, 40));
    }

    [Fact]
    public void An_icon_left_from_before_does_not_end_a_burst_and_the_next_burst_does()
    {
        var graph = Graph(200, null, null, [Use(10, "a"), .. Icon("b", 2, 10.4), .. Icon("b", 11, 60), Use(100, "a"), .. Icon("b", 101, 150), Use(130, Burst)]);

        graph.Define(new BurstRules { MiniBurst = new() { Start = "skill:a", EndsWith = "buff:b", Seconds = 60 } });
        Assert.Equal([new BurstWindow(BurstKind.MiniBurst, new Span(10, 60)), new BurstWindow(BurstKind.Burst, new Span(130, 170))], graph.Bursts); // the second overlaps a burst

        graph.Define(new BurstRules { Burst = new() { Start = "skill:a", EndsWith = "bind" } }); // no bind in this fight
        Assert.Equal([new Span(10, 50), new Span(100, 140)], graph.Bursts.Select(b => b.Time));
    }

    [Fact]
    public void A_buff_that_was_covered_for_a_while_was_up_all_the_time()
    {
        var graph = Graph(400, null, null, [
            Use(10, Burst), .. Buff(BurstCooldowns.BurstBuff, 11, 18), .. Buff(BurstCooldowns.BurstBuff, 32, 43), // a boss's text over the buff bar
            Use(100, Mini), .. Buff(BurstCooldowns.MiniBurstBuff, 101, 104), .. Buff(BurstCooldowns.MiniBurstBuff, 109, 118),
            .. Icon("b", 20, 25), .. Icon("b", 30, 45), .. Icon("b", 60, 70), // back soon; back too late
            Use(200, "s"), .. Icon("s", 200, 210), Use(214, "s"), .. Icon("s", 213.5, 224)]); // used again

        Assert.Equal([new Span(10, 43), new Span(100, 118)], graph.Bursts.Select(b => b.Time));
        Assert.Equal([new Span(20, 45), new Span(60, 70)], graph.Bars.Single(b => b.Id == "b").Bars);
        Assert.Equal([new Span(200, 210), new Span(213.5, 224)], graph.Bars.Single(b => b.Id == "s").Bars);
    }

    [Fact]
    public void The_damage_since_a_burst_started_is_told()
    {
        var graph = Graph(200, Steady(0, 100, 10), null, Use(20, Burst), Use(90, Burst), Use(150, Burst));

        string At(int burst, double seconds) => GraphText.Since(graph.Bursts[burst], seconds, graph.Total);
        Assert.Equal(["Damage since it started: 0", "Damage since it started: 125", "Damage since it started: at least 100", "Damage since it started: not read"],
            [At(0, 20), At(0, 32.5), At(1, 110), At(2, 160)]);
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
    public void A_fight_whose_end_was_not_read_still_shares_out_what_was_read()
    {
        var graph = Graph(100, [.. Steady(0, 50, 10)], null, Use(10, Burst));

        Assert.Equal(Certainty.AtLeast, graph.Rows[^1].Damage!.Value.Certainty);
        Assert.Equal(new Amount(300d / 500, Certainty.Exact), graph.Rows[0].Share);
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
        Assert.Equal(new Amount(1, Certainty.Exact), Graph(20, Steady(0, 15, 10)).Rows[^1].Share);
    }

    // Scales

    [Fact]
    public void The_totals_scale_makes_damage_and_flipped_hp_meet_at_the_end()
    {
        Assert.Equal(1000, Graph(100, Steady(0, 100, 10), Falling(0, 100, 100, 0)).TotalScale(), 6);
        Assert.Equal(2000, Graph(100, Steady(0, 100, 10), Falling(0, 100, 100, 50)).TotalScale(), 6); // half the boss
        Assert.Equal(1000, Graph(100, Steady(0, 100, 10), Falling(0, 100, 100, 99)).TotalScale(), 6);
        var phases = Graph(21, Steady(0, 21, 10), [.. Falling(0, 10, 100, 0), .. Falling(11, 21, 100, 50)]);
        Assert.Equal(280, Math.Round(phases.TotalScale()));
        phases.Count(phases.Dps, joined: false);
        Assert.Equal(110, phases.TotalScale()); // the most in one phase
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

    [Theory]
    [InlineData(5, "Burst: 0:00 of 0:30")]
    [InlineData(17.9, "Burst: 0:12 of 0:30")]
    [InlineData(35, "Burst: 0:30 of 0:30")]
    public void A_moment_tells_how_far_into_the_burst_it_is(double at, string expected) =>
        Assert.Equal(expected, GraphText.Into(new BurstWindow(BurstKind.Burst, new Span(5, 35)), at));

    [Fact]
    public void Another_characters_burst_icon_makes_no_burst_and_bursts_are_numbered_by_kind()
    {
        var fight = Graph(200, null, null, [Use(10, Mini), .. Buff(BurstCooldowns.MiniBurstBuff, 10.5, 28), Use(60, Burst),
            .. Buff(BurstCooldowns.MiniBurstBuff, 113, 116.5).Select(m => m with { Id = BurstCooldowns.MiniBurstBuff + "-character-3" }), Use(120, Mini), .. Buff(BurstCooldowns.MiniBurstBuff, 120.3, 139), Use(170, Burst)]).Fight;

        var own = new FightGraph(fight with { Character = "character-1" });
        Assert.Equal([10, 60, 120, 170], own.Bursts.Select(b => b.Time.From));
        Assert.Equal([1, 1, 2, 2], own.BurstNumbers);
        // No icon of its own was seen: the fight may have been given to another character since.
        Assert.Equal(5, new FightGraph(fight with { Character = "character-2" }).Bursts.Count);
    }

    [Theory]
    [InlineData(Burst, 2.1)]
    [InlineData(Mini, 2.3)]
    public void A_burst_pressed_again_at_once_is_one_burst_from_the_later_press(string first, double apart)
    {
        var graph = Graph(200, null, null, [Use(20, Burst), Use(80, Mini), Use(140, first), Use(140 + apart, Burst)]);

        Assert.Equal([BurstKind.Burst, BurstKind.MiniBurst, BurstKind.Burst], graph.Bursts.Select(b => b.Kind));
        Assert.Equal(140 + apart, graph.Bursts[2].Time.From, 3);
        Assert.Equal([1, 1, 2], graph.BurstNumbers);
    }

    [Fact]
    public void A_burst_used_again_later_is_another_burst() =>
        Assert.Equal([20, 32], Graph(100, null, null, [Use(20, Burst), Use(32, Burst)]).Bursts.Select(b => b.Time.From));

    [Fact]
    public void A_burst_label_loses_the_decimals_first_then_the_share_and_keeps_its_number()
    {
        Assert.Equal(
            ["B2 214.8T, 19% total", "B2 214.8T, 19% total", "B2 215T, 19% total", "B2 215T", "B2"],
            GraphText.BurstLabels(BurstKind.Burst, 2, new Amount(214.8e12, Certainty.Exact), new Amount(0.19, Certainty.Exact)));
        Assert.Equal("M1 ≥50.9T, 5% total", GraphText.BurstLabels(BurstKind.MiniBurst, 1, new Amount(50.9e12, Certainty.AtLeast), new Amount(0.05, Certainty.AtLeast))[1]);
        Assert.Equal(["M3"], GraphText.BurstLabels(BurstKind.MiniBurst, 3, null, null));
        var withHp = GraphText.BurstLabels(BurstKind.MiniBurst, 1, new Amount(9.7e12, Certainty.Exact), new Amount(0.05, Certainty.Exact), hpLost: new Amount(8, Certainty.Exact));
        Assert.StartsWith("M1 9.7T, 5% total, ", withHp[0]);
        Assert.EndsWith("% HP", withHp[0]);
        var withOrigin = GraphText.BurstLabels(BurstKind.Burst, 1, new Amount(214.8e12, Certainty.Exact), new Amount(0.19, Certainty.Exact), origin: true);
        Assert.All(withOrigin.SkipLast(1), l => Assert.StartsWith("B1 (O)", l));
        Assert.Equal("B1", withOrigin[^1]);
    }

    [Fact]
    public void Buffs_that_share_a_line_get_different_colours_unless_the_player_picked_one()
    {
        var options = new GraphOptions { Colors = { ["buff:c"] = "#112233" } };
        var colors = new GraphColors(options, dark: true);
        var usual = colors.Hex("buff:a");
        Assert.Equal(usual, colors.Hex("buff:b"));

        options.FindSharedLines([new() { Items = ["bind", "buff:a", "buff:b", "buff:c"] }, new() { Items = ["buff:d", "buff:e"], Stacked = true }]);

        Assert.Equal(4, new[] { "bind", "buff:a", "buff:b", "buff:c" }.Select(colors.Hex).Distinct().Count());
        Assert.Equal(("#112233", usual, usual), (colors.Hex("buff:c"), colors.Hex("buff:d"), colors.Hex("buff:e")));
        options.FindSharedLines([]);
        Assert.Equal(usual, colors.Hex("buff:b"));
    }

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

        Assert.True(options.GiveColors(["a", "b"], "me", _ => null));
        Assert.True(options.GiveColors(["c", "b"], "me", _ => null));
        Assert.False(options.GiveColors(["a", "c"], "me", _ => null));
        Assert.Equal([SkillShades.Fixed[0], SkillShades.Fixed[1], SkillShades.Fixed[4]], new[] { "a", "b", "c" }.Select(id => new GraphColors(options, dark: true, "me").Hex(GraphKeys.Skill(id))));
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
