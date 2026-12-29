using System.Diagnostics;
using MapleOverlay.Vision.BattleAnalysis;
using MapleOverlay.Vision.Tests.Quickslot;
using Xunit.Abstractions;

namespace MapleOverlay.Vision.Tests.BattleAnalysis;

/// <summary>
/// Milliseconds for one search of a whole frame and for one look at a known panel. Opt-in, and only meaningful in Release:
/// <c>MAPLEOVERLAY_BENCH=1 dotnet test tests/MapleOverlay.Vision.Tests -c Release --filter "FullyQualifiedName~BattleAnalysisBenchmark" --logger "console;verbosity=detailed"</c>.
/// </summary>
public class BattleAnalysisBenchmark(ITestOutputHelper output)
{
    [Fact]
    public void Cost()
    {
        if (Environment.GetEnvironmentVariable("MAPLEOVERLAY_BENCH") != "1")
        {
            return;
        }
        foreach (var (file, scale) in new[] { ("03_720p_boss-bar_buff-timers.png", 1), ("09_1440p_boss-bar_buff-timers.png", 2) })
        {
            var frame = GoldenFrames.Load(file);
            output.WriteLine($"{file}: search {Measure(() => BattleAnalysisPanelFinder.Find(frame, scale)):F3} ms");
        }
        var bright = new PanelDrawing(1280, 720, 1, Backdrop.Bright).Frame();
        output.WriteLine($"720p bright noise: search {Measure(() => BattleAnalysisPanelFinder.Find(bright, 1)):F3} ms");
        var panel = new PanelDrawing(1280, 720, 1).Panel(300, 300, "1,022,385,145,053k", "00:01:00").Frame();
        var origin = new PanelOrigin(300, 300);
        var look = Measure(() => BattleAnalysisPanelFinder.IsLabelAt(panel, origin, 1) && BattleAnalysisTextReader.TryRead(panel, origin, 1, out _));
        output.WriteLine($"look at a known panel {look:F4} ms");
    }

    private static double Measure<T>(Func<T> action)
    {
        for (var i = 0; i < 200; i++)
        {
            action();
        }
        Thread.Sleep(200); // lets the optimised code take over
        var start = Stopwatch.GetTimestamp();
        for (var i = 0; i < 200; i++)
        {
            action();
        }
        return Stopwatch.GetElapsedTime(start).TotalMilliseconds / 200;
    }
}
