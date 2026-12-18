using System.Diagnostics;
using MapleOverlay.Core.Detection;
using MapleOverlay.Vision.Tests.Quickslot;
using Xunit.Abstractions;

namespace MapleOverlay.Vision.Tests.BossBar;

/// <summary>
/// Milliseconds per frame of the bind detector (alone, the boss bar detector excluded) on synthetic bind frames over the
/// 720p and 1440p golden boss bar screenshots. Opt-in, and only meaningful in Release:
/// <c>MAPLEOVERLAY_BENCH=1 dotnet test tests/MapleOverlay.Vision.Tests -c Release --filter "FullyQualifiedName~BossBindBenchmark" --logger "console;verbosity=detailed"</c>.
/// </summary>
public class BossBindBenchmark(ITestOutputHelper output)
{
    private const int Warmup = 60;
    private const int Frames = 300;

    private static bool Enabled => Environment.GetEnvironmentVariable("MAPLEOVERLAY_BENCH") == "1";

    [Theory]
    [InlineData("03_720p_boss-bar_buff-timers.png", "01_720p_quickslot-white-flash-R_no-boss-bar.png", 1)]
    [InlineData("09_1440p_boss-bar_buff-timers.png", "08_1440p_no-boss-bar_cooldowns_buff-timers.png", 2)]
    public void Cost_per_frame(string barFile, string noBarFile, int scale)
    {
        if (!Enabled)
        {
            return;
        }
        // Frames are made first: only the detector is timed. The number changes once a second (15 frames), as in game.
        var showing = Enumerable.Range(0, Warmup + Frames).Select(i => BossBindDetectorTests.WithIcon(barFile, scale, 30 - i / 15 % 30, i / 15.0)).ToArray();
        var absent = Enumerable.Range(0, Warmup + Frames).Select(i => GoldenFrames.Load(barFile, TimeSpan.FromSeconds(i / 15.0))).ToArray();
        var noBar = Enumerable.Range(0, Warmup + Frames).Select(i => GoldenFrames.Load(noBarFile, TimeSpan.FromSeconds(i / 15.0))).ToArray();

        output.WriteLine($"{barFile} (scale {scale}), ms per frame of the bind detector alone:");
        output.WriteLine($"  bar, bind showing with a changing number: {Measure(showing, barFile, scale):F3}");
        output.WriteLine($"  bar, no bind:                             {Measure(absent, barFile, scale):F3}");
        output.WriteLine($"  no bar:                                   {Measure(noBar, noBarFile, scale):F3}");
    }

    private static double Measure(CapturedFrame[] frames, string file, int scale)
    {
        var (bind, boss) = BossBindDetectorTests.Detectors(file, scale);
        var events = new RecordingPublisher();
        double total = 0;
        for (var i = 0; i < frames.Length; i++)
        {
            boss.Process(frames[i], events);
            var start = Stopwatch.GetTimestamp();
            bind.Process(frames[i], events);
            if (i >= Warmup)
            {
                total += Stopwatch.GetElapsedTime(start).TotalMilliseconds;
            }
        }
        return total / (frames.Length - Warmup);
    }
}
