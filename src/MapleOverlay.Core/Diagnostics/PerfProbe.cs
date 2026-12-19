using System.Collections.Concurrent;
using System.Diagnostics;
using System.Globalization;

namespace MapleOverlay.Core.Diagnostics;

/// <summary>One part's numbers over a reporting window, in milliseconds.</summary>
public readonly record struct PerfSummary(string Part, int Count, double TotalMs, double MeanMs, double P95Ms, double MaxMs);

/// <summary>
/// Opt-in timing of the parts of the app (the grab, each detector, event delivery, glows, banners...). Off by default:
/// every call is then one boolean read. When on, <see cref="Record"/> stores the sample under the part's name and
/// <see cref="Drain"/> returns each part's count, mean, 95th percentile and maximum since the last drain. Thread-safe.
/// Holds only names and durations, nothing from the screen.
/// </summary>
public static class PerfProbe
{
    /// <summary>Most samples kept per part per window; the rest still count towards count, total and max.</summary>
    internal const int MaxSamples = 4096;

    /// <summary>For tests.</summary>
    public const int MaxSamplesForTests = MaxSamples;

    private static readonly ConcurrentDictionary<string, Part> Parts = new(StringComparer.Ordinal);
    private static volatile bool _enabled;

    public static bool Enabled
    {
        get => _enabled;
        set => _enabled = value;
    }

    /// <summary>Notes that <paramref name="part"/> took <paramref name="ticks"/> (<see cref="TimeSpan"/> ticks, 100 ns).</summary>
    public static void Record(string part, long ticks)
    {
        if (_enabled)
        {
            Parts.GetOrAdd(part, static _ => new Part()).Add(ticks);
        }
    }

    /// <summary>The time since <paramref name="start"/> (from <see cref="Start"/>) goes to <paramref name="part"/>.</summary>
    public static void Stop(string part, long start)
    {
        if (_enabled && start != 0)
        {
            Record(part, Stopwatch.GetElapsedTime(start).Ticks);
        }
    }

    /// <summary>A timestamp to give <see cref="Stop"/>, or 0 (ignored) when profiling is off.</summary>
    public static long Start() => _enabled ? Stopwatch.GetTimestamp() : 0;

    /// <summary>Runs <paramref name="action"/> and times it as <paramref name="part"/>.</summary>
    public static void Time(string part, Action action)
    {
        if (!_enabled)
        {
            action();
            return;
        }
        var start = Stopwatch.GetTimestamp();
        try
        {
            action();
        }
        finally
        {
            Record(part, Stopwatch.GetElapsedTime(start).Ticks);
        }
    }

    /// <summary>Every part that was timed since the last call, slowest total first, and starts the next window.</summary>
    public static IReadOnlyList<PerfSummary> Drain()
    {
        var result = new List<PerfSummary>();
        foreach (var (name, part) in Parts)
        {
            if (part.Drain(name) is { } summary)
            {
                result.Add(summary);
            }
        }
        result.Sort((a, b) => b.TotalMs.CompareTo(a.TotalMs));
        return result;
    }

    private static readonly ConcurrentDictionary<uint, string> ThreadNames = new();

    /// <summary>Names the calling OS thread for the profile's per-thread CPU lines. Does nothing when profiling is off.</summary>
    public static void NameThread(string name)
    {
        if (_enabled && OperatingSystem.IsWindows())
        {
            ThreadNames[GetCurrentThreadId()] = name;
        }
    }

    /// <summary>The name given to an OS thread id with <see cref="NameThread"/>, if any.</summary>
    public static string? ThreadName(uint osThreadId) => ThreadNames.TryGetValue(osThreadId, out var name) ? name : null;

    [System.Runtime.InteropServices.DllImport("kernel32.dll")]
    private static extern uint GetCurrentThreadId();

    [System.Runtime.InteropServices.DllImport("kernel32.dll")]
    private static extern nint GetCurrentThread();

    [System.Runtime.InteropServices.DllImport("kernel32.dll")]
    private static extern bool GetThreadTimes(nint thread, out long created, out long exited, out long kernel, out long user);

    /// <summary>
    /// CPU time the calling thread has used so far (kernel + user, <see cref="TimeSpan"/> ticks), or 0 when profiling is
    /// off. A part's wall time minus its CPU time is time the thread spent waiting or waiting to be scheduled (the GPU,
    /// a busy machine), not work.
    /// </summary>
    public static long ThreadCpuTicks()
    {
        if (!_enabled || !OperatingSystem.IsWindows())
        {
            return 0;
        }
        return GetThreadTimes(GetCurrentThread(), out _, out _, out var kernel, out var user) ? kernel + user : 0;
    }

    /// <summary>
    /// Notes <paramref name="part"/> took <paramref name="wallTicks"/> and, as <c>"part cpu"</c>, how much of it the
    /// thread spent running (the CPU time since <paramref name="cpuStart"/> from <see cref="ThreadCpuTicks"/>).
    /// </summary>
    public static void RecordWithCpu(string part, long wallTicks, long cpuStart)
    {
        if (!_enabled)
        {
            return;
        }
        Record(part, wallTicks);
        if (cpuStart != 0 && ThreadCpuTicks() is var now and > 0)
        {
            Record(part + " cpu", now - cpuStart);
        }
    }

    /// <summary>Forgets everything (tests).</summary>
    public static void Reset()
    {
        Parts.Clear();
        ThreadNames.Clear();
    }

    /// <summary>One line: <c>name n=450 mean 2.10 p95 4.80 max 80.20 ms</c>.</summary>
    public static string Describe(PerfSummary s) => string.Create(
        CultureInfo.InvariantCulture, $"{s.Part} n={s.Count} mean {s.MeanMs:0.00} p95 {s.P95Ms:0.00} max {s.MaxMs:0.00} ms");

    private sealed class Part
    {
        private readonly object _gate = new();
        private long[] _samples = new long[64];
        private int _stored;
        private int _count;
        private long _total;
        private long _max;

        public void Add(long ticks)
        {
            lock (_gate)
            {
                _count++;
                _total += ticks;
                if (ticks > _max)
                {
                    _max = ticks;
                }
                if (_stored < MaxSamples)
                {
                    if (_stored == _samples.Length)
                    {
                        Array.Resize(ref _samples, Math.Min(MaxSamples, _samples.Length * 2));
                    }
                    _samples[_stored++] = ticks;
                }
            }
        }

        public PerfSummary? Drain(string name)
        {
            long[] copy;
            int count;
            long total, max;
            lock (_gate)
            {
                if (_count == 0)
                {
                    return null;
                }
                count = _count;
                total = _total;
                max = _max;
                copy = new long[_stored];
                Array.Copy(_samples, copy, _stored);
                _count = 0;
                _stored = 0;
                _total = 0;
                _max = 0;
            }
            Array.Sort(copy);
            var p95 = copy[Math.Min(copy.Length - 1, (int)Math.Ceiling(copy.Length * 0.95) - 1)];
            return new PerfSummary(name, count, ToMs(total), ToMs(total) / count, ToMs(p95), ToMs(max));
        }

        private static double ToMs(long ticks) => ticks / (double)TimeSpan.TicksPerMillisecond;
    }
}
