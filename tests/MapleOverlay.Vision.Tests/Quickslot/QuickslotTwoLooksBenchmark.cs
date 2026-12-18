using System.Diagnostics;
using MapleOverlay.Vision.Quickslot;
using Xunit.Abstractions;

namespace MapleOverlay.Vision.Tests.Quickslot;

/// <summary>
/// What a cell with two looks costs over one with a single skill: the per-frame copy of the cell at rest, and the
/// comparison at the ready moment. Opt-in, and only meaningful in Release:
/// <c>MAPLEOVERLAY_BENCH=1 dotnet test tests/MapleOverlay.Vision.Tests -c Release --filter "FullyQualifiedName~QuickslotTwoLooksBenchmark" --logger "console;verbosity=detailed"</c>.
/// </summary>
public class QuickslotTwoLooksBenchmark(ITestOutputHelper output)
{
    private const int Warmup = 2000;
    private const int Frames = 20000;

    private static bool Enabled => Environment.GetEnvironmentVariable("MAPLEOVERLAY_BENCH") == "1";

    [Theory]
    [InlineData(QuickslotLookMatcherTests.Rest720, 720)]
    [InlineData(QuickslotLookMatcherTests.Rest1440, 1440)]
    public void Cost_of_two_looks(string file, int height)
    {
        if (!Enabled)
        {
            return;
        }
        var frame = GoldenFrames.Load(file);
        var bar = (height == 720 ? QuickslotLookMatcherTests.Bar720() : QuickslotLookMatcherTests.Bar1440()).ToList();
        var box = bar[3];
        QuickslotLook[] looks =
        [
            new("main", QuickslotLookMatcherTests.Crop(frame, bar[3])),
            new("alt", QuickslotLookMatcherTests.Crop(frame, bar[4])),
        ];

        double PerFrame(IReadOnlyList<QuickslotLook>? withLooks)
        {
            var detector = new QuickslotReadyFlashDetector(new QuickslotWatchSource(
                new QuickslotWatchConfig([new WatchedQuickslotCell("main", box, Looks: withLooks)])));
            var publisher = new RecordingPublisher();
            for (var i = 0; i < Warmup; i++)
            {
                detector.Process(frame, publisher);
            }
            var watch = Stopwatch.StartNew();
            for (var i = 0; i < Frames; i++)
            {
                detector.Process(frame, publisher);
            }
            return watch.Elapsed.TotalMilliseconds / Frames;
        }

        var single = PerFrame(null);
        var pair = PerFrame(looks);

        var matcher = new QuickslotLookMatcher(box.Width, box.Height, looks);
        var cell = QuickslotLookMatcherTests.Grey(frame, box);
        for (var i = 0; i < Warmup; i++)
        {
            matcher.Pick(cell, out _);
        }
        var timer = Stopwatch.StartNew();
        for (var i = 0; i < Frames; i++)
        {
            matcher.Pick(cell, out _);
        }
        var pick = timer.Elapsed.TotalMilliseconds / Frames;

        output.WriteLine(
            $"{height}p ({box.Width} px cell): one skill {single * 1000:F2} us a frame, two looks {pair * 1000:F2} us a frame "
            + $"(+{(pair - single) * 1000:F2} us); picking at the ready moment {pick * 1000:F2} us, once per ready.");
    }
}
