using System.Runtime.InteropServices;

namespace MapleOverlay.App.Tests.Alerts;

/// <summary>
/// How busy this process and the desktop compositor (dwm) keep the graphics card's 3D engine, in percent, as Task Manager
/// counts it, and the compositor's CPU in percent of one core. Not a number where Windows has no such counters.
/// </summary>
internal sealed class GpuMeter : IDisposable
{
    private readonly IntPtr _query;
    private readonly IntPtr _counter;
    private readonly IntPtr _cpu;
    private readonly string _own = $"pid_{Environment.ProcessId}_";
    private readonly string[] _compositor = [.. System.Diagnostics.Process.GetProcessesByName("dwm").Select(p => $"pid_{p.Id}_")];

    public GpuMeter()
    {
        if (PdhOpenQuery(IntPtr.Zero, IntPtr.Zero, out _query) != 0
            || PdhAddEnglishCounter(_query, @"\GPU Engine(*engtype_3D)\Utilization Percentage", IntPtr.Zero, out _counter) != 0)
        {
            _counter = IntPtr.Zero;
        }
        if (PdhAddEnglishCounter(_query, @"\Process(dwm*)\% Processor Time", IntPtr.Zero, out _cpu) != 0)
        {
            _cpu = IntPtr.Zero;
        }
    }

    public void Start() => PdhCollectQueryData(_query);

    /// <summary>The use since <see cref="Start"/>.</summary>
    public (double Own, double Compositor, double CompositorCpu) Stop()
    {
        if (PdhCollectQueryData(_query) != 0)
        {
            return (double.NaN, double.NaN, double.NaN);
        }
        var engines = Read(_counter);
        return (Sum(engines, name => name.StartsWith(_own, StringComparison.Ordinal)),
            Sum(engines, name => _compositor.Any(c => name.StartsWith(c, StringComparison.Ordinal))),
            Sum(Read(_cpu), _ => true));
    }

    private static double Sum(List<(string Name, double Value)>? items, Func<string, bool> which) =>
        items is null ? double.NaN : items.Where(i => which(i.Name)).Sum(i => i.Value);

    private static List<(string Name, double Value)>? Read(IntPtr counter)
    {
        uint size = 0;
        if (counter == IntPtr.Zero || PdhGetFormattedCounterArray(counter, FormatDouble | NoCap100, ref size, out _, IntPtr.Zero) != MoreData)
        {
            return null;
        }
        var memory = Marshal.AllocHGlobal((int)size);
        try
        {
            if (PdhGetFormattedCounterArray(counter, FormatDouble | NoCap100, ref size, out var count, memory) != 0)
            {
                return null;
            }
            return [.. Enumerable.Range(0, (int)count).Select(i => Marshal.PtrToStructure<Item>(memory + i * Marshal.SizeOf<Item>()))
                .Where(i => i.Status <= 1) // the others have no valid value
                .Select(i => (Marshal.PtrToStringUni(i.Name) ?? "", i.Value))];
        }
        finally
        {
            Marshal.FreeHGlobal(memory);
        }
    }

    public void Dispose() => PdhCloseQuery(_query);

    private const uint FormatDouble = 0x200, NoCap100 = 0x8000, MoreData = 0x800007D2;

    [StructLayout(LayoutKind.Sequential)]
    private struct Item
    {
        public IntPtr Name;
        public uint Status;
        public double Value;
    }

    [DllImport("pdh.dll")] private static extern uint PdhOpenQuery(IntPtr source, IntPtr user, out IntPtr query);
    [DllImport("pdh.dll", EntryPoint = "PdhAddEnglishCounterW", CharSet = CharSet.Unicode)] private static extern uint PdhAddEnglishCounter(IntPtr query, string path, IntPtr user, out IntPtr counter);
    [DllImport("pdh.dll")] private static extern uint PdhCollectQueryData(IntPtr query);
    [DllImport("pdh.dll", EntryPoint = "PdhGetFormattedCounterArrayW")] private static extern uint PdhGetFormattedCounterArray(IntPtr counter, uint format, ref uint size, out uint count, IntPtr items);
    [DllImport("pdh.dll")] private static extern uint PdhCloseQuery(IntPtr query);
}
