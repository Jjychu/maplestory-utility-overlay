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

/// <summary>Damage per second from the total: at each moment the average of the 3 s around it, or of what was read of them.</summary>
internal static class DamagePerSecond
{
    public const double Average = 3;

    /// <summary>A stretch read for a shorter time than this gives no rate.</summary>
    public const double MinRun = 1;

    private const double Step = 0.25;

    /// <summary>One line for each stretch of the total without a gap.</summary>
    public static IReadOnlyList<IReadOnlyList<CurvePoint>> Lines(ReadCurve total)
    {
        var lines = new List<IReadOnlyList<CurvePoint>>();
        foreach (var run in total.Runs.Where(IsLongEnough))
        {
            var line = new List<CurvePoint>();
            for (var at = run[0].Seconds; at < run[^1].Seconds; at += Step)
            {
                line.Add(new CurvePoint(at, Rate(run, at)));
            }
            line.Add(new CurvePoint(run[^1].Seconds, Rate(run, run[^1].Seconds)));
            lines.Add(line);
        }
        return lines;
    }

    /// <summary>Null where the total wasn't read.</summary>
    public static double? At(ReadCurve total, double seconds) =>
        total.Runs.FirstOrDefault(r => IsLongEnough(r) && seconds >= r[0].Seconds && seconds <= r[^1].Seconds) is { } run
            ? Rate(run, seconds) : null;

    private static bool IsLongEnough(IReadOnlyList<CurvePoint> run) => run[^1].Seconds - run[0].Seconds >= MinRun;

    private static double Rate(IReadOnlyList<CurvePoint> run, double at)
    {
        var from = Math.Max(run[0].Seconds, at - (Average / 2));
        var to = Math.Min(run[^1].Seconds, at + (Average / 2));
        return (ReadCurve.Within(run, to) - ReadCurve.Within(run, from)) / (to - from);
    }
}
