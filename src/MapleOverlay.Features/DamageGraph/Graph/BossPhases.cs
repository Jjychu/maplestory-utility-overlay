namespace MapleOverlay.Features.DamageGraph.Graph;

/// <summary>
/// The boss's HP over a fight, split into phases: where it jumped back up, and at each transition, when the bar was gone
/// for a while. After a transition the bar may go on where it was: such phases share it.
/// </summary>
internal sealed class BossPhases
{
    /// <summary>The HP has to go up by more than this many points between two readings to be a new phase; less is healing.</summary>
    public const double MinJump = 20;

    /// <summary>
    /// An HP that isn't read for at least this many seconds is a transition: in recorded fights those took 13 and 14, and
    /// other silences 2.
    /// </summary>
    public const double MinTransition = 5;

    private readonly ReadCurve _all;
    private readonly List<ReadCurve> _bars; // what a full bar was emptied in, over all phases that share it
    private readonly List<int> _barOf = []; // for each phase

    /// <param name="joined">The first reading of each phase that the player merged into the one before (<see cref="SavedFight.JoinedPhases"/>).</param>
    /// <param name="deleted">The readings the player deleted (<see cref="SavedFight.DeletedPhases"/>).</param>
    public BossPhases(IReadOnlyList<HpReading> readings, double length, IReadOnlyList<double>? joined = null, IReadOnlyList<HpStretch>? deleted = null,
        IReadOnlyList<double>? restarts = null, IReadOnlyList<HpStretch>? marked = null)
    {
        if (deleted is { Count: > 0 })
        {
            readings = [.. readings.Where(r => !deleted.Any(d => r.Seconds >= d.From && r.Seconds <= d.To))];
        }
        var (phases, bars, transitions) = (new List<List<CurvePoint>>(), new List<List<CurvePoint>>(), new List<Span>());
        var parts = restarts is null ? null : PartsAt(readings, restarts);
        for (var i = 0; i < readings.Count; i++)
        {
            var reading = readings[i];
            var before = phases.Count > 0 ? phases[^1][^1] : (CurvePoint?)null;
            var merged = before is not null && joined?.Contains(reading.Seconds) == true;
            var gone = before is { } last && reading.Seconds - last.Seconds >= MinTransition;
            // With the restarts known, nothing else parts phases: the HP can jump or go unread behind a boss's effects.
            var parted = !merged && (parts is null || parts.Contains(i));
            var full = before is null || (parted && reading.Percent - before.Value.Value > MinJump);
            var transition = parted && gone;
            if (full)
            {
                bars.Add([]);
            }
            if (transition)
            {
                transitions.Add(new Span(before!.Value.Seconds, reading.Seconds));
            }
            if (full || transition || (parted && parts is not null))
            {
                phases.Add([]);
                _barOf.Add(bars.Count - 1);
            }
            var point = new CurvePoint(reading.Seconds, reading.Percent);
            phases[^1].Add(point);
            bars[^1].Add(point);
        }
        Phases = [.. phases.Select(p => new ReadCurve(p, p[^1].Seconds))];
        _bars = [.. bars.Select(p => new ReadCurve(p, p[^1].Seconds))];
        Transitions = Joined(transitions, marked);
        _all = new ReadCurve(readings.Select(r => new CurvePoint(r.Seconds, r.Percent)), length);
    }

    /// <summary>A transition ends at most this long before the player starts Battle Analysis again.</summary>
    public const double RestartedWithin = 30;

    // The readings that begin a phase: after the transition a restart followed, or else the first one after the restart.
    private static HashSet<int> PartsAt(IReadOnlyList<HpReading> readings, IReadOnlyList<double> restarts)
    {
        var parts = new HashSet<int>();
        foreach (var at in restarts)
        {
            var found = -1;
            for (var i = 1; i < readings.Count && readings[i - 1].Seconds <= at; i++)
            {
                if (readings[i].Seconds - readings[i - 1].Seconds >= MinTransition && readings[i].Seconds >= at - RestartedWithin)
                {
                    found = i;
                }
            }
            for (var i = 1; found < 0 && i < readings.Count; i++)
            {
                found = readings[i].Seconds >= at ? i : -1;
            }
            if (found > 0)
            {
                parts.Add(found);
            }
        }
        return parts;
    }

    // In order, those that touch as one.
    private static List<Span> Joined(List<Span> found, IReadOnlyList<HpStretch>? marked)
    {
        var all = new List<Span>();
        foreach (var span in found.Concat((marked ?? []).Select(m => new Span(m.From, m.To))).OrderBy(s => s.From))
        {
            if (all.Count > 0 && span.From <= all[^1].To)
            {
                all[^1] = all[^1] with { To = Math.Max(all[^1].To, span.To) };
            }
            else
            {
                all.Add(span);
            }
        }
        return all;
    }

    /// <summary>One curve for each phase, from its first reading to its last.</summary>
    public IReadOnlyList<ReadCurve> Phases { get; }

    /// <summary>The times between two phases in which the bar was gone.</summary>
    public IReadOnlyList<Span> Transitions { get; }

    /// <summary>Where the HP wasn't read.</summary>
    public IReadOnlyList<Span> Gaps => _all.Gaps;

    public bool IsEmpty => Phases.Count == 0;

    /// <summary>What is added to a phase's HP % when the phases are joined: 100 for each bar still to come, unless all its phases are hidden.</summary>
    public double Added(int phase, bool joined, IReadOnlySet<int>? hidden = null) =>
        joined ? 100 * BarsShown(hidden).Count(b => b > _barOf[phase]) : 0;

    /// <summary>The top of the scale: 100, or 100 for each bar with a phase that isn't hidden when they are joined.</summary>
    public double Full(bool joined, IReadOnlySet<int>? hidden = null) => joined ? 100 * Math.Max(1, BarsShown(hidden).Count()) : 100;

    private IEnumerable<int> BarsShown(IReadOnlySet<int>? hidden) => _barOf.Where((_, i) => hidden?.Contains(i) != true).Distinct();

    /// <summary>When each phase was on: from its first reading to that of the next. All of the fight if no HP was read.</summary>
    public IReadOnlyList<Span> Times(double length) => IsEmpty ? [new Span(0, length)]
        : [.. Phases.Select((p, i) => new Span(i == 0 ? 0 : p.First.Seconds, i + 1 < Phases.Count ? Phases[i + 1].First.Seconds : length))];

    /// <summary>The phase and the HP % read in it at a time, or null where it wasn't read.</summary>
    public (int Phase, double Percent)? At(double seconds)
    {
        if (IsEmpty || _all.GapAt(seconds) is not null)
        {
            return null;
        }
        // Between a phase's last reading and the next one's first, still the old phase.
        var phase = Math.Max(0, Phases.ToList().FindLastIndex(p => p.First.Seconds <= seconds));
        var curve = Phases[phase];
        return (phase, curve.At(Math.Clamp(seconds, curve.First.Seconds, curve.Last.Seconds))!.Value);
    }

    /// <summary>
    /// The HP points the boss was seen to lose in a stretch of the fight, added up over the phases; null if no HP was read
    /// in it. Not <c>Complete</c> when a gap may hide some more: one that reaches over the stretch's edge or in which a
    /// bar began or ended. A gap inside a bar hides nothing if the HP was read on both sides of it.
    /// </summary>
    public (double Lost, bool Complete)? Lost(Span time)
    {
        var (lost, seen) = (0d, false);
        foreach (var phase in _bars)
        {
            if (phase.First.Seconds > time.To || phase.Last.Seconds < time.From)
            {
                continue;
            }
            var from = FirstReadIn(phase, time);
            var to = LastReadIn(phase, time);
            if (from is { } a && to is { } b && b.Seconds >= a.Seconds)
            {
                lost += a.Value - b.Value;
                seen = true;
            }
        }
        // A gap that a bar begins or ends in, or that reaches over the stretch's edge, may hide some.
        var hidden = Gaps.Any(g => g.Overlap(time) > 0 && !_bars.Exists(p => p.First.Seconds <= g.From && p.Last.Seconds >= g.To
            && time.From <= g.From && time.To >= g.To));
        return seen ? (lost, !hidden) : null;
    }

    private static CurvePoint? FirstReadIn(ReadCurve phase, Span time)
    {
        var at = Math.Max(time.From, phase.First.Seconds);
        if (phase.At(at) is { } value)
        {
            return at <= time.To && at <= phase.Last.Seconds ? new CurvePoint(at, value) : null;
        }
        var end = phase.GapAt(at)!.Value.To;
        return end <= time.To ? new CurvePoint(end, phase.At(end)!.Value) : null;
    }

    private static CurvePoint? LastReadIn(ReadCurve phase, Span time)
    {
        var at = Math.Min(time.To, phase.Last.Seconds);
        if (phase.At(at) is { } value)
        {
            return at >= time.From && at >= phase.First.Seconds ? new CurvePoint(at, value) : null;
        }
        var start = phase.GapAt(at)!.Value.From;
        return start >= time.From ? new CurvePoint(start, phase.At(start)!.Value) : null;
    }
}
