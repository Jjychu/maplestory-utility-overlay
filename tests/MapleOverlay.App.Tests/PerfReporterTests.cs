using System.Diagnostics;
using System.IO;
using System.Windows.Threading;
using MapleOverlay.App.Diagnostics;
using MapleOverlay.Core.Diagnostics;

namespace MapleOverlay.App.Tests;

[Collection("PerfProbe")]
public class PerfReporterTests
{
    [Fact]
    public void Is_off_unless_the_variable_or_the_flag_file_asks_for_it()
    {
        var dir = Path.Combine(Path.GetTempPath(), "perf-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            Assert.Equal(Environment.GetEnvironmentVariable(PerfReporter.Variable) == "1", PerfReporter.IsRequested(dir));
            if (Environment.GetEnvironmentVariable(PerfReporter.Variable) != "1")
            {
                File.WriteAllText(Path.Combine(dir, PerfReporter.FlagFile), "");
                Assert.True(PerfReporter.IsRequested(dir));
            }
        }
        finally
        {
            Directory.Delete(dir, true);
        }
    }

    [Fact]
    public void Writes_process_cpu_thread_and_part_lines_to_the_trace()
    {
        var dir = Path.Combine(Path.GetTempPath(), "perf-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        File.WriteAllText(Path.Combine(dir, PerfReporter.FlagFile), "");
        var listener = new LinesListener();
        Trace.Listeners.Add(listener);
        try
        {
            StaThread.Run(() =>
            {
                using var reporter = PerfReporter.StartIfRequested(dir, Dispatcher.CurrentDispatcher)!;
                Assert.True(PerfProbe.Enabled);
                PerfProbe.Record("detector buff-bar", TimeSpan.TicksPerMillisecond * 3);
                Thread.Sleep(50);
                reporter.Report();
            });
            Assert.False(PerfProbe.Enabled); // disposed
            var lines = listener.Lines.Where(l => l.Contains("Profile", StringComparison.Ordinal)).ToList();
            Assert.Contains(lines, l => l.Contains("process CPU", StringComparison.Ordinal) && l.Contains("GC gen0/1/2", StringComparison.Ordinal));
            Assert.Contains(lines, l => l.Contains("detector buff-bar n=1 mean 3.00", StringComparison.Ordinal));
        }
        finally
        {
            Trace.Listeners.Remove(listener);
            PerfProbe.Reset();
            Directory.Delete(dir, true);
        }
    }

    private sealed class LinesListener : TraceListener
    {
        public List<string> Lines { get; } = [];

        public override void Write(string? message) => WriteLine(message);

        public override void WriteLine(string? message)
        {
            lock (Lines)
            {
                Lines.Add(message ?? "");
            }
        }

        public override void TraceEvent(TraceEventCache? c, string source, TraceEventType t, int id, string? message) => WriteLine(message);

        public override void TraceEvent(TraceEventCache? c, string source, TraceEventType t, int id, string? format, params object?[]? args) =>
            WriteLine(args is null || format is null ? format : string.Format(format, args));
    }
}
