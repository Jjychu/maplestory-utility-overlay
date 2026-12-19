using System.Diagnostics;
using System.Windows.Threading;
using MapleOverlay.App.Alerts;
using MapleOverlay.App.Overlay;
using MapleOverlay.Core;
using MapleOverlay.Core.Alerts;
using MapleOverlay.Core.Diagnostics;
using MapleOverlay.TestSupport;
using Xunit.Abstractions;

namespace MapleOverlay.App.Tests.Alerts;

/// <summary>
/// What starting and showing glows costs this process: the UI-thread time to build each glow, then the process's CPU
/// while they animate against idle, with the game area at 2560x1440. Opt-in (it shows real click-through windows for a few
/// seconds) and only meaningful in Release:
/// <c>MAPLEOVERLAY_BENCH=1 dotnet test tests/MapleOverlay.App.Tests -c Release --filter "FullyQualifiedName~GlowCostBenchmark" --logger "console;verbosity=detailed"</c>.
/// </summary>
public class GlowCostBenchmark(ITestOutputHelper output)
{
    private static bool Enabled => Environment.GetEnvironmentVariable("MAPLEOVERLAY_BENCH") == "1";

    [Fact]
    public void Starting_four_glows_and_a_screen_glow()
    {
        if (!Enabled)
        {
            return;
        }
        StaThread.Run(() =>
        {
            var dispatcher = Dispatcher.CurrentDispatcher;
            var settings = new InMemorySettingsSection(AlertSettings.SectionKey);
            var flash = new FlashService(settings, () => new PixelRect(0, 0, 2560, 1440), dispatcher);
            PerfProbe.Reset();
            PerfProbe.Enabled = true;
            try
            {
                Pump(dispatcher, 1000); // warm up WPF
                var idle = Cpu(() => Pump(dispatcher, 2000));
                output.WriteLine($"idle (a message pump, no windows): {idle:F1}% of one core");

                foreach (var style in new GlowStyle?[] { null, GlowStyle.SoftGlow, GlowStyle.Radiate, GlowStyle.Orbit, GlowStyle.RadiateSquarePulse })
                {
                    var before = PerfProbe.Drain();
                    var cpu = Cpu(() =>
                    {
                        for (var i = 0; i < 4; i++)
                        {
                            flash.Flash(new ClientRect(1500 + i * 70, 1300, 56, 56), new AlertColor(255, 200, 0), style, $"skill-{i}", TimeSpan.FromSeconds(3));
                        }
                        Pump(dispatcher, 3500);
                    });
                    var drained = PerfProbe.Drain();
                    var start = drained.FirstOrDefault(p => p.Part == "glow.start");
                    var windowPart = drained.FirstOrDefault(p => p.Part == "glow.window-create-show");
                    var visualPart = drained.FirstOrDefault(p => p.Part == "glow.build-visual");
                    output.WriteLine($"   of which window create+show mean {windowPart.MeanMs:F1} ms, building the visual mean {visualPart.MeanMs:F1} ms");
                    output.WriteLine(
                        $"4 glows, style {style?.ToString() ?? "(settings default)"}, 3 s: process {cpu:F1}% of one core while up (idle was {idle:F1}%); "
                        + $"building one glow on the UI thread: mean {start.MeanMs:F1} ms, max {start.MaxMs:F1} ms");
                }

                var screenCpu = Cpu(() =>
                {
                    flash.FlashBorder(new AlertColor(255, 0, 0), 1, TimeSpan.FromSeconds(3));
                    Pump(dispatcher, 3500);
                });
                var screen = PerfProbe.Drain().FirstOrDefault(p => p.Part == "screen-glow.start");
                output.WriteLine($"one screen glow 2560x1440, 3 s: process {screenCpu:F1}% of one core; building it: {screen.MaxMs:F1} ms");
            }
            finally
            {
                PerfProbe.Enabled = false;
                PerfProbe.Reset();
            }
        });
    }

    private static double Cpu(Action action)
    {
        using var process = Process.GetCurrentProcess();
        var before = process.TotalProcessorTime;
        var watch = Stopwatch.StartNew();
        action();
        process.Refresh();
        return (process.TotalProcessorTime - before).TotalSeconds / watch.Elapsed.TotalSeconds * 100;
    }

    private static void Pump(Dispatcher dispatcher, int milliseconds)
    {
        var frame = new DispatcherFrame();
        var timer = new DispatcherTimer(DispatcherPriority.Normal, dispatcher) { Interval = TimeSpan.FromMilliseconds(milliseconds) };
        timer.Tick += (_, _) =>
        {
            timer.Stop();
            frame.Continue = false;
        };
        timer.Start();
        Dispatcher.PushFrame(frame);
    }
}
