using System.Diagnostics;
using MapleOverlay.Core.Calibration;
using MapleOverlay.Core.Events;
using MapleOverlay.Vision.BuffBar;
using Xunit.Abstractions;

namespace MapleOverlay.Vision.Tests.BuffBar;

/// <summary>
/// Milliseconds per frame of the buff bar detector on the 1440p golden screenshots, with the eight-icon profile of
/// <see cref="HighResolutionGoldenTests"/>. Opt-in, and only meaningful in Release:
/// <c>MAPLEOVERLAY_BENCH=1 dotnet test tests/MapleOverlay.Vision.Tests -c Release --filter "FullyQualifiedName~BuffBarBenchmark" --logger "console;verbosity=detailed"</c>.
/// </summary>
public class BuffBarBenchmark(ITestOutputHelper output)
{
    private const int Warmup = 60;
    private const int Frames = 300;

    private static bool Enabled => Environment.GetEnvironmentVariable("MAPLEOVERLAY_BENCH") == "1";

    public static TheoryData<string> Screenshots => new()
    {
        "08_1440p_no-boss-bar_cooldowns_buff-timers.png",
        "09_1440p_boss-bar_buff-timers.png",
        "12_1440p_quickslot-5s-blink-bright-E_favorites-no-fatal.png",
        "13_1440p_quickslot-5s-blink-dark-E_favorites-no-fatal.png",
        "14_1440p_quickslots-at-rest_favorites-no-fatal.png",
        "15_1440p_quickslot-white-flash-R-F_favorites-no-fatal.png",
        "26_1440p-default_layout_quickslots-right_15col.png",
        "27_1440p-default-filtered_layout_quickslots-right_15col.png",
        "28_1440p-default_layout_quickslots-left_8col.png",
    };

    [Theory]
    [MemberData(nameof(Screenshots))]
    public void One_screenshot(string screenshot)
    {
        if (!Enabled)
        {
            return;
        }
        var image = Golden.Screenshot(screenshot);
        foreach (var every in new[] { 3, 1 })
        {
            var detector = HighResolutionGoldenTests.Detector(new BuffBarDetectorOptions { AbsentSearchEveryFrames = every });
            var ms = Time(detector, _ => image);
            output.WriteLine($"{screenshot[..2]}, absent searched every {every} frames: {ms:F2} ms/frame, {_kilobytesPerFrame:F1} KB allocated per frame");
        }
    }

    /// <summary>Four countdown icons whose numbers change, every second (15 frames) or on every frame (worst case).</summary>
    [Fact]
    public void Changing_countdowns()
    {
        if (!Enabled)
        {
            return;
        }
        var a = Golden.Screenshot("12_1440p_quickslot-5s-blink-bright-E_favorites-no-fatal.png");
        var b = Golden.Screenshot("13_1440p_quickslot-5s-blink-dark-E_favorites-no-fatal.png");
        var countdowns = new[] { 2260, 2324, 2388, 2452 }.Select(x => BuffIconTemplate.FromBgra(
            $"timer-{x}", [KnownRegions.BuffBar], 64, 64, a.Pixels.Span[((6 * a.Width + x) * 4)..], a.Width * 4, hasCountdown: true));
        var others = HighResolutionGoldenTests.Templates().Where(t => t.Id is "fatal" or "gold-summon" or "ring" or "swirl");
        foreach (var every in new[] { 15, 1 })
        {
            var detector = new BuffBarDetector(
                2560, 1440, new BuffSearchRegion(1740, 0, 820, 215), new BuffSearchRegion(1420, 1120, 270, 140),
                [.. countdowns, .. others], new BuffBarDetectorOptions { AbsentSearchEveryFrames = 3 });
            var ms = Time(detector, i => i / every % 2 == 0 ? a : b);
            output.WriteLine($"12/13 switching every {every} frames: {ms:F2} ms/frame");
        }
    }

    private double _kilobytesPerFrame;

    private double Time(BuffBarDetector detector, Func<int, Calibration.TemplateImage> frame)
    {
        var events = new RecordingPublisher();
        for (var i = 0; i < Warmup; i++)
        {
            detector.Process(Golden.Frame(frame(i), i / 15.0), events);
        }
        var frames = new Core.Detection.CapturedFrame[Frames];
        for (var i = 0; i < Frames; i++)
        {
            frames[i] = Golden.Frame(frame(Warmup + i), (Warmup + i) / 15.0); // built first, so only the detector is timed
        }
        var allocatedBefore = GC.GetAllocatedBytesForCurrentThread();
        var watch = Stopwatch.StartNew();
        for (var i = 0; i < Frames; i++)
        {
            detector.Process(frames[i], events);
        }
        var ms = watch.Elapsed.TotalMilliseconds / Frames;
        _kilobytesPerFrame = (GC.GetAllocatedBytesForCurrentThread() - allocatedBefore) / 1024.0 / Frames;
        return ms;
    }
}
