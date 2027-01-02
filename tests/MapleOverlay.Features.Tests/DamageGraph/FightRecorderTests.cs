using MapleOverlay.Core.Events;
using MapleOverlay.Features.DamageGraph;
using MapleOverlay.TestSupport;

namespace MapleOverlay.Features.Tests.DamageGraph;

/// <summary>Which events become which fights. Times are in seconds, damage in plain points.</summary>
public class FightRecorderTests
{
    private readonly FakeClock _clock = new();
    private readonly List<SavedFight> _saved = [];
    private readonly FightRecorder _recorder;

    public FightRecorderTests() => _recorder = new FightRecorder(_clock, _saved.Add);

    private static TimeSpan S(double seconds) => TimeSpan.FromSeconds(seconds);

    private void Ba(double at, long total, double duration) => _recorder.On(new BattleAnalysisRead(total, S(duration), S(at)));

    private void Hp(double at, double percent) => _recorder.On(new BossHpRead(percent, S(at)));

    private void HpCovered(double at) => _recorder.On(new BossHpUnreadable(S(at)));

    private void BossStarts(double at) => _recorder.On(new BossFightStarted(S(at)));

    private void BossEnds(double at) => _recorder.On(new BossFightEnded(S(at)));

    /// <summary>A reading every second from <paramref name="from"/> to <paramref name="to"/>, 100 damage a second.</summary>
    private void Runs(int from, int to, long totalAtFrom = 0, int durationAtFrom = 0)
    {
        for (var t = from; t <= to; t++)
        {
            Ba(t, totalAtFrom + (100L * (t - from)), durationAtFrom + t - from);
        }
    }

    private static IEnumerable<(double, long)> Damage(SavedFight fight) => fight.Damage.Select(d => (d.Seconds, d.Damage));

    [Theory]
    [InlineData(true)] // the bar comes during the log
    [InlineData(false)] // it was up already
    public void A_log_by_hand_of_a_boss_whose_hp_is_covered_is_a_boss_fight(bool barComesLater)
    {
        if (!barComesLater)
        {
            BossStarts(0);
            _recorder.StopByHand(S(0.5));
        }
        _recorder.StartByHand(S(1));
        if (barComesLater)
        {
            BossStarts(2);
        }
        else
        {
            HpCovered(2);
        }
        Runs(3, 30);
        _recorder.StopByHand(S(30));

        var fight = Assert.Single(_saved);
        Assert.Equal(FightKind.Boss, fight.Kind);
        Assert.Empty(fight.BossHp);
    }

    [Fact]
    public void A_log_by_hand_after_the_boss_went_is_no_boss_fight()
    {
        BossStarts(0);
        HpCovered(1);
        _recorder.StopByHand(S(2));
        _recorder.StartByHand(S(5)); // the app still counts the boss as there
        Runs(6, 30);
        BossEnds(15);
        _recorder.StopByHand(S(30));

        Assert.Equal(FightKind.Run, Assert.Single(_saved).Kind);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void A_run_is_a_boss_fight_if_a_covered_boss_was_there_whose_start_was_missed(bool boss)
    {
        Runs(0, 20);
        if (boss)
        {
            HpCovered(20.5);
        }
        Runs(21, 40, totalAtFrom: 2100, durationAtFrom: 21);
        _recorder.Advance(S(60));

        var fight = Assert.Single(_saved);
        Assert.Equal((boss ? FightKind.Boss : FightKind.Run, false), (fight.Kind, fight.Temporary));
        Assert.Equal(40, fight.Seconds);
    }

    [Fact]
    public void A_logged_boss_fight_waits_while_nothing_goes_on_with_the_bar_in_view()
    {
        var recorder = new FightRecorder(_clock, _saved.Add, endAfter: () => S(10));
        void Ticks(int from, int to)
        {
            for (var t = from; t <= to; t++)
            {
                recorder.Advance(S(t));
            }
        }
        recorder.On(new BossFightStarted(S(10)));
        recorder.On(new BossHpRead(100, S(11)));
        recorder.On(new BattleAnalysisRead(500, S(5), S(12)));
        recorder.QuickslotsUnseen();
        Ticks(13, 30); // out of view: not counted
        recorder.On(new BossFightEnded(S(30)));
        recorder.QuickslotsSeen();
        Ticks(31, 35);
        recorder.On(new BattleAnalysisRead(600, S(6), S(36))); // it moved: starts over
        Ticks(37, 45); // the panel is missing
        Assert.Empty(_saved);
        Ticks(46, 48);

        Assert.Single(_saved);
    }

    [Fact]
    public void A_boss_fight_runs_from_its_start_to_its_last_hp_reading()
    {
        _clock.AdvanceSeconds(200);
        BossStarts(100);
        Hp(100.5, 100);
        Hp(130, 50.5);
        Hp(160, 0.1);
        BossEnds(175);

        var fight = Assert.Single(_saved);
        Assert.Equal(FightKind.Boss, fight.Kind);
        Assert.Equal(60, fight.Seconds);
        Assert.Equal([new HpReading(0.5, 100), new HpReading(30, 50.5), new HpReading(60, 0.1)], fight.BossHp);
        Assert.Empty(fight.Damage);
        Assert.Equal(new DateTimeOffset(2026, 1, 1, 0, 1, 40, TimeSpan.Zero), fight.StartedUtc); // 100 s after the clock's start
    }

    [Fact]
    public void Damage_counts_from_the_last_total_before_the_fight_and_stops_with_it()
    {
        Ba(9, 5000, 0);
        BossStarts(10);
        Ba(10.5, 5300, 1);
        Hp(11, 99.9);
        Ba(12, 6000, 2);
        Hp(13, 99);
        Ba(20, 6000, 10); // after the boss's last reading
        BossEnds(28);

        Assert.Equal([(0.5, 300), (2, 1000)], Damage(Assert.Single(_saved)));
    }

    [Theory]
    [InlineData(null, 500)] // what an analysis started 5 s before did belongs to the fight
    [InlineData(100.0, 0)] // unless only what is after this moment counts
    public void Nothing_from_before_the_limit_counts(double? limit, long before)
    {
        foreach (var boss in new[] { true, false })
        {
            _saved.Clear();
            var recorder = new FightRecorder(_clock, _saved.Add, notBefore: limit is { } from ? S(from) : null);
            if (boss)
            {
                recorder.On(new BossFightStarted(S(100.5)));
            }
            for (var t = 0; t <= 20; t++)
            {
                recorder.On(new BattleAnalysisRead(500 + (100 * t), S(5 + t), S(101 + t)));
            }
            recorder.Stop();

            var fight = Assert.Single(_saved);
            Assert.Equal(boss ? FightKind.Boss : FightKind.Run, fight.Kind);
            Assert.Equal(before, fight.Damage[0].Damage);
            Assert.Equal(before + 2000, fight.Damage[^1].Damage);
            Assert.Equal(boss ? 20.5 : limit is null ? 25 : 20, fight.Seconds);
        }
    }

    [Fact]
    public void With_no_total_before_the_fight_damage_counts_from_its_first_reading()
    {
        BossStarts(10);
        Ba(11, 5000, 60);
        Ba(12, 5400, 61);
        Hp(13, 99);
        BossEnds(28);

        Assert.Equal([(1, 0), (2, 400)], Damage(Assert.Single(_saved)));
    }

    [Fact]
    public void A_boss_fight_whose_hp_cannot_be_read_ends_at_the_last_damage()
    {
        Ba(9, 0, 0);
        BossStarts(10);
        Ba(11, 100, 1);
        Ba(40, 900, 30);
        Ba(50, 900, 40); // nothing new
        BossEnds(65);

        var fight = Assert.Single(_saved);
        Assert.Equal(30, fight.Seconds);
        Assert.Equal([(1, 100), (30, 900)], Damage(fight));
    }

    [Fact]
    public void A_boss_fight_with_nothing_read_is_not_saved()
    {
        BossStarts(10);
        _recorder.On(new SkillUsed("skill-notifier-1", S(12)));
        BossEnds(60);

        Assert.Empty(_saved);
    }

    [Fact]
    public void A_lower_total_is_refused_unless_the_duration_went_back()
    {
        Ba(9, 1000, 5);
        BossStarts(10);
        Ba(11, 1500, 7);
        Ba(12, 200, 8); // wrong: the total can't fall while the duration goes on
        Ba(12.5, 200, 7); // nor with the duration standing still
        Ba(13, 1700, 9);
        Hp(14, 90);
        BossEnds(30);

        Assert.Equal([(1, 500), (3, 700)], Damage(Assert.Single(_saved)));
    }

    [Fact]
    public void A_reset_during_a_fight_adds_the_new_run_to_what_was_there()
    {
        Ba(9, 1000, 5);
        BossStarts(10);
        Ba(11, 1500, 7);
        Ba(12, 0, 0);
        Ba(13, 300, 1);
        Ba(14, 0, 0); // and again
        Ba(15, 50, 1);
        Hp(16, 90);
        BossEnds(30);

        Assert.Equal([(1, 500), (2, 500), (3, 800), (4, 800), (5, 850)], Damage(Assert.Single(_saved)));
    }

    [Fact]
    public void The_last_hits_shown_just_after_the_bar_went_belong_to_the_fight()
    {
        Ba(9, 0, 0);
        BossStarts(10);
        Ba(20, 4000, 10);
        Hp(20.5, 1.8);
        Ba(21, 4700, 11);
        Ba(24, 4800, 14); // too late: something else was hit
        BossEnds(26);

        var fight = Assert.Single(_saved);
        Assert.Equal(11, fight.Seconds);
        Assert.Equal([(10, 4000), (11, 4700)], Damage(fight));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void An_analysis_started_before_the_first_hit_begins_the_boss_fight(bool bosses)
    {
        var started = new List<FightKind>();
        var recorder = new FightRecorder(_clock, _saved.Add, started: started.Add, recordsBosses: () => bosses);
        void Read(double at, long total, double duration) => recorder.On(new BattleAnalysisRead(total, S(duration), S(at)));
        Read(9, 0, 0);
        for (var t = 10; t <= 30; t++)
        {
            Read(t, 0, t - 9);
        }
        Assert.Equal([FightKind.Run], started); // at 10, long before the first hit
        Read(31, 500, 22);
        recorder.On(new BossHpRead(100, S(31.2))); // read before the bar counts as there
        recorder.On(new BossFightStarted(S(31.5)));
        Read(50, 9000, 41);
        recorder.On(new BossHpRead(5, S(51)));
        recorder.On(new BossFightEnded(S(66)));

        Assert.Equal([FightKind.Run], started); // and not told twice
        var fight = Assert.Single(_saved);
        Assert.Equal((FightKind.Boss, 42d, bosses), (fight.Kind, fight.Seconds, fight.Temporary));
        Assert.Equal((0, 0), Damage(fight).First());
        Assert.Equal((41, 9000), Damage(fight).Last());
        Assert.Equal(2, fight.BossHp.Count);
    }

    [Fact]
    public void An_analysis_found_seconds_after_it_was_started_is_recorded_from_its_start()
    {
        _recorder.On(new SkillUsed("a", S(7)));
        Ba(10, 700, 5);
        Ba(10.7, 700, 5);
        Runs(11, 40, 800, 6);
        _recorder.Stop();

        var run = Assert.Single(_saved);
        Assert.Equal((5, 700), Damage(run).First(), (a, b) => Math.Abs(a.Item1 - b.Item1) <= 1 && a.Item2 == b.Item2);
        Assert.Equal(3700, run.Damage[^1].Damage);
        Assert.Single(run.Marks);
    }

    [Fact]
    public void A_boss_noticed_late_keeps_the_damage_done_before_its_bar_was_seen()
    {
        Runs(0, 30);
        BossStarts(30);
        Ba(31, 3100, 31);
        Hp(31.5, 49);
        Ba(32, 3300, 32);
        Hp(33, 40);
        BossEnds(48);

        var fight = Assert.Single(_saved);
        Assert.Equal(FightKind.Boss, fight.Kind);
        Assert.Equal(33, fight.Seconds);
        Assert.Equal((0, 0), Damage(fight).First());
        Assert.Equal((32, 3300), Damage(fight).Last());
        Assert.Equal([new HpReading(31.5, 49), new HpReading(33, 40)], fight.BossHp);
    }

    [Fact]
    public void An_analysis_started_again_in_a_fight_counts_from_zero_though_it_was_first_seen_later()
    {
        Ba(9, 1000, 5);
        BossStarts(10);
        Ba(40, 9000, 36);
        Ba(65, 700, 5); // started at 60, after the boss's change of phase
        Ba(66, 900, 6);
        Hp(70, 50);
        BossEnds(85);

        Assert.Equal([(30, 8000), (55, 8700), (56, 8900)], Damage(Assert.Single(_saved)));
    }

    [Fact]
    public void An_analysis_started_again_is_seen_as_such_once_it_is_longer_than_the_old_one()
    {
        Ba(9, 0, 0);
        BossStarts(10);
        Ba(19, 5000, 10);
        Ba(60, 3000, 20); // started at 40, hidden until now
        Ba(61, 3100, 21);
        Hp(70, 50);
        BossEnds(85);

        Assert.Equal([(9, 5000), (50, 8000), (51, 8100)], Damage(Assert.Single(_saved)));
    }

    [Fact]
    public void An_analysis_first_seen_in_a_fight_counts_from_zero_if_it_was_started_for_it()
    {
        BossStarts(100);
        Ba(105, 700, 12); // started 7 s before the fight
        Hp(110, 90);
        BossEnds(125);

        Assert.Equal([(5, 700)], Damage(Assert.Single(_saved)));
    }

    [Fact]
    public void The_next_phase_as_a_fight_of_its_own_counts_only_the_analysis_started_for_it()
    {
        Ba(9, 0, 0);
        BossStarts(10);
        Ba(40, 9000, 30);
        Hp(41, 0.1);
        BossEnds(56);
        BossStarts(60);
        Ba(63, 400, 6); // started at 57, first read now: the old total is still the last one known
        Hp(64, 99);
        BossEnds(80);

        Assert.Equal(2, _saved.Count);
        Assert.Equal([(3, 400)], Damage(_saved[1]));
    }

    [Fact]
    public void A_lower_total_from_the_same_analysis_is_refused_after_a_gap_too()
    {
        Ba(9, 0, 0);
        BossStarts(10);
        Ba(19, 5000, 10);
        Ba(60, 700, 51); // first digits covered
        Ba(61, 9000, 52);
        Hp(70, 50);
        BossEnds(85);

        Assert.Equal([(9, 5000), (51, 9000)], Damage(Assert.Single(_saved)));
    }

    [Fact]
    public void A_gap_stays_a_gap_and_a_time_with_no_damage_does_not()
    {
        Ba(9, 0, 0);
        BossStarts(10);
        Ba(10, 100, 1);
        Ba(11, 100, 2); // read, no damage
        // hidden for 30 s (a cutscene)
        Ba(41, 900, 32);
        Hp(42, 50);
        BossEnds(60);

        Assert.Equal([(0, 100), (1, 100), (31, 900)], Damage(Assert.Single(_saved)));
    }

    [Fact]
    public void A_boss_fight_with_no_reading_for_five_minutes_is_closed_at_its_last_one()
    {
        BossStarts(10);
        Hp(11, 99);
        Ba(20, 0, 5);
        _recorder.Advance(S(319));
        Assert.Empty(_saved);

        _recorder.Advance(S(320));

        Assert.Equal(10, Assert.Single(_saved).Seconds);
        BossEnds(700); // the end comes when the game is back
        Assert.Single(_saved);
        BossStarts(800);
        Hp(805, 100);
        BossEnds(820);
        Assert.Equal(2, _saved.Count);
    }

    [Fact]
    public void Closing_does_not_need_the_timer_when_events_come_again()
    {
        BossStarts(10);
        Hp(30, 99);
        Hp(1000, 40);

        Assert.Equal(20, Assert.Single(_saved).Seconds);
    }

    [Fact]
    public void A_dummy_run_starts_and_ends_with_the_duration()
    {
        Ba(5, 0, 0);
        Ba(6, 0, 0);
        Runs(7, 27);
        for (var t = 28; t <= 45; t++)
        {
            Ba(t, 2000, 20); // stopped
        }

        var run = Assert.Single(_saved);
        Assert.Equal(FightKind.Run, run.Kind);
        Assert.Equal(20, run.Seconds);
        Assert.Equal((0, 0), Damage(run).First());
        Assert.Equal((20, 2000), Damage(run).Last());
        Assert.Equal(21, run.Damage.Count);
        Assert.Empty(run.BossHp);
    }

    [Fact]
    public void A_dummy_run_ends_when_nothing_is_read_any_more()
    {
        Runs(0, 20);
        _recorder.Advance(S(34.9));
        Assert.Empty(_saved);

        _recorder.Advance(S(35));

        Assert.Equal(20, Assert.Single(_saved).Seconds);
    }

    [Fact]
    public void A_dummy_run_ends_when_the_analysis_is_reset_and_the_next_one_is_its_own()
    {
        Runs(0, 20);
        Runs(21, 36);
        _recorder.Stop();

        Assert.Equal([20, 15], _saved.Select(r => r.Seconds));
        Assert.Equal([2000, 1500], _saved.Select(r => r.Damage[^1].Damage));
    }

    [Theory]
    [InlineData(9, 0)]
    [InlineData(10, 1)]
    public void A_run_under_ten_seconds_is_not_saved(int seconds, int saved)
    {
        Runs(0, seconds);
        _recorder.Advance(S(60));

        Assert.Equal(saved, _saved.Count);
    }

    [Fact]
    public void A_run_without_any_damage_is_not_saved()
    {
        for (var t = 0; t <= 60; t++)
        {
            Ba(t, 700, t);
        }
        _recorder.Stop();

        Assert.Empty(_saved);
    }

    [Fact]
    public void A_run_first_seen_after_a_silence_starts_at_the_new_reading()
    {
        Ba(0, 0, 0);
        Runs(100, 120, totalAtFrom: 5000, durationAtFrom: 60);
        _recorder.Stop();

        var run = Assert.Single(_saved);
        Assert.Equal(20, run.Seconds);
        Assert.Equal((0, 0), Damage(run).First());
        Assert.Equal((20, 2000), Damage(run).Last());
    }

    [Fact]
    public void A_boss_fight_drops_the_run_that_led_into_it_and_the_run_after_it_is_ignored()
    {
        Runs(0, 60);
        BossStarts(60.5);
        Hp(60.8, 99.9);
        Runs(61, 100, totalAtFrom: 6100, durationAtFrom: 61);
        Hp(100.5, 0.2);
        Runs(101, 130, totalAtFrom: 10100, durationAtFrom: 101);
        BossEnds(115);
        Runs(131, 180, totalAtFrom: 13100, durationAtFrom: 131);
        _recorder.Advance(S(300));

        var fight = Assert.Single(_saved);
        Assert.Equal(FightKind.Boss, fight.Kind);
        Assert.Equal(4200, fight.Damage[^1].Damage); // from 6,000 before the fight to 10,200, 2 s at most after its last HP reading

        Runs(301, 331); // reset: a run of its own again
        _recorder.Stop();
        Assert.Equal(FightKind.Run, _saved[1].Kind);
        Assert.Equal(30, _saved[1].Seconds);
    }

    [Fact]
    public void A_run_only_seen_again_after_the_boss_is_ignored_too()
    {
        Ba(5, 0, 0);
        BossStarts(10);
        Hp(20, 50); // the panel is hidden for the whole fight
        BossEnds(35);
        Runs(40, 80, totalAtFrom: 9000, durationAtFrom: 30);
        _recorder.Stop();

        Assert.Equal(FightKind.Boss, Assert.Single(_saved).Kind);
    }

    [Fact]
    public void An_analysis_that_stood_still_during_a_boss_fight_can_still_become_a_run()
    {
        Ba(5, 700, 30);
        BossStarts(10);
        Hp(12, 50);
        Ba(20, 700, 30);
        BossEnds(27);
        Ba(28, 700, 30);
        Runs(29, 49, totalAtFrom: 700, durationAtFrom: 30);
        _recorder.Stop();

        Assert.Equal([FightKind.Boss, FightKind.Run], _saved.Select(f => f.Kind));
    }

    [Fact]
    public void Switched_on_in_the_middle_of_a_boss_fight_records_no_run()
    {
        for (var t = 0; t <= 60; t++)
        {
            Hp(t, 50);
            Ba(t, 1000 * t, 100 + t);
        }
        BossEnds(75);
        Runs(76, 110, totalAtFrom: 61000, durationAtFrom: 176);
        _recorder.Stop();

        Assert.Empty(_saved);
    }

    [Fact]
    public void Marks_are_kept_for_the_time_of_the_fight()
    {
        _recorder.On(new SkillUsed("before", S(1)));
        BossStarts(10);
        _recorder.On(new SkillUsed("skill-notifier-1", S(11)));
        _recorder.On(new BuffAppeared("fatal", S(12)));
        _recorder.On(new BossBindAppeared(S(13)));
        _recorder.On(new BuffDisappeared("fatal", S(14)));
        _recorder.On(new BossBindEnded(S(15)));
        Hp(20, 10);
        _recorder.On(new SkillUsed("after", S(21)));
        BossEnds(35);

        Assert.Equal(
            [
                new FightMark(1, "skill-used", "skill-notifier-1"), new FightMark(2, "buff-appeared", "fatal"),
                new FightMark(3, "bind-appeared", null), new FightMark(4, "buff-disappeared", "fatal"), new FightMark(5, "bind-ended", null),
            ],
            Assert.Single(_saved).Marks);
    }

    [Fact]
    public void A_skill_that_opened_a_dummy_run_is_marked_though_the_run_is_recognised_later()
    {
        Ba(5, 0, 0);
        _recorder.On(new SkillUsed("skill-notifier-1", S(5.5)));
        Runs(6, 26, totalAtFrom: 100, durationAtFrom: 1);
        _recorder.Stop();

        var run = Assert.Single(_saved);
        Assert.Equal([new FightMark(0.5, "skill-used", "skill-notifier-1")], run.Marks);
    }

    [Fact]
    public void Stopping_ends_a_boss_fight_at_its_last_reading()
    {
        BossStarts(0);
        Hp(10, 80);
        Ba(12, 0, 3);
        _recorder.Stop();
        _recorder.Stop();

        Assert.Equal(12, Assert.Single(_saved).Seconds);
    }

    private const string Burst = "skill-notifier-burst";
    private const string Mini = "skill-notifier-mini-burst";

    private void Used(double at, string id) => _recorder.On(new SkillUsed(id, S(at)));

    private void Number(double at, string id, double left) => _recorder.On(new CooldownRead(id, S(left), S(at)));

    /// <summary>A boss fight from 10 s to 100 s with these events in it; returns its skill uses.</summary>
    private IEnumerable<(double, string?)> MarksOf(Action events)
    {
        BossStarts(10);
        Hp(10, 100);
        events();
        Hp(100, 1);
        BossEnds(115);
        return Assert.Single(_saved).Marks.Where(m => m.Type == FightMarkTypes.SkillUsed).Select(m => (m.Seconds, m.Id));
    }

    [Theory]
    [InlineData(110, Burst)] // after a burst its slot shows 1:50 and the mini's 54
    [InlineData(90, Burst)]
    [InlineData(54, Mini)] // after a mini burst both show 54
    [InlineData(38, Mini)] // the burst was still on its way back when the mini burst was used
    public void The_number_on_the_bursts_slot_tells_which_burst_was_used(double left, string expected) =>
        Assert.Equal([(5, expected)], MarksOf(() =>
        {
            Used(15, Burst);
            Used(15.2, Mini);
            Number(15.3, Mini, 54);
            Number(15.5, Burst, left);
            Number(16.5, Burst, left - 1);
        }));

    [Theory]
    [InlineData(Burst, 54, Mini)]
    [InlineData(Mini, 110, Burst)]
    [InlineData(Mini, 40, Mini)]
    public void One_slot_seen_going_dark_is_enough(string seen, double left, string expected) =>
        Assert.Equal([(5, expected)], MarksOf(() =>
        {
            Used(15, seen);
            Number(15.5, Burst, left);
        }));

    private void Minutes(double from, double to, int minutes)
    {
        for (var at = from; at <= to; at += 0.25)
        {
            _recorder.On(new CooldownMinutesRead(Burst, minutes, S(at)));
        }
    }

    [Theory]
    [InlineData(2.5, 110, Burst)]
    [InlineData(51, 59, Burst)] // 1:50, whose seconds show in its last minute only
    [InlineData(61, 59, Burst)]
    [InlineData(20, 34, Mini)]
    public void A_later_number_tells_too(double after, double left, string expected) =>
        Assert.Equal([(5, expected)], MarksOf(() =>
        {
            Used(15, Burst);
            Used(15.2, Mini);
            Number(15 + after, Burst, left);
        }));

    [Theory]
    [InlineData(2)]
    [InlineData(1)]
    public void Whole_minutes_that_stay_are_a_burst(int minutes) =>
        Assert.Equal([(5, Burst)], MarksOf(() =>
        {
            Used(15, Burst);
            Used(15.2, Mini);
            Number(15.3, Mini, 59);
            Minutes(15.1, 25, minutes); // the fight ends before any seconds show
        }));

    [Fact]
    public void A_mini_burst_of_a_full_minute_shows_a_1_for_a_moment() =>
        Assert.Equal([(5, Mini)], MarksOf(() =>
        {
            Used(15, Burst);
            Used(15.2, Mini);
            Minutes(15.1, 15.9, 1);
            Number(16.1, Burst, 59);
        }));

    [Theory]
    [InlineData(18, 8)]
    [InlineData(40, 30)]
    public void A_burst_pressed_again_is_told_by_whole_minutes_as_well(double again, double expected) =>
        Assert.Equal([(5, Mini), (expected, Burst)], MarksOf(() =>
        {
            Number(14, Burst, 3);
            Used(15, Mini);
            for (var at = 15.5; at < again; at++)
            {
                Number(at, Burst, 54 - Math.Floor(at - 15));
            }
            Minutes(again, again + 40, 1);
        }));

    [Fact]
    public void Minutes_first_seen_long_after_the_use_dont_tell() =>
        Assert.Equal([(5, Burst), (5.2, Mini)], MarksOf(() =>
        {
            Used(15, Burst);
            Used(15.2, Mini);
            Minutes(50, 60, 1); // perhaps of a burst pressed after a mini burst
        }));

    [Fact]
    public void With_no_number_that_fits_both_marks_stay() =>
        Assert.Equal([(5, Burst), (5.2, Mini)], MarksOf(() =>
        {
            Number(14, Burst, 1); // before the use
            Used(15, Burst);
            Used(15.2, Mini);
            Number(15.3, Mini, 54); // the same after either burst
            Number(65, Burst, 100); // a use in between wasn't seen
        }));

    [Fact]
    public void Each_use_is_judged_by_its_own_number() =>
        Assert.Equal([(5, Burst), (6, "other"), (63, Mini)], MarksOf(() =>
        {
            Used(15, Burst);
            Used(15, Mini);
            Number(15.5, Burst, 110);
            Used(16, "other");
            Used(73, Mini);
            Number(73.4, Burst, 52);
        }));

    [Theory]
    [InlineData(18, 8)]
    [InlineData(40, 30)]
    public void A_burst_pressed_again_after_a_mini_burst_is_told_by_its_number_going_up(double again, double expected) =>
        Assert.Equal([(5, Mini), (expected, Burst)], MarksOf(() =>
        {
            Number(14, Burst, 3); // pressed 2 s too early
            Used(15, Mini);
            for (var at = 15.5; at < again; at++)
            {
                Number(at, Burst, 54 - Math.Floor(at - 15));
            }
            Number(again, Burst, 109);
            Number(again + 1, Burst, 108);
        }));

    [Fact]
    public void Pressed_again_at_once_it_is_one_burst() =>
        Assert.Equal([(6.2, Burst)], MarksOf(() =>
        {
            Used(15, Burst);
            Used(15, Mini);
            Number(15.3, Burst, 54);
            Number(16.2, Burst, 109);
            Number(17.2, Burst, 108);
        }));

    [Fact]
    public void A_number_misread_once_or_seen_again_after_a_while_is_no_burst() =>
        Assert.Equal([(5, Mini)], MarksOf(() =>
        {
            Used(15, Mini);
            Number(15.3, Burst, 54);
            Number(16.3, Burst, 109);
            Number(17.3, Burst, 52);
            Number(40, Burst, 100);
            Number(41, Burst, 99);
        }));

    [Fact]
    public void A_burst_just_before_a_run_is_seen_starts_is_judged_too()
    {
        Ba(10, 0, 0);
        Used(10.5, Burst);
        Used(10.5, Mini);
        Number(10.8, Burst, 54);
        Runs(11, 30, 100, 1);
        _recorder.Stop();

        Assert.Equal([Mini], Assert.Single(_saved).Marks.Select(m => m.Id));
    }

    [Fact]
    public void A_burst_whose_slot_shows_the_mini_bursts_cooldown_for_a_moment_is_a_burst() =>
        Assert.Equal([(5, Burst)], MarksOf(() =>
        {
            Used(15, Burst);
            Number(15, Burst, 54);
            Number(15.1, Burst, 110);
            Number(16.4, Burst, 109);
        }));

    [Fact]
    public void One_higher_number_that_doesnt_go_on_was_misread() =>
        Assert.Equal([(5, Mini)], MarksOf(() =>
        {
            Used(15, Burst);
            Number(15, Burst, 54);
            Number(15.1, Burst, 110);
            Number(16.1, Burst, 53);
        }));

    [Fact]
    public void A_burst_counts_from_when_its_own_slot_went_dark() =>
        Assert.Equal([(6.1, Burst)], MarksOf(() =>
        {
            Used(15, Mini);
            Ready(15.2, Burst); // came ready between the two
            Used(16.1, Burst);
            Number(16.1, Burst, 110);
            Number(17.6, Burst, 109);
        }));

    [Fact]
    public void A_mini_burst_after_which_the_bursts_button_was_still_up_was_none() =>
        Assert.Equal([(8.4, Burst)], MarksOf(() =>
        {
            Used(15, Mini); // as the quickslots came back into view
            Used(18.4, Burst);
            Number(18.6, Burst, 110);
        }));

    private void Ready(double at, string id, bool skipped = false, bool missed = false) =>
        _recorder.On(new SkillReady(id, S(at), skipped, missed));

    [Fact]
    public void Each_skipped_cooldown_is_a_use() =>
        Assert.Equal([(5, "a"), (6, "a"), (6.5, "a"), (7, "a")], MarksOf(() =>
        {
            Used(15, "a");
            Ready(15.5, "a", skipped: true); // reset after the slot went dark: that use is counted already
            Ready(16, "a", skipped: true);
            Ready(16.5, "a", skipped: true);
            Used(17, "a");
            Ready(25, "a");
        }));

    [Fact]
    public void A_skill_seen_up_that_flashes_was_used() =>
        Assert.Equal([(6, "a")], MarksOf(() =>
        {
            _recorder.On(new SkillSeenReady("a", S(15)));
            Ready(16, "a", skipped: true);
        }));

    [Fact]
    public void A_flash_after_the_slots_were_out_of_sight_is_not_a_use() =>
        Assert.Empty(MarksOf(() =>
        {
            Ready(15, "a");
            _recorder.QuickslotsUnseen();
            Ready(30, "a", missed: true);
            Ready(31, "b");
            Ready(32, "b", missed: true);
        }));

    private void Restarted(double lastSeen, double at, string id = "a") => _recorder.On(new CooldownRestarted(id, S(lastSeen), S(at)));

    [Fact]
    public void A_cooldown_that_goes_up_is_a_use_when_nothing_else_showed_it() =>
        Assert.Equal([(5, "a"), (15, "a"), (25, "a")], MarksOf(() =>
        {
            Used(15, "a");
            Restarted(24.4, 25); // used the moment it came ready: no flash, so no SkillUsed
            Restarted(34.4, 35);
        }));

    [Fact]
    public void A_use_that_was_seen_is_not_counted_again_when_its_cooldown_goes_up() =>
        Assert.Equal([(5, "a"), (15, "a"), (18, "a")], MarksOf(() =>
        {
            Ready(12, "a");
            Used(15, "a");
            Restarted(11, 15.1);
            Restarted(24.4, 25); // told by the number first, by the slot a moment later
            Ready(25.1, "a");
            Used(25.2, "a");
            Ready(27.5, "a");
            Used(28, "a");
        }));

    private const string Ascent = "damage-graph-1";

    [Fact]
    public void Uses_of_a_skill_with_charges_are_recorded_also_right_before_the_fight()
    {
        _recorder.On(new ChargeUsed(Ascent, S(9)));
        Assert.Equal([(6, Ascent), (6.5, Ascent)], MarksOf(() =>
        {
            _recorder.On(new ChargeUsed(Ascent, S(16)));
            _recorder.On(new ChargeUsed(Ascent, S(16.5)));
        }));
    }

    [Theory]
    [InlineData(20, 20, true)]
    [InlineData(21, 20, false)]
    [InlineData(0, 2, true)]
    public void A_fight_or_run_shorter_than_the_player_set_is_not_saved(int shortest, int seconds, bool saved)
    {
        var started = new List<FightKind>();
        foreach (var boss in new[] { true, false })
        {
            _saved.Clear();
            var recorder = new FightRecorder(_clock, _saved.Add, shortest: () => TimeSpan.FromSeconds(shortest), started: started.Add);
            if (boss)
            {
                recorder.On(new BossFightStarted(S(0)));
            }
            for (var i = 0; i <= seconds; i++)
            {
                if (boss)
                {
                    recorder.On(new BossHpRead(100 - i, S(i)));
                }
                else
                {
                    recorder.On(new BattleAnalysisRead(1000 * i, S(i), S(i)));
                }
            }
            recorder.Stop();
            Assert.Equal(saved ? 1 : 0, _saved.Count);
        }
        Assert.Equal([FightKind.Boss, FightKind.Run], started); // each told once, long enough or not
    }

    [Fact]
    public void Names_are_those_at_the_mark_and_only_of_ids_in_the_fight()
    {
        var names = new Dictionary<string, string> { ["a"] = "Orbit", ["b"] = "Shield", [Burst] = "Burst", [Mini] = "Mini Burst", ["unused"] = "Other" };
        var recorder = new FightRecorder(_clock, _saved.Add, nameOf: names.GetValueOrDefault);
        recorder.On(new BossFightStarted(S(10)));
        recorder.On(new SkillUsed("a", S(11)));
        recorder.On(new BuffAppeared("b", S(12)));
        recorder.On(new SkillUsed("nameless", S(13)));
        recorder.On(new BossBindAppeared(S(14)));
        recorder.On(new SkillUsed(Burst, S(15))); // the number says it was the mini burst, which has no mark of its own
        recorder.On(new CooldownRead(Burst, S(54), S(15.3)));
        names.Remove("a"); // another preset, say
        names["b"] = "Renamed";
        recorder.On(new BossHpRead(5, S(40)));
        recorder.On(new BossFightEnded(S(55)));

        Assert.Equal(
            new Dictionary<string, string> { ["a"] = "Orbit", ["b"] = "Shield", [Mini] = "Mini Burst" }, Assert.Single(_saved).Names);
    }

    [Fact]
    public void A_use_that_is_counted_elsewhere_is_not_marked_seen_dark_or_skipped()
    {
        var recorder = new FightRecorder(_clock, _saved.Add, countsUse: id => id != "a");
        recorder.On(new BossFightStarted(S(10)));
        recorder.On(new SkillReady("a", S(11)));
        recorder.On(new SkillReady("a", S(12), Skipped: true));
        recorder.On(new SkillUsed("a", S(13)));
        recorder.On(new SkillUsed("b", S(14)));
        recorder.On(new BossHpRead(5, S(40)));
        recorder.On(new BossFightEnded(S(55)));

        Assert.Equal([new FightMark(4, "skill-used", "b")], Assert.Single(_saved).Marks);
    }

    [Fact]
    public void When_a_skill_came_ready_is_kept_after_the_use_the_flash_told_of()
    {
        BossStarts(10);
        Hp(10, 100);
        Ready(12, "a");
        Used(15, "a");
        Ready(20, "a");
        Ready(21, "a", skipped: true); // up already: used and reset
        Hp(40, 1);
        BossEnds(55);

        Assert.Equal(
            [
                new FightMark(2, "skill-ready", "a"), new FightMark(5, "skill-used", "a"), new FightMark(10, "skill-ready", "a"),
                new FightMark(11, "skill-used", "a"), new FightMark(11, "cooldown-skipped", "a"), new FightMark(11, "skill-ready", "a"),
            ],
            Assert.Single(_saved).Marks);
    }

    [Fact]
    public void A_skill_only_seen_ready_has_no_moment_it_came_ready()
    {
        BossStarts(10);
        Hp(10, 100);
        _recorder.On(new SkillSeenReady("a", S(12)));
        Ready(13, "b", missed: true);
        Restarted(14, 15, "c");
        Hp(40, 1);
        BossEnds(55);

        Assert.Equal([new FightMark(5, "skill-used", "c")], Assert.Single(_saved).Marks);
    }

    [Fact]
    public void Slots_out_of_sight_are_marked_once_until_something_else_is()
    {
        void Unseen(double at)
        {
            _clock.AdvanceSeconds(at - _clock.Now.TotalSeconds);
            _recorder.QuickslotsUnseen();
        }

        BossStarts(10);
        Hp(10, 100);
        Unseen(12);
        Unseen(13); // detection paused right after the bar went
        Used(15, "a");
        Unseen(20);
        Unseen(30);
        Hp(40, 1);
        BossEnds(55);

        Assert.Equal(
            [new FightMark(2, "skills-unseen", null), new FightMark(5, "skill-used", "a"), new FightMark(10, "skills-unseen", null)],
            Assert.Single(_saved).Marks);
    }

    // By hand

    [Fact]
    public void By_hand_it_records_from_start_to_stop_and_no_run_of_its_own_beside_it()
    {
        Runs(0, 5);
        Assert.True(_recorder.StartByHand(S(5.5)));
        Assert.True(_recorder.IsByHand);
        Runs(6, 40, 600, 6);
        Ba(100, 4000, 40); // standing still ends a run, but not this
        Assert.Equal(StopResult.Saved, _recorder.StopByHand(S(110)));
        Runs(111, 140, 4000, 41);
        _recorder.Stop();

        var fight = Assert.Single(_saved);
        Assert.Equal((FightKind.Run, 104.5), (fight.Kind, fight.Seconds));
        Assert.Equal((0.5, 100), Damage(fight).First());
        Assert.Equal(3500, fight.Damage[^1].Damage);
        Assert.False(_recorder.IsByHand);
    }

    [Theory]
    [InlineData(false, 40, true)]
    [InlineData(false, 90, false)]
    [InlineData(true, 90, true)]
    public void A_log_started_by_hand_is_held_to_the_shortest_fight_unless_told_not_to(bool ignores, int shortest, bool saved)
    {
        var recorder = new FightRecorder(_clock, _saved.Add, shortest: () => TimeSpan.FromSeconds(shortest), handIgnoresShortest: () => ignores);
        recorder.StartByHand(S(0));
        for (var i = 1; i <= 50; i++)
        {
            recorder.On(new BattleAnalysisRead(1000 * i, S(i), S(i)));
        }
        Assert.Equal(saved ? StopResult.Saved : StopResult.TooShort, recorder.StopByHand(S(50)));
        Assert.Equal(saved ? 1 : 0, _saved.Count);
    }

    [Fact]
    public void A_boss_that_comes_while_recording_by_hand_is_part_of_it()
    {
        _recorder.StartByHand(S(0));
        Runs(1, 10);
        BossStarts(11);
        Hp(12, 99);
        Hp(20, 1);
        BossEnds(35);
        Assert.Empty(_saved);
        Assert.Equal(StopResult.Saved, _recorder.StopByHand(S(50)));

        var fight = Assert.Single(_saved);
        Assert.Equal((FightKind.Boss, 50d, 2), (fight.Kind, fight.Seconds, fight.BossHp.Count));
    }

    [Fact]
    public void A_boss_fight_that_is_recorded_already_is_not_cut_in_two()
    {
        BossStarts(10);
        Hp(11, 99);
        Assert.False(_recorder.StartByHand(S(20)));
        Hp(30, 50);
        BossEnds(45);

        Assert.Equal(20, Assert.Single(_saved).Seconds);
        Assert.Equal(StopResult.NothingRead, _recorder.StopByHand(S(50)));
    }

    [Fact]
    public void A_boss_fight_the_player_stops_does_not_begin_again_until_the_next_boss()
    {
        BossStarts(10);
        Hp(11, 99);
        Hp(30, 50);
        Assert.Equal(StopResult.Saved, _recorder.StopByHand(S(31)));
        Hp(32, 49);
        BossStarts(40); // another phase of the same boss
        Runs(41, 60);
        Hp(61, 10);
        BossEnds(76);
        Runs(77, 100, 4000, 40); // the same analysis goes on
        Assert.Equal(21, Assert.Single(_saved).Seconds);

        BossStarts(200);
        Hp(201, 99);
        Hp(230, 1);
        BossEnds(245);
        Assert.Equal(2, _saved.Count);
    }

    [Fact]
    public void Stopped_with_the_boss_still_up_a_restarted_analysis_records_again()
    {
        BossStarts(10);
        Hp(11, 99);
        Runs(12, 30);
        Assert.Equal(StopResult.Saved, _recorder.StopByHand(S(31)));
        Runs(32, 40, 1900, 20); // the same analysis goes on
        Assert.Null(_recorder.Progress(S(40)));

        Runs(41, 60);
        Assert.NotNull(_recorder.Progress(S(60)));
        BossEnds(76);
        Assert.Equal(2, _saved.Count);
    }

    [Fact]
    public void Stopped_an_analysis_that_is_only_opened_again_begins_nothing_until_it_counts_damage()
    {
        BossStarts(10);
        Hp(11, 99);
        Runs(12, 30);
        _recorder.StopByHand(S(31));

        Ba(40, 0, 0);
        Ba(41, 0, 1);
        Ba(42, 0, 2);
        Assert.Null(_recorder.Progress(S(42)));

        Ba(43, 500, 3);
        Assert.NotNull(_recorder.Progress(S(43)));
    }

    [Fact]
    public void Stopped_after_the_boss_died_the_fight_ends_with_the_boss()
    {
        BossStarts(10);
        Hp(11, 99);
        Hp(30, 1);
        Assert.Equal(StopResult.Saved, _recorder.StopByHand(S(40)));
        BossEnds(45);

        Assert.Equal(20, Assert.Single(_saved).Seconds);
    }

    [Fact]
    public void A_run_the_player_stops_does_not_begin_again_until_the_analysis_is_reset()
    {
        Runs(1, 21);
        Assert.Equal(StopResult.Saved, _recorder.StopByHand(S(21.5)));
        Runs(22, 50, 2200, 22);
        Assert.Single(_saved);

        Ba(60, 0, 0);
        Runs(61, 65, 100, 1);
        Assert.Equal(StopResult.TooShort, _recorder.StopByHand(S(65)));
        Assert.Single(_saved);
    }

    [Fact]
    public void By_hand_with_nothing_read_saves_nothing_and_an_old_total_is_not_counted()
    {
        _recorder.StartByHand(S(0));
        Assert.Equal(StopResult.NothingRead, _recorder.StopByHand(S(30)));
        Assert.Empty(_saved);

        Ba(40, 1000, 5);
        _recorder.StartByHand(S(200));
        Ba(201, 9000, 160);
        Ba(202, 9100, 161);
        _recorder.StopByHand(S(203));
        Assert.Equal([(1, 0), (2, 100)], Damage(Assert.Single(_saved)));
    }

    [Fact]
    public void A_forgotten_recording_by_hand_ends_at_its_last_reading()
    {
        _recorder.StartByHand(S(0));
        Runs(1, 20);
        _recorder.Advance(S(20) + FightRecorder.CloseAfter);

        Assert.Equal(20, Assert.Single(_saved).Seconds);
        Assert.False(_recorder.IsByHand);
    }
}
