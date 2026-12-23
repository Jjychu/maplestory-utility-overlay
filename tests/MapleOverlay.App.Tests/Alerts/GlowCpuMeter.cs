using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows.Threading;
using MapleOverlay.App.Alerts;

namespace MapleOverlay.App.Tests.Alerts;

/// <summary>CPU used while something was on screen, in percent of one core.</summary>
/// <param name="Process">The whole process.</param>
/// <param name="Ui">The thread that owns the windows.</param>
/// <param name="Render">WPF's render thread (the threads whose code starts in WPF's graphics library).</param>
/// <param name="Pictures">How many new pictures of its windows WPF gave Windows a second.</param>
/// <param name="Pixels">How many million pixels of them changed, a second.</param>
/// <param name="Strengths">How many times a second the strength of a glow shown as a still picture changed.</param>
/// <param name="Compositor">The desktop compositor's process, which puts the windows on screen; not a number when Windows doesn't let it be read.</param>
/// <param name="Passes">How many times a second the UI thread handed WPF a frame to draw.</param>
internal readonly record struct GlowCpu(double Process, double Ui, double Render, double Compositor, double Passes, double Pictures, double Pixels, double Strengths);

/// <summary>
/// Measures the CPU of this process and its threads over a stretch of time. It counts processor cycles instead of the
/// system's thread times, which move in steps of 15.6 ms: too coarse for a second or two of a glow.
/// </summary>
internal sealed class GlowCpuMeter : IDisposable
{
    private readonly Dispatcher _dispatcher;
    private readonly double _cyclesPerSecond;
    private readonly uint _uiThread = GetCurrentThreadId();
    private readonly HashSet<uint> _renderThreads = [];
    private readonly HashSet<uint> _otherThreads = [];
    private readonly IntPtr _compositor;
    private long _passes;

    public GlowCpuMeter(Dispatcher dispatcher)
    {
        _dispatcher = dispatcher;
        _cyclesPerSecond = Calibrate();
        dispatcher.Hooks.OperationCompleted += OnOperation;
        foreach (var process in System.Diagnostics.Process.GetProcessesByName("dwm"))
        {
            using (process)
            {
                _compositor = OpenProcess(QueryLimited, false, (uint)process.Id);
            }
        }
    }

    public GlowCpu Measure(int milliseconds)
    {
        var threads = Threads();
        var compositorBefore = CompositorTime();
        QueryProcessCycleTime(GetCurrentProcess(), out var processBefore);
        _passes = 0;
        var strengthsBefore = StillGlowWindow.StrengthChanges;
        var counted = LayeredPresentCounter.TryStart();
        var (picturesBefore, pixelsBefore) = (LayeredPresentCounter.Count, LayeredPresentCounter.Pixels);
        var watch = Stopwatch.StartNew();
        Pump(milliseconds);
        var seconds = watch.Elapsed.TotalSeconds;
        QueryProcessCycleTime(GetCurrentProcess(), out var processAfter);
        var compositorAfter = CompositorTime();
        double ui = 0, render = 0;
        foreach (var (id, after) in Threads())
        {
            var used = Share(after - threads.GetValueOrDefault(id), seconds);
            if (id == _uiThread)
            {
                ui += used;
            }
            else if (_renderThreads.Contains(id))
            {
                render += used;
            }
        }
        return new GlowCpu(
            Share(processAfter - processBefore, seconds), ui, render,
            _compositor == IntPtr.Zero ? double.NaN : (compositorAfter - compositorBefore) / 1e7 / seconds * 100, _passes / seconds,
            counted ? (LayeredPresentCounter.Count - picturesBefore) / seconds : double.NaN,
            counted ? (LayeredPresentCounter.Pixels - pixelsBefore) / 1e6 / seconds : double.NaN,
            (StillGlowWindow.StrengthChanges - strengthsBefore) / seconds);
    }

    /// <summary>Runs the message loop for <paramref name="milliseconds"/>.</summary>
    public void Pump(int milliseconds)
    {
        var frame = new DispatcherFrame();
        var timer = new DispatcherTimer(DispatcherPriority.Normal, _dispatcher) { Interval = TimeSpan.FromMilliseconds(milliseconds) };
        timer.Tick += (_, _) =>
        {
            timer.Stop();
            frame.Continue = false;
        };
        timer.Start();
        Dispatcher.PushFrame(frame);
    }

    public void Dispose()
    {
        _dispatcher.Hooks.OperationCompleted -= OnOperation;
        if (_compositor != IntPtr.Zero)
        {
            CloseHandle(_compositor);
        }
    }

    private double Share(ulong cycles, double seconds) => cycles / _cyclesPerSecond / seconds * 100;

    private void OnOperation(object? sender, DispatcherHookEventArgs e)
    {
        if (e.Operation.Priority == DispatcherPriority.Render)
        {
            _passes++;
        }
    }

    /// <summary>How many cycles a thread that is always running gets a second: the most seen in a few short busy loops, since others may interrupt one.</summary>
    private static double Calibrate()
    {
        double best = 0;
        for (var i = 0; i < 10; i++)
        {
            QueryThreadCycleTime(GetCurrentThread(), out var before);
            var watch = Stopwatch.StartNew();
            while (watch.ElapsedMilliseconds < 10)
            {
            }
            QueryThreadCycleTime(GetCurrentThread(), out var after);
            best = Math.Max(best, (after - before) / watch.Elapsed.TotalSeconds);
        }
        return best;
    }

    private Dictionary<uint, ulong> Threads()
    {
        var found = new Dictionary<uint, ulong>();
        using var process = System.Diagnostics.Process.GetCurrentProcess();
        foreach (ProcessThread thread in process.Threads)
        {
            var id = (uint)thread.Id;
            thread.Dispose();
            var handle = OpenThread(QueryInformation, false, id);
            if (handle == IntPtr.Zero)
            {
                continue;
            }
            if (QueryThreadCycleTime(handle, out var cycles))
            {
                found[id] = cycles;
            }
            if (!_renderThreads.Contains(id) && !_otherThreads.Contains(id))
            {
                (StartsInWpfGraphics(process, handle) ? _renderThreads : _otherThreads).Add(id);
            }
            CloseHandle(handle);
        }
        return found;
    }

    private static bool StartsInWpfGraphics(Process process, IntPtr thread)
    {
        if (NtQueryInformationThread(thread, Win32StartAddress, out var start, IntPtr.Size, IntPtr.Zero) != 0)
        {
            return false;
        }
        foreach (ProcessModule module in process.Modules)
        {
            using (module)
            {
                if (module.ModuleName.StartsWith("wpfgfx", StringComparison.OrdinalIgnoreCase)
                    && start >= module.BaseAddress && start < module.BaseAddress + module.ModuleMemorySize)
                {
                    return true;
                }
            }
        }
        return false;
    }

    private long CompositorTime() =>
        _compositor != IntPtr.Zero && GetProcessTimes(_compositor, out _, out _, out var kernel, out var user) ? kernel + user : 0;

    private const uint QueryInformation = 0x0040, QueryLimited = 0x1000;
    private const int Win32StartAddress = 9;

    [DllImport("kernel32.dll")] private static extern IntPtr GetCurrentProcess();
    [DllImport("kernel32.dll")] private static extern IntPtr GetCurrentThread();
    [DllImport("kernel32.dll")] private static extern uint GetCurrentThreadId();
    [DllImport("kernel32.dll")] private static extern IntPtr OpenThread(uint access, bool inherit, uint id);
    [DllImport("kernel32.dll")] private static extern IntPtr OpenProcess(uint access, bool inherit, uint id);
    [DllImport("kernel32.dll")] private static extern bool CloseHandle(IntPtr handle);
    [DllImport("kernel32.dll")] private static extern bool QueryThreadCycleTime(IntPtr thread, out ulong cycles);
    [DllImport("kernel32.dll")] private static extern bool QueryProcessCycleTime(IntPtr process, out ulong cycles);
    [DllImport("kernel32.dll")] private static extern bool GetProcessTimes(IntPtr process, out long created, out long exited, out long kernel, out long user);
    [DllImport("ntdll.dll")] private static extern int NtQueryInformationThread(IntPtr thread, int kind, out IntPtr value, int size, IntPtr returned);
}
