using MapleOverlay.Features.Common;

namespace MapleOverlay.Features.DamageGraph.Graph;

/// <summary>What was read at one moment of a fight. A number that wasn't read is null.</summary>
/// <param name="AtLeast">The total is counted from the start of its phase and more may have been done in it: the damage wasn't read then.</param>
internal sealed record Moment(double Seconds, double? PerSecond, double? Total, (int Phase, double Percent)? BossHp, IReadOnlyList<SkillUse> Uses, bool AtLeast = false);

/// <summary>Everything the graph window shows of one saved fight, worked out from its readings. Nothing is guessed: what wasn't read is a gap.</summary>
internal sealed class FightGraph
{
    private readonly HashSet<int> _hidden = [];
    private readonly IReadOnlyList<BarRow> _bars; // also the bursts' buffs
    private BurstRules _rules;
    private (DpsWay Way, bool Joined, bool Fold, string Hidden) _counted;

    /// <param name="rules">What counts as a burst; null for the usual, by the bursts' own icons where the fight has them.</param>
    public FightGraph(SavedFight fight, BurstRules? rules = null)
    {
        ArgumentNullException.ThrowIfNull(fight);
        Fight = fight = SkillCooldowns.WithoutFalseUses(BurstWindows.WithoutFalseUses(BurstWindows.WithBurstsByReady(BurstWindows.WithoutOthersIcons(fight))));
        Total = new ReadCurve(fight.Damage.Select(d => new CurvePoint(d.Seconds, d.Damage)), fight.Seconds);
        Hp = new BossPhases(fight.BossHp, fight.Seconds, fight.JoinedPhases, fight.DeletedPhases,
            fight.RestartsRecorded ? [.. fight.Marks.Where(m => m.Type == FightMarkTypes.AnalysisRestarted).Select(m => m.Seconds)] : null, fight.MarkedTransitions);
        Phases = Hp.Times(fight.Seconds);
        Ignored = fight.IgnoredBursts ?? [];
        Shown = [new Span(0, fight.Seconds)];
        Count(new DpsWay(DpsWay.AtFirst));
        _bars = BarRow.Find(fight);
        Bars = [.. _bars.Where(b => !BurstCooldowns.IsBurstBuff(b.Id))]; // those are the windows
        Uses = SkillUse.Find(fight);
        SkillIds = [.. Uses.Select(u => u.Id).Distinct().OrderBy(id => id.TrimEnd([.. "0123456789"]), StringComparer.Ordinal).ThenBy(id => id.Length).ThenBy(id => id, StringComparer.Ordinal)];
        NoDamage = StillTimes.Find(Total, Hp.Transitions);
        bool Has(string buff) => _bars.Any(b => BurstCooldowns.IsBuff(b.Id, buff));
        _rules = rules ?? BurstRules.UsualWith(Has(BurstCooldowns.BurstBuff), Has(BurstCooldowns.MiniBurstBuff));
        (Bursts, Rows) = FindBursts();
    }

    /// <summary>Counts something else as a burst. False if it is what counts already.</summary>
    public bool Define(BurstRules rules)
    {
        if (rules == _rules)
        {
            return false;
        }
        _rules = rules;
        (Bursts, Rows) = FindBursts();
        return true;
    }

    private (IReadOnlyList<BurstWindow>, IReadOnlyList<TableRow>) FindBursts()
    {
        var bursts = BurstWindows.Find(Fight, _bars, _rules);
        UnseenEnds = bursts.Where(b => !BurstWindows.IsEndSeen(b, _bars, _rules, Fight.Seconds)).Select(b => b.Time).ToHashSet();
        return (bursts, TableRow.Build(Fight.Seconds, Total, Hp, bursts, Bars.FirstOrDefault(b => b.Id is null)?.Bars ?? []));
    }

    /// <summary>It is known which burst it was, and nothing cut it short.</summary>
    public bool IsWhole(BurstKind kind, Span time)
    {
        const double Tolerance = 0.05; // shorter by no more than this isn't cut short
        return kind != BurstKind.Unknown && time.Seconds >= BurstWindows.FullLength(time.From, kind, _bars, _rules, Fight.Seconds) - Tolerance
            && (_rules.Of(kind).End is null || (time.From > 0 && time.To < Fight.Seconds)); // an icon says nothing of what was before or after
    }

    public SavedFight Fight { get; }

    /// <summary>The damage done so far.</summary>
    public ReadCurve Total { get; }

    /// <summary>How <see cref="PerSecond"/> is counted.</summary>
    public DpsWay Dps => _counted.Way;

    /// <summary>Damage, DPS and boss HP start over in each phase.</summary>
    public bool StartsOver => !_counted.Joined && Phases.Count > 1;

    /// <summary>The lines of the damage per second in the phases that are shown.</summary>
    public IReadOnlyList<IReadOnlyList<CurvePoint>> PerSecond { get; private set; } = [];

    /// <summary>The lines of the total damage in the phases that are shown, each from 0 if they start over.</summary>
    public IReadOnlyList<IReadOnlyList<CurvePoint>> Totals { get; private set; } = [];

    /// <summary>When each of the boss's phases was on.</summary>
    public IReadOnlyList<Span> Phases { get; }

    /// <summary>The phases that are left out.</summary>
    public IReadOnlySet<int> Hidden => _hidden;

    /// <summary>The parts of the fight that are shown: all of it, or without the hidden phases.</summary>
    public IReadOnlyList<Span> Shown { get; private set; }

    public BossPhases Hp { get; }

    public IReadOnlyList<BurstWindow> Bursts { get; private set; }

    /// <summary>Which of its kind each of <see cref="Bursts"/> is in the whole fight, from 1: the same numbers as in Stats.</summary>
    public IReadOnlyList<int> BurstNumbers => [.. Bursts.Select((b, i) => Bursts.Take(i + 1).Count(o => o.Kind == b.Kind))];

    /// <summary>When the bursts began that the player wants left out of the stats.</summary>
    public IReadOnlyList<double> Ignored { get; set; }

    /// <summary>The stats leave this burst out: what was done in it counts as done outside of bursts.</summary>
    public bool IsIgnored(BurstWindow burst) => Ignored.Any(at => IsSame(at, burst.Time.From));

    /// <summary><see cref="Ignored"/> with a burst left out or counted again.</summary>
    public IReadOnlyList<double> Ignoring(double start, bool ignore) => [.. Ignored.Where(at => !IsSame(at, start)), .. ignore ? [start] : Array.Empty<double>()];

    // No two bursts begin this close to each other.
    private static bool IsSame(double at, double start) => Math.Abs(at - start) < 0.5;

    /// <summary>The times of the bursts whose end wasn't seen: how long they lasted is an estimate.</summary>
    public IReadOnlySet<Span> UnseenEnds { get; private set; } = new HashSet<Span>();

    /// <summary>The times of the bursts that Origin was used for, as far as it is known which skill that is.</summary>
    public IReadOnlySet<Span> Origins { get; set; } = new HashSet<Span>();

    /// <summary>The skill known as Origin; null if there is none.</summary>
    public string? OriginSkill { get; set; }

    /// <summary>The key of a burst's colour and shading: one with Origin has its own.</summary>
    internal string KeyOf(BurstKind kind, Span time) => kind == BurstKind.Burst && Origins.Contains(time) ? GraphKeys.Origin : GraphKeys.Of(kind);

    /// <summary>
    /// Whether the player wants something shown. Origin's marks and the shading of its bursts are one thing with one switch,
    /// that of <see cref="GraphKeys.Origin"/>, and unused together; what is saved for its marks as a skill's says nothing.
    /// </summary>
    internal bool Shows(GraphOptions options, string key) => IsOrigin(key)
        ? options.IsShown(GraphKeys.Origin) && !(OriginSkill is { } origin && options.IsUnused(GraphKeys.Skill(origin)))
        : options.IsShown(key);

    /// <summary>Shows or hides it.</summary>
    internal void Switch(GraphOptions options, string key, bool on) => options.Shown[IsOrigin(key) ? GraphKeys.Origin : key] = on;

    /// <summary>Takes a skill, buff or the bind out of what is unused, and shows it if it was hidden before.</summary>
    internal void TakeUp(GraphOptions options, string key)
    {
        options.Unused.Remove(key);
        if (!Shows(options, key) && !Shows(options, GraphKeys.InRow(key)))
        {
            Switch(options, GraphKeys.InRow(key), true);
        }
    }

    private bool IsOrigin(string key) => key == GraphKeys.Origin || (OriginSkill is { } origin && key == GraphKeys.Skill(origin));

    /// <summary>What has bars in the graph: the bursts' own buffs have none, their windows show them.</summary>
    public IReadOnlyList<BarRow> Bars { get; }

    /// <summary>Every buff and the bind, also the bursts' own buffs.</summary>
    public IReadOnlyList<BarRow> Icons => _bars;

    /// <summary>Where the damage was read and didn't go up for a while, but for the transitions between phases.</summary>
    public IReadOnlyList<Span> NoDamage { get; }

    public IReadOnlyList<SkillUse> Uses { get; }

    /// <summary>The skills used, each once, in an order that doesn't depend on when they were used.</summary>
    public IReadOnlyList<string> SkillIds { get; }

    public IReadOnlyList<TableRow> Rows { get; private set; }

    /// <summary>Some of the fight isn't shown: hidden phases or folded transitions.</summary>
    public bool IsCut => _hidden.Count > 0 || (_counted.Fold && Hp.Transitions.Count > 0);

    /// <summary>What the clock says at a moment: without the transitions before it, if they are folded.</summary>
    public double Clock(double seconds) => _counted.Fold ? seconds - Hp.Transitions.Sum(t => t.Overlap(new Span(0, seconds))) : seconds;

    /// <param name="joined">The numbers run on over all phases instead of starting over in each.</param>
    /// <param name="fold">The transitions between phases take no room and no time on the clock. The damage per second never counts them.</param>
    public void Count(DpsWay way, bool joined = true, bool fold = false)
    {
        var now = (way, joined, fold, string.Join(",", _hidden.Order()));
        if (now == _counted)
        {
            return;
        }
        var cut = now.fold != _counted.Fold || now.Item4 != _counted.Hidden;
        _counted = now;
        if (cut)
        {
            FindShown();
        }
        if (Total.IsEmpty)
        {
            return;
        }
        if (StartsOver)
        {
            var shown = Phases.Where((_, i) => !_hidden.Contains(i)).ToList();
            PerSecond = [.. shown.SelectMany(p => DamagePerSecond.Lines(Total, way, p, Hp.Transitions)).SelectMany(Cut)];
            Totals = [.. shown.SelectMany(p =>
            {
                var before = DamagePerSecond.CountedFrom(Total, p).Value;
                return Total.Runs.Select(r => ReadCurve.Cut(r, p)).Where(r => r.Count > 0).SelectMany(Cut).Select(r => (IReadOnlyList<CurvePoint>)[.. r.Select(c => c with { Value = c.Value - before })]);
            })];
            return;
        }
        (PerSecond, Totals) = ([.. DamagePerSecond.Lines(Total, way, skipped: Hp.Transitions).SelectMany(Cut)], [.. Total.Runs.SelectMany(Cut)]);

        IEnumerable<IReadOnlyList<CurvePoint>> Cut(IReadOnlyList<CurvePoint> line) => IsCut ? Shown.Select(s => ReadCurve.Cut(line, s)).Where(l => l.Count > 0) : [line];
    }

    /// <summary>The fight's changes to its phases with one phase merged into the one before it.</summary>
    public (IReadOnlyList<double> Joined, IReadOnlyList<HpStretch>? Deleted) Merged(int phase) =>
        ([.. Fight.JoinedPhases ?? [], Hp.Phases[phase].First.Seconds], Fight.DeletedPhases);

    /// <summary>The same with a phase's HP readings deleted, the phases on both sides of it becoming one.</summary>
    public (IReadOnlyList<double>? Joined, IReadOnlyList<HpStretch> Deleted) Without(int phase)
    {
        var gone = Hp.Phases[phase];
        IReadOnlyList<double>? joined = phase > 0 && phase + 1 < Hp.Phases.Count ? [.. Fight.JoinedPhases ?? [], Hp.Phases[phase + 1].First.Seconds] : Fight.JoinedPhases;
        return (joined, [.. Fight.DeletedPhases ?? [], new HpStretch(gone.First.Seconds, gone.Last.Seconds)]);
    }

    /// <summary>The fight's marked transitions with one more.</summary>
    public IReadOnlyList<HpStretch> Marking(Span still) => [.. Fight.MarkedTransitions ?? [], new HpStretch(still.From, still.To)];

    /// <summary>The same without the one at a moment.</summary>
    public IReadOnlyList<HpStretch> Unmarking(double seconds) => [.. (Fight.MarkedTransitions ?? []).Where(m => seconds < m.From || seconds > m.To)];

    /// <summary>What the player named a phase; null for one without a name.</summary>
    public string? NameOfPhase(int phase) => Fight.PhaseNames?.LastOrDefault(n => IsOfPhase(n, phase)).Name;

    /// <summary>The fight's phase names with one phase named; a blank name takes its name away.</summary>
    public IReadOnlyList<PhaseName> Renamed(int phase, string name) =>
    [
        .. (Fight.PhaseNames ?? []).Where(n => !IsOfPhase(n, phase)),
        .. name.Trim() is { Length: > 0 } clean ? [new PhaseName(Hp.Phases[phase].First.Seconds, clean)] : Array.Empty<PhaseName>(),
    ];

    private bool IsOfPhase(PhaseName name, int phase) => name.At >= Phases[phase].From && (name.At < Phases[phase].To || phase == Phases.Count - 1);

    /// <summary>Shows a phase or leaves it out; one always stays.</summary>
    public void Pick(int phase, bool shown)
    {
        if (shown ? !_hidden.Remove(phase) : _hidden.Count >= Phases.Count - 1 || !_hidden.Add(phase))
        {
            return;
        }
        Count(_counted.Way, _counted.Joined, _counted.Fold);
    }

    private void FindShown()
    {
        var parts = new List<Span>();
        foreach (var time in Phases.Where((_, i) => !_hidden.Contains(i)))
        {
            if (parts.Count > 0 && parts[^1].To == time.From)
            {
                parts[^1] = parts[^1] with { To = time.To };
                continue;
            }
            parts.Add(time);
        }
        if (_counted.Fold)
        {
            foreach (var gone in Hp.Transitions)
            {
                parts = [.. parts.SelectMany(p => p.Overlap(gone) > 0 ? new[] { p with { To = gone.From }, p with { From = gone.To } } : [p]).Where(p => p.Seconds > 0)];
            }
        }
        Shown = parts;
    }

    public bool IsShown(double seconds) => Shown.Any(s => s.Contains(seconds));

    public int PhaseAt(double seconds) => Math.Max(0, Phases.ToList().FindLastIndex(p => p.From <= seconds));

    /// <summary>The average damage per second over a gap, from the totals on both sides of it; null without one of them.</summary>
    public double? AverageOver(Span gap) =>
        !Total.IsEmpty && gap.From >= Total.First.Seconds && gap.To <= Total.Last.Seconds
        && Total.At(gap.From) is { } before && Total.At(gap.To) is { } after ? (after - before) / gap.Seconds : null;

    /// <param name="near">Uses up to this many seconds away count as made then.</param>
    public Moment At(double seconds, double near = 0.5)
    {
        Span? phase = StartsOver ? Phases[PhaseAt(seconds)] : null;
        var total = Total.At(seconds);
        var fromPhase = total is not null && phase is { From: > 0 };
        return new(
            seconds, DamagePerSecond.At(Total, seconds, Dps, phase, Hp.Transitions), fromPhase ? total - DamagePerSecond.CountedFrom(Total, phase).Value : total, Hp.At(seconds),
            [.. Uses.Where(u => Math.Abs(u.Seconds - seconds) <= near && IsShown(u.Seconds))], fromPhase && Total.At(phase!.Value.From) is null);
    }

    /// <summary>
    /// The top of the total's scale. The damage and the HP lost start at the same height and end at the same height, so with
    /// the HP upside down the two lines lie on each other when the player did all the damage at the rate the HP fell. Not
    /// where the phases start over or some are left out: then it is the most damage shown.
    /// </summary>
    public double TotalScale()
    {
        var most = Totals.SelectMany(l => l).Select(p => p.Value).DefaultIfEmpty(0).Max();
        if (most <= 0)
        {
            return 1;
        }
        if (Hp.IsEmpty || StartsOver || _hidden.Count > 0)
        {
            return most;
        }
        var lost = 1 - (Hp.Phases[^1].Last.Value / Hp.Full(joined: true));
        return lost >= 0.1 ? most / lost : most; // hardly any HP gone: the scale would be mostly empty
    }
}
