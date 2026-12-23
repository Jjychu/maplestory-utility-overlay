using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using MapleOverlay.Core;
using MapleOverlay.Core.Detection;
using Xunit.Abstractions;

namespace MapleOverlay.Capture.Tests;

/// <summary>
/// Measures how old the picture in a delivered frame is, with a window whose colour is the time it was drawn at.
/// Opt-in like <see cref="LiveCaptureTests"/>. The window belongs to another process, so this process's CPU is the
/// capture's own. The age includes the window's own drawing and Windows composing it (a refresh or two).
/// </summary>
public class LiveFrameAgeTests(ITestOutputHelper output)
{
    private static readonly TimeSpan WarmUp = TimeSpan.FromSeconds(1.5);
    private static readonly TimeSpan Measure = TimeSpan.FromSeconds(8);

    /// <param name="framesPerSecond">The capture rate asked for.</param>
    /// <param name="drawEveryMs">0: the window draws at every screen refresh; otherwise at most once in this many ms.</param>
    [LiveTheory("MAPLEOVERLAY_LIVE_CAPTURE")]
    [InlineData(8, 0)]
    [InlineData(15, 0)]
    [InlineData(30, 0)]
    [InlineData(60, 0)]
    [InlineData(15, 33)]
    [InlineData(15, 200)]
    public void Frames_are_fresh_and_stamped_with_when_they_were_captured(double framesPerSecond, int drawEveryMs)
    {
        using var window = ClockWindow.Show(drawEveryMs);
        var windows = new Win32WindowSystem();
        var clock = new SystemClock();
        using var source = new WindowsGraphicsCaptureSource(new FixedTracker(window.Handle, windows), windows, clock);
        using var service = new CaptureService(source, framesPerSecond);
        var ages = new List<double>();
        var stampErrors = new List<double>();
        var stamps = new List<TimeSpan>();
        var future = 0;
        var gate = new object();
        service.FrameCaptured += (_, frame) =>
        {
            var age = ClockWindow.AgeOf(frame);
            var now = clock.Now;
            lock (gate)
            {
                ages.Add(age);
                stampErrors.Add(age - (now - frame.Timestamp).TotalMilliseconds);
                stamps.Add(frame.Timestamp);
                future += frame.Timestamp > now ? 1 : 0;
            }
        };
        service.CaptureFailed += (_, ex) => output.WriteLine($"capture error: {ex}");

        service.Start();
        Thread.Sleep(WarmUp);
        lock (gate)
        {
            ages.Clear();
            stampErrors.Clear();
            stamps.Clear();
        }
        using var process = Process.GetCurrentProcess();
        var cpu = process.TotalProcessorTime;
        var cycles = Cycles(process);
        var timer = Stopwatch.StartNew();
        Thread.Sleep(Measure);
        var seconds = timer.Elapsed.TotalSeconds;
        process.Refresh();
        cpu = process.TotalProcessorTime - cpu;
        cycles = Cycles(process) - cycles;
        service.Stop();

        Assert.NotEmpty(ages);
        output.WriteLine(
            $"asked {framesPerSecond}/s, window draws {(drawEveryMs == 0 ? "every refresh" : $"every {drawEveryMs} ms")}: "
            + $"{ages.Count / seconds:F1} frames/s, age median {Percentile(ages, 0.5):F0} p95 {Percentile(ages, 0.95):F0} ms, "
            + $"drawn-to-timestamp median {Percentile(stampErrors, 0.5):F0} ms, "
            + $"CPU {cpu.TotalMilliseconds / seconds / 10:F2}% of a core, {cycles / seconds / 1e6:F0} Mcycles/s");

        Assert.Equal(0, future);
        Assert.Equal(stamps.Order(), stamps);
        if (drawEveryMs == 0)
        {
            Assert.InRange(Percentile(ages, 0.5), 0, 45);
            Assert.InRange(Percentile(stampErrors, 0.5), -5, 45);
        }
    }

    private static double Percentile(List<double> values, double p) => values.Order().ElementAt((int)(p * (values.Count - 1)));

    private static double Cycles(Process process) => QueryProcessCycleTime(process.Handle, out var cycles) ? cycles : double.NaN;

    [DllImport("kernel32.dll")]
    private static extern bool QueryProcessCycleTime(nint process, out ulong cycles);

    private sealed class FixedTracker(nint handle, IWindowSystem windows) : IGameWindowTracker
    {
        public GameWindowInfo? Current => new(handle, 0, windows.GetClientBounds(handle) ?? default, IsMinimized: false);

        public event EventHandler<GameWindowChangedEventArgs>? Changed
        {
            add { }
            remove { }
        }
    }

    /// <summary>
    /// A window in a PowerShell process, filled with the low 24 bits of the performance counter's milliseconds (the
    /// counter is the same in every process).
    /// </summary>
    private sealed class ClockWindow : IDisposable
    {
        private const string Script = """
            $ErrorActionPreference = 'Stop'
            Add-Type -ReferencedAssemblies System.Windows.Forms, System.Drawing -TypeDefinition @'
            using System; using System.Diagnostics; using System.Drawing; using System.Runtime.InteropServices; using System.Windows.Forms;
            public static class ClockWindow {
                [DllImport("dwmapi.dll")] static extern int DwmFlush();
                public static void Run(int every) {
                    Process.GetCurrentProcess().PriorityClass = ProcessPriorityClass.High; // draws on time on a busy machine
                    var f = new Form { Text = "MapleOverlay frame age test", FormBorderStyle = FormBorderStyle.None, ShowInTaskbar = false,
                        StartPosition = FormStartPosition.Manual, Bounds = new Rectangle(60, 60, 1280, 720), TopMost = true };
                    f.Show();
                    Console.WriteLine("HWND " + f.Handle.ToInt64());
                    long last = 0;
                    using (var g = f.CreateGraphics()) {
                        while (!f.IsDisposed) {
                            Application.DoEvents();
                            long ms = Stopwatch.GetTimestamp() * 1000 / Stopwatch.Frequency;
                            if (ms - last >= every) {
                                last = ms;
                                g.Clear(Color.FromArgb((byte)(ms >> 16), (byte)(ms >> 8), (byte)ms));
                                g.Flush();
                            }
                            DwmFlush(); // until the next screen refresh
                        }
                    }
                }
            }
            '@
            [ClockWindow]::Run(__EVERY__)
            """;

        private readonly Process _process;

        private ClockWindow(Process process, nint handle)
        {
            _process = process;
            Handle = handle;
        }

        public nint Handle { get; }

        public static ClockWindow Show(int drawEveryMs)
        {
            var script = Script.Replace("__EVERY__", drawEveryMs.ToString(), StringComparison.Ordinal);
            var process = Process.Start(new ProcessStartInfo("powershell.exe")
            {
                ArgumentList = { "-NoProfile", "-Sta", "-EncodedCommand", Convert.ToBase64String(Encoding.Unicode.GetBytes(script)) },
                RedirectStandardOutput = true,
                UseShellExecute = false,
                CreateNoWindow = true,
            })!;
            while (process.StandardOutput.ReadLine() is { } line)
            {
                if (line.StartsWith("HWND ", StringComparison.Ordinal))
                {
                    Thread.Sleep(500); // let it paint
                    return new ClockWindow(process, nint.Parse(line[5..]));
                }
            }
            throw new InvalidOperationException("The test window didn't open.");
        }

        /// <summary>How long ago the picture in the frame was drawn, in milliseconds.</summary>
        public static double AgeOf(CapturedFrame frame)
        {
            var at = frame.Stride * (frame.Height / 2) + frame.Width / 2 * CapturedFrame.BytesPerPixel;
            var pixel = frame.Pixels.Span.Slice(at, 3);
            var drawn = pixel[0] | (pixel[1] << 8) | (pixel[2] << 16);
            var now = Stopwatch.GetTimestamp() * 1000 / Stopwatch.Frequency;
            return (now - drawn) & 0xFFFFFF;
        }

        public void Dispose()
        {
            _process.Kill();
            _process.Dispose();
        }
    }
}
