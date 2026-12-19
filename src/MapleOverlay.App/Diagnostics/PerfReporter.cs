using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Threading;
using MapleOverlay.Core.Diagnostics;

namespace MapleOverlay.App.Diagnostics;

/// <summary>
/// Opt-in profile of where the app's time goes, written to <c>log.txt</c> every <see cref="IntervalSeconds"/> seconds as
/// "Profile" lines: the process's CPU (and by thread), garbage collections and allocations, how busy the UI thread was
/// by dispatcher priority, how many frames WPF drew, and each timed part's mean, 95th percentile and maximum (the grab,
/// each detector, event delivery, glows, banners). Turned on by the <see cref="Variable"/> environment variable set to 1
/// or by a file named <see cref="FlagFile"/> in the settings folder (the copy that restarts itself as administrator
/// doesn't always get a variable set in a terminal, a file it does). Holds only names, durations and CPU numbers.
/// </summary>
internal sealed class PerfReporter : IDisposable
{
    public const string Variable = "MAPLEOVERLAY_PROFILE";
    public const string FlagFile = "profile.on";
    public const int IntervalSeconds = 10;

    private readonly Process _process = Process.GetCurrentProcess();
    private readonly Dictionary<int, TimeSpan> _threadCpu = [];
    private readonly object _gate = new();
    private Timer? _timer;
    private TimeSpan _lastCpu;
    private long _lastTimestamp;
    private int[] _lastGc = new int[3];
    private long _lastAllocated;
    private long _renderFrames;
    private long _opStart;
    private Dispatcher? _dispatcher;

    /// <summary>Whether profiling is asked for, by the variable or the flag file in <paramref name="directory"/>.</summary>
    public static bool IsRequested(string directory) =>
        Environment.GetEnvironmentVariable(Variable) == "1" || File.Exists(Path.Combine(directory, FlagFile));

    /// <summary>Starts profiling when asked for. Call on the UI thread. Returns null when it isn't asked for.</summary>
    public static PerfReporter? StartIfRequested(string directory, Dispatcher dispatcher)
    {
        if (!IsRequested(directory))
        {
            return null;
        }
        var reporter = new PerfReporter();
        reporter.Start(dispatcher);
        return reporter;
    }

    private void Start(Dispatcher dispatcher)
    {
        PerfProbe.Reset();
        PerfProbe.Enabled = true;
        PerfProbe.NameThread("UI");
        _dispatcher = dispatcher;
        dispatcher.Hooks.OperationStarted += OnOperationStarted;
        dispatcher.Hooks.OperationCompleted += OnOperationCompleted;
        CompositionTarget.Rendering += OnRendering;
        _lastCpu = _process.TotalProcessorTime;
        _lastTimestamp = Stopwatch.GetTimestamp();
        _lastGc = [GC.CollectionCount(0), GC.CollectionCount(1), GC.CollectionCount(2)];
        _lastAllocated = GC.GetTotalAllocatedBytes();
        Trace.TraceInformation(
            $"Profile: on, a summary every {IntervalSeconds} s ({Environment.ProcessorCount} logical processors, "
            + $"{(Environment.Is64BitProcess ? "64" : "32")}-bit, GC {(System.Runtime.GCSettings.IsServerGC ? "server" : "workstation")})");
        _timer = new Timer(_ => Report(), null, TimeSpan.FromSeconds(IntervalSeconds), TimeSpan.FromSeconds(IntervalSeconds));
    }

    // The dispatcher's own operations (layout, render, animation ticks, input, event delivery...) by priority: how busy the UI thread was.
    private void OnOperationStarted(object? sender, DispatcherHookEventArgs e) => _opStart = Stopwatch.GetTimestamp();

    private void OnOperationCompleted(object? sender, DispatcherHookEventArgs e)
    {
        if (_opStart != 0)
        {
            PerfProbe.Record("ui.op " + e.Operation.Priority, Stopwatch.GetElapsedTime(_opStart).Ticks);
            _opStart = 0;
        }
    }

    private void OnRendering(object? sender, EventArgs e) => Interlocked.Increment(ref _renderFrames);

    internal void Report()
    {
        try
        {
            var lines = new List<string>();
            lock (_gate)
            {
                Collect(lines);
            }
            foreach (var line in lines)
            {
                Trace.TraceInformation(line);
            }
        }
        catch (Exception ex)
        {
            Trace.TraceWarning($"Profile failed: {ex.Message}");
        }
    }

    private void Collect(List<string> lines)
    {
        var inv = CultureInfo.InvariantCulture;
        _process.Refresh();
        var now = Stopwatch.GetTimestamp();
        var seconds = Stopwatch.GetElapsedTime(_lastTimestamp, now).TotalSeconds;
        _lastTimestamp = now;
        var cpu = _process.TotalProcessorTime;
        var cpuShare = (cpu - _lastCpu).TotalSeconds / seconds;
        _lastCpu = cpu;

        var gc = new[] { GC.CollectionCount(0), GC.CollectionCount(1), GC.CollectionCount(2) };
        var allocated = GC.GetTotalAllocatedBytes();
        var frames = Interlocked.Exchange(ref _renderFrames, 0);
        lines.Add(string.Create(inv,
            $"Profile {seconds:0.0} s: process CPU {cpuShare * 100:0.0}% of one core ({cpuShare * 100 / Environment.ProcessorCount:0.00}% of the machine), "
            + $"GC gen0/1/2 {gc[0] - _lastGc[0]}/{gc[1] - _lastGc[1]}/{gc[2] - _lastGc[2]}, allocated {(allocated - _lastAllocated) / 1048576.0:0.0} MB, "
            + $"WPF frames drawn {frames / seconds:0.0}/s, working set {_process.WorkingSet64 / 1048576} MB"));
        _lastGc = gc;
        _lastAllocated = allocated;

        var threads = new List<(string Name, double Share)>();
        var seen = new HashSet<int>();
        foreach (ProcessThread thread in _process.Threads)
        {
            try
            {
                var total = thread.TotalProcessorTime;
                _threadCpu.TryGetValue(thread.Id, out var before);
                _threadCpu[thread.Id] = total;
                seen.Add(thread.Id);
                var share = (total - before).TotalSeconds / seconds;
                if (share >= 0.005)
                {
                    threads.Add((PerfProbe.ThreadName((uint)thread.Id) ?? $"thread {thread.Id}", share));
                }
            }
            catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception)
            {
                // A thread that ended while it was being read.
            }
            finally
            {
                thread.Dispose();
            }
        }
        foreach (var gone in _threadCpu.Keys.Where(id => !seen.Contains(id)).ToList())
        {
            _threadCpu.Remove(gone);
        }
        if (threads.Count > 0)
        {
            lines.Add("Profile CPU by thread (of one core): " + string.Join(", ",
                threads.OrderByDescending(t => t.Share).Take(8).Select(t => string.Create(inv, $"{t.Name} {t.Share * 100:0.0}%"))));
        }

        var parts = PerfProbe.Drain();
        var busy = parts.Where(p => p.Part.StartsWith("ui.op ", StringComparison.Ordinal)).Sum(p => p.TotalMs);
        lines.Add(string.Create(inv, $"Profile UI thread busy in dispatcher operations {busy / (seconds * 10):0.0}% of the time"));
        foreach (var part in parts)
        {
            lines.Add("Profile " + PerfProbe.Describe(part));
        }
    }

    public void Dispose()
    {
        _timer?.Dispose();
        PerfProbe.Enabled = false;
        CompositionTarget.Rendering -= OnRendering;
        if (_dispatcher is { } dispatcher)
        {
            dispatcher.Hooks.OperationStarted -= OnOperationStarted;
            dispatcher.Hooks.OperationCompleted -= OnOperationCompleted;
        }
        _process.Dispose();
    }
}
