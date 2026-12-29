using MapleOverlay.Features.Common;
using MapleOverlay.Features.DamageGraph;
using MapleOverlay.Features.DamageGraph.Graph;
using MapleOverlay.Features.DamageGraph.Stats;

namespace MapleOverlay.Features.Tests.DamageGraph.Stats;

public class PastFightsTests
{
    private readonly Store _store = new();
    private readonly FightFiguresCache _cache = new();

    /// <summary>60 s at one rate, with a burst from 10 to 40 if asked for.</summary>
    private static SavedFight Fight(long perSecond, string? boss = "Slime", string? character = "one", FightKind kind = FightKind.Boss, bool burst = false, int readTo = 60) =>
        new()
        {
            Kind = kind, StartedUtc = DateTimeOffset.UnixEpoch, Seconds = 60, Boss = boss, Character = character,
            Damage = [.. Enumerable.Range(0, readTo + 1).Select(s => new DamageReading(s, s * perSecond))],
            Marks = burst ? [new FightMark(10, FightMarkTypes.SkillUsed, BurstCooldowns.BurstId)] : [],
        };

    private Comparison Compare(string name) => PastFights.Compare(_store, name, _cache, CancellationToken.None);

    [Fact]
    public void A_fight_beside_the_one_before_the_average_and_the_best()
    {
        _store.Add("5", Fight(40)).Add("4", Fight(30)).Add("3", Fight(10)).Add("2", Fight(20));

        var comparison = Compare("4");

        Assert.Equal((3, "3", false), (comparison.Others, comparison.LastName, comparison.NeedsBoss));
        Assert.Equal([Figure.ActiveDps, Figure.Damage, Figure.Best30, Figure.BurstShare], comparison.Figures.Select(f => f.Figure)); // no burst: no average of them
        Assert.Equal(new ComparedFigure(Figure.Damage, 1800, 600, 1400, 2400, false), comparison.Figures[1]);
        Assert.Equal(new ComparedFigure(Figure.Best30, 900, 300, 700, 1200, false), comparison.Figures[2]);
        Assert.True(Compare("5").Figures[1].IsBest);
        Assert.False(Compare("5").Figures[3].IsBest); // no share in bursts in any: not better
    }

    [Fact]
    public void All_fights_are_compared_with_what_counts_as_a_burst_now()
    {
        _store.Add("2", Fight(20, burst: true)).Add("1", Fight(10, burst: true));
        double? Average(BurstRules? rules) => PastFights.Compare(_store, "2", _cache, CancellationToken.None, who => who == "one" && rules is not null ? rules : new())
            .Figures.Single(f => f.Figure == Figure.AverageBurst).Average;

        Assert.Equal(300, Average(null));
        Assert.Equal(150, Average(new() { Burst = new() { Seconds = 15 } }));
        Assert.Equal(300, Average(null));
    }

    [Fact]
    public void Only_fights_of_the_same_character_kind_and_boss_count()
    {
        _store.Add("9", Fight(10, " slime ")).Add("8", Fight(10, "Snail")).Add("7", Fight(10, null)).Add("6", Fight(10, character: "two"))
            .Add("5", Fight(10, character: null)).Add("4", Fight(10, kind: FightKind.Run)).Add("3", null).Add("2", Fight(10, "SLIME"));

        Assert.Equal((1, "2"), (Compare("9").Others, Compare("9").LastName));
        Assert.Equal((1, null), (Compare("2").Others, Compare("2").LastName)); // the only other one is later
        Assert.Equal(0, Compare("5").Others);
    }

    [Fact]
    public void Runs_without_a_boss_need_none()
    {
        _store.Add("2", Fight(20, null, null, FightKind.Run)).Add("1", Fight(10, "Slime", null, FightKind.Run));

        Assert.Equal((1, "1", false), (Compare("2").Others, Compare("2").LastName, Compare("2").NeedsBoss));
    }

    [Fact]
    public void A_boss_fight_without_a_boss_is_compared_with_nothing_and_no_other_is_read()
    {
        _store.Add("2", Fight(10, "  ")).Add("1", Fight(10));

        var comparison = Compare("2");

        Assert.Equal((0, null, true), (comparison.Others, comparison.LastName, comparison.NeedsBoss));
        Assert.Empty(comparison.Figures);
        Assert.Equal(["2"], _store.Loaded);
    }

    [Fact]
    public void The_first_fight_has_its_own_numbers_but_no_best()
    {
        _store.Add("1", Fight(10));

        Assert.All(Compare("1").Figures, f => Assert.Equal((null, null, null, false), (f.Last, f.Average, f.Best, f.IsBest)));
    }

    [Fact]
    public void A_figure_missing_in_this_fight_is_left_out_and_in_others_skipped()
    {
        _store.Add("3", Fight(20, burst: true)).Add("2", Fight(10)).Add("1", Fight(30, burst: true));

        Assert.Equal(new ComparedFigure(Figure.AverageBurst, 600, null, 900, 900, false), Compare("3").Figures.Single(f => f.Figure == Figure.AverageBurst));
        Assert.DoesNotContain(Compare("2").Figures, f => f.Figure == Figure.AverageBurst);
    }

    [Fact]
    public void Numbers_that_are_only_at_least_are_not_compared()
    {
        _store.Add("2", Fight(20, burst: true, readTo: 50)).Add("1", Fight(10));

        Assert.Equal([Figure.ActiveDps, Figure.Best30, Figure.AverageBurst], Compare("2").Figures.Select(f => f.Figure));
        Assert.Null(Compare("1").Figures.Single(f => f.Figure == Figure.Damage).Average);
    }

    [Fact]
    public void A_fight_that_cannot_be_read_gives_an_empty_comparison()
    {
        _store.Add("2", null).Add("1", Fight(10));

        Assert.Equal((0, false), (Compare("2").Others, Compare("2").NeedsBoss));
        Assert.Empty(Compare("2").Figures);
    }

    [Fact]
    public void A_fight_is_read_once_until_it_is_forgotten()
    {
        _store.Add("2", Fight(10, "Snail")).Add("1", Fight(10));
        Assert.Equal(0, Compare("2").Others);
        Assert.Equal(0, Compare("1").Others);
        Assert.Equal(["2", "1"], _store.Loaded);

        _store.Fights["2"] = Fight(10);
        _cache.Forget("2");

        Assert.Equal(1, Compare("1").Others);
        Assert.Equal(["2", "1", "2"], _store.Loaded);
    }

    [Fact]
    public void A_fight_forgotten_while_it_is_read_is_read_again()
    {
        _store.Add("1", Fight(10));
        _store.OnLoad = () => _cache.Forget("1");
        Compare("1");
        _store.OnLoad = null;

        Compare("1");

        Assert.Equal(["1", "1"], _store.Loaded);
    }

    [Fact]
    public void It_stops_between_two_files()
    {
        _store.Add("3", Fight(10)).Add("2", Fight(10)).Add("1", Fight(10));
        using var stop = new CancellationTokenSource();
        _store.OnLoad = () =>
        {
            if (_store.Loaded.Count == 2)
            {
                stop.Cancel();
            }
        };

        Assert.Throws<OperationCanceledException>(() => PastFights.Compare(_store, "3", _cache, stop.Token));
        Assert.Equal(["3", "2"], _store.Loaded);
    }

    /// <summary>The fights in the order they are added: newest first.</summary>
    private sealed class Store : IFightStore
    {
        private readonly List<string> _names = [];

        public Dictionary<string, SavedFight?> Fights { get; } = [];

        public List<string> Loaded { get; } = [];

        public Action? OnLoad { get; set; }

        public string Folder => "";

        public Store Add(string name, SavedFight? fight)
        {
            _names.Add(name);
            Fights[name] = fight;
            return this;
        }

        public void Save(SavedFight fight) => throw new NotSupportedException();

        public SavedFight? LoadLast() => throw new NotSupportedException();

        public IReadOnlyList<string> List() => _names;

        public SavedFight? Load(string name)
        {
            Loaded.Add(name);
            OnLoad?.Invoke();
            return Fights[name];
        }
    }
}
