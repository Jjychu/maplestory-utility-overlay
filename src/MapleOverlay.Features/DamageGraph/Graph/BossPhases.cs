namespace MapleOverlay.Features.DamageGraph.Graph;

/// <summary>The boss's HP over a fight, split into phases where it jumped back up.</summary>
internal sealed class BossPhases
{
    /// <summary>The HP has to go up by more than this many points between two readings to be a new phase; less is healing.</summary>
    public const double MinJump = 20;

    private readonly ReadCurve _all;

    public BossPhases(IReadOnlyList<HpReading> readings, double length)
    {
        var phases = new List<List<CurvePoint>>();
        foreach (var reading in readings)
        {
            if (phases.Count == 0 || reading.Percent - phases[^1][^1].Value > MinJump)
            {
                phases.Add([]);
            }
            phases[^1].Add(new CurvePoint(reading.Seconds, reading.Percent));
        }
        Phases = [.. phases.Select(p => new ReadCurve(p, p[^1].Seconds))];
        _all = new ReadCurve(readings.Select(r => new CurvePoint(r.Seconds, r.Percent)), length);
    }

    /// <summary>One curve for each phase, from its first reading to its last.</summary>
    public IReadOnlyList<ReadCurve> Phases { get; }

    /// <summary>Where the HP wasn't read.</summary>
    public IReadOnlyList<Span> Gaps => _all.Gaps;

    public bool IsEmpty => Phases.Count == 0;

    /// <summary>What is added to a phase's HP % when the phases are joined: 100 for each one still to come that isn't hidden.</summary>
    public double Added(int phase, bool joined, IReadOnlySet<int>? hidden = null) =>
        joined ? 100 * Enumerable.Range(phase + 1, Phases.Count - phase - 1).Count(i => hidden?.Contains(i) != true) : 0;

    /// <summary>The top of the scale: 100, or 100 for each phase that isn't hidden when they are joined.</summary>
    public double Full(bool joined, IReadOnlySet<int>? hidden = null) => joined ? 100 * Math.Max(1, Phases.Count - (hidden?.Count ?? 0)) : 100;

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
    /// phase began or ended. A gap inside a phase hides nothing if the HP was read on both sides of it.
    /// </summary>
    public (double Lost, bool Complete)? Lost(Span time)
    {
        var (lost, seen) = (0d, false);
        foreach (var phase in Phases)
        {
            var from = FirstReadIn(phase, time);
            var to = LastReadIn(phase, time);
            if (from is { } a && to is { } b && b.Seconds >= a.Seconds)
            {
                lost += a.Value - b.Value;
                seen = true;
            }
        }
        // A gap that a phase begins or ends in, or that reaches over the stretch's edge, may hide some.
        var hidden = Gaps.Any(g => g.Overlap(time) > 0 && !Phases.Any(p => p.First.Seconds <= g.From && p.Last.Seconds >= g.To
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
