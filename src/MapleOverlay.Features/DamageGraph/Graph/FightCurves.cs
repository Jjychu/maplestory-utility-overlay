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
    public const double Fewest = 1, Most = 60, AtFirst = 5;

    public static DpsWay WholeFight { get; } = new(null);
}

/// <summary>Damage per second from the total. Each moment counts what came before it, or as much of that as was read.</summary>
internal static class DamagePerSecond
{
    /// <summary>Less than this many seconds give no rate.</summary>
    public const double MinRead = 1;

    private const double Step = 0.25;

    /// <summary>One line for each stretch of the total without a gap.</summary>
    public static IReadOnlyList<IReadOnlyList<CurvePoint>> Lines(ReadCurve total, DpsWay way)
    {
        var lines = new List<IReadOnlyList<CurvePoint>>();
        foreach (var run in total.Runs)
        {
            var line = new List<CurvePoint>();
            for (var at = Math.Max(run[0].Seconds, Start(total, run, way) + MinRead); at < run[^1].Seconds; at += Step)
            {
                Add(at);
            }
            Add(run[^1].Seconds);
            if (line.Count > 0)
            {
                lines.Add(line);
            }

            void Add(double at)
            {
                if (Rate(total, run, at, way) is { } rate)
                {
                    line.Add(new CurvePoint(at, rate));
                }
            }
        }
        return lines;
    }

    /// <summary>Null where the total wasn't read, or not for long enough.</summary>
    public static double? At(ReadCurve total, double seconds, DpsWay way) =>
        total.Runs.FirstOrDefault(r => seconds >= r[0].Seconds && seconds <= r[^1].Seconds) is { } run ? Rate(total, run, seconds, way) : null;

    // The last seconds are never counted over a gap: nobody knows when in it the damage was done. The whole fight's are, as
    // each reading is a full total. It counts from the start of the fight, but a late first total of 0 may be where the
    // counting began.
    private static double Start(ReadCurve total, IReadOnlyList<CurvePoint> run, DpsWay way) =>
        way.Last is not null ? run[0].Seconds : total.First.Value > 0 || total.GapAt(0) is null ? 0 : total.First.Seconds;

    private static double? Rate(ReadCurve total, IReadOnlyList<CurvePoint> run, double at, DpsWay way)
    {
        var start = Start(total, run, way);
        if (at - start < MinRead - 1e-9)
        {
            return null;
        }
        if (way.Last is not { } last)
        {
            return ReadCurve.Within(run, at) / (at - start);
        }
        var from = Math.Max(start, at - Math.Max(MinRead, last));
        return (ReadCurve.Within(run, at) - ReadCurve.Within(run, from)) / (at - from);
    }
}
