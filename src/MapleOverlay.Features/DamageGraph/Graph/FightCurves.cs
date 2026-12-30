namespace MapleOverlay.Features.DamageGraph.Graph;

/// <summary>A stretch of a fight, in seconds since it began.</summary>
internal readonly record struct Span(double From, double To)
{
    public double Seconds => To - From;

    public bool Contains(double at) => at >= From && at <= To;

    /// <summary>How many seconds of the two are the same.</summary>
    public double Overlap(Span other) => Math.Max(0, Math.Min(To, other.To) - Math.Max(From, other.From));
}

/// <summary>A point of a line.</summary>
internal readonly record struct CurvePoint(double Seconds, double Value);

/// <summary>
/// Readings of one number over a fight, split where nothing was read. Between two readings that follow each other the
/// value runs straight from one to the other; in a gap there is none.
/// </summary>
internal sealed class ReadCurve
{
    /// <summary>
    /// The readers give a reading at least once a second. A longer silence than this means the number couldn't be read.
    /// </summary>
    public const double MaxSilence = 2;

    private readonly List<CurvePoint[]> _runs = [];

    /// <param name="length">How long the fight lasted, so that a silence at its beginning or end counts too.</param>
    public ReadCurve(IEnumerable<CurvePoint> readings, double length)
    {
        var run = new List<CurvePoint>();
        foreach (var reading in readings)
        {
            if (run.Count > 0 && reading.Seconds - run[^1].Seconds > MaxSilence)
            {
                _runs.Add([.. run]);
                run.Clear();
            }
            run.Add(reading);
        }
        if (run.Count == 0)
        {
            return;
        }
        _runs.Add([.. run]);

        var gaps = new List<Span>();
        if (First.Seconds > MaxSilence)
        {
            gaps.Add(new Span(0, First.Seconds));
        }
        gaps.AddRange(_runs.Zip(_runs.Skip(1), (a, b) => new Span(a[^1].Seconds, b[0].Seconds)));
        if (length - Last.Seconds > MaxSilence)
        {
            gaps.Add(new Span(Last.Seconds, length));
        }
        Gaps = gaps;
    }

    /// <summary>The readings, one list for each stretch without a gap.</summary>
    public IReadOnlyList<IReadOnlyList<CurvePoint>> Runs => _runs;

    /// <summary>Where nothing was read, also at the beginning and the end. Empty if there is no reading at all.</summary>
    public IReadOnlyList<Span> Gaps { get; } = [];

    public bool IsEmpty => _runs.Count == 0;

    public CurvePoint First => _runs[0][0];

    public CurvePoint Last => _runs[^1][^1];

    /// <summary>The gap a time lies in, or null. A time that has a reading of its own is in none.</summary>
    public Span? GapAt(double seconds)
    {
        foreach (var gap in Gaps)
        {
            if ((seconds > gap.From && seconds < gap.To)
                || (gap.From < First.Seconds && seconds < First.Seconds)
                || (gap.To > Last.Seconds && seconds > Last.Seconds))
            {
                return gap;
            }
        }
        return null;
    }

    /// <summary>
    /// The value at a time, or null in a gap. The short moment before the first and after the last reading takes theirs.
    /// </summary>
    public double? At(double seconds)
    {
        if (IsEmpty || GapAt(seconds) is not null)
        {
            return null;
        }
        foreach (var run in _runs)
        {
            if (seconds >= run[0].Seconds && seconds <= run[^1].Seconds)
            {
                return Within(run, seconds);
            }
        }
        return seconds < First.Seconds ? First.Value : Last.Value;
    }

    /// <summary>The part of a line in a stretch of time, with a point of its own at each cut; empty if there is none.</summary>
    public static IReadOnlyList<CurvePoint> Cut(IReadOnlyList<CurvePoint> line, Span time)
    {
        var (from, to) = (Math.Max(line[0].Seconds, time.From), Math.Min(line[^1].Seconds, time.To));
        if (to < from || (to == from && line.Count > 1))
        {
            return [];
        }
        return line.Count == 1 || (from == line[0].Seconds && to == line[^1].Seconds) ? line
            : [new(from, Within(line, from)), .. line.Where(p => p.Seconds > from && p.Seconds < to), new(to, Within(line, to))];
    }

    /// <summary>The value at a time inside <paramref name="run"/>.</summary>
    internal static double Within(IReadOnlyList<CurvePoint> run, double seconds)
    {
        var (low, high) = (0, run.Count - 1);
        while (high - low > 1)
        {
            var middle = (low + high) / 2;
            (low, high) = run[middle].Seconds <= seconds ? (middle, high) : (low, middle);
        }
        var (a, b) = (run[low], run[high]);
        return b.Seconds <= a.Seconds
            ? b.Value
            : a.Value + ((b.Value - a.Value) * Math.Clamp((seconds - a.Seconds) / (b.Seconds - a.Seconds), 0, 1));
    }
}

/// <summary>How the damage per second is counted at each moment.</summary>
/// <param name="Last">Over this many seconds before it; null for all of the fight so far.</param>
internal readonly record struct DpsWay(double? Last)
{
    public const double Fewest = 1, Most = 60, AtFirst = 3;

    public static DpsWay WholeFight { get; } = new(null);
}

/// <summary>Damage per second from the total. Each moment counts what came before it, or as much of that as was read.</summary>
internal static class DamagePerSecond
{
    /// <summary>Less than this many seconds give no rate.</summary>
    public const double MinRead = 1;

    private const double Step = 0.25;

    /// <summary>One line for each stretch of the total without a gap.</summary>
    /// <param name="phase">Only in this part of the fight, and counted as if it began there.</param>
    /// <param name="skipped">Times that don't count, in order.</param>
    public static IReadOnlyList<IReadOnlyList<CurvePoint>> Lines(ReadCurve total, DpsWay way, Span? phase = null, IReadOnlyList<Span>? skipped = null)
    {
        var lines = new List<IReadOnlyList<CurvePoint>>();
        foreach (var run in total.Runs)
        {
            var line = new List<CurvePoint>();
            var (from, to) = (Math.Max(run[0].Seconds, phase?.From ?? 0), Math.Min(run[^1].Seconds, phase?.To ?? double.MaxValue));
            if (to < from)
            {
                continue;
            }
            for (var at = Math.Max(from, Start(total, run, way, phase).Seconds + MinRead); at < to; at += Step)
            {
                Add(at);
            }
            Add(to);
            if (line.Count > 0)
            {
                lines.Add(line);
            }

            void Add(double at)
            {
                if (Rate(total, run, at, way, phase, skipped) is { } rate)
                {
                    line.Add(new CurvePoint(at, rate));
                }
            }
        }
        return lines;
    }

    /// <summary>Null where the total wasn't read, or not for long enough.</summary>
    public static double? At(ReadCurve total, double seconds, DpsWay way, Span? phase = null, IReadOnlyList<Span>? skipped = null) =>
        total.Runs.FirstOrDefault(r => seconds >= r[0].Seconds && seconds <= r[^1].Seconds) is { } run ? Rate(total, run, seconds, way, phase, skipped) : null;

    /// <summary>
    /// Where the damage of a phase, or of the whole fight, is counted from: the time and the total then. A phase that began
    /// while the total wasn't read counts from the first reading in it: what was done before that isn't known.
    /// </summary>
    public static CurvePoint CountedFrom(ReadCurve total, Span? phase)
    {
        if (phase is { From: > 0 } p)
        {
            return total.At(p.From) is { } value ? new(p.From, value)
                : total.GapAt(p.From)!.Value.To is var end && total.At(end) is { } after ? new(end, after) : new(p.From, total.Last.Value);
        }
        // Each reading is a full total, so it counts from the start of the fight, but a late first total of 0 may be where
        // the counting began.
        return new(total.First.Value > 0 || total.GapAt(0) is null ? 0 : total.First.Seconds, 0);
    }

    // The last seconds are never counted over a gap: nobody knows when in it the damage was done.
    private static CurvePoint Start(ReadCurve total, IReadOnlyList<CurvePoint> run, DpsWay way, Span? phase) =>
        way.Last is not null ? new(Math.Max(run[0].Seconds, phase?.From ?? 0), 0) : CountedFrom(total, phase);

    private static double? Rate(ReadCurve total, IReadOnlyList<CurvePoint> run, double at, DpsWay way, Span? phase, IReadOnlyList<Span>? skipped)
    {
        var start = Start(total, run, way, phase);
        if (Counted(start.Seconds) < MinRead - 1e-9)
        {
            return null;
        }
        if (way.Last is not { } last)
        {
            return (ReadCurve.Within(run, at) - start.Value) / Counted(start.Seconds);
        }
        var from = at - Math.Max(MinRead, last);
        foreach (var time in (skipped ?? []).Reverse().Where(s => s.From < at))
        {
            var end = Math.Min(time.To, at);
            from -= from < end ? end - time.From : 0; // so many counted seconds further back
        }
        from = Math.Max(start.Seconds, from);
        return (ReadCurve.Within(run, at) - ReadCurve.Within(run, from)) / Counted(from);

        double Counted(double since) => at - since - (skipped?.Sum(s => s.Overlap(new Span(since, at))) ?? 0);
    }
}
