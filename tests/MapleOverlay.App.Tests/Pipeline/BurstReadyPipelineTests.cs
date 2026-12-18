using System.IO;
using MapleOverlay.App.Pipeline;
using MapleOverlay.Calibration;
using MapleOverlay.Core;
using MapleOverlay.Core.Detection;
using MapleOverlay.Core.Events;
using MapleOverlay.Vision.Quickslot;

namespace MapleOverlay.App.Tests.Pipeline;

/// <summary>The burst and mini burst cells, from a watch to a ready alert: the loader builds the cooldown detector on the slot's cell.</summary>
public sealed class BurstReadyPipelineTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "mapleoverlay-burst-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_root))
        {
            Directory.Delete(_root, recursive: true);
        }
    }

    private static string Fixture(string name, int frame) => Path.Combine(
        Path.GetDirectoryName(RepoFiles.Screenshot("x"))!, "..", "burst-slots", $"{name}-{frame:0000}.png");

    // A 1280x720 frame, black but for a cooldown cell pasted at the slot's place on the left-aligned default bar.
    private static CapturedFrame FrameWith(string name, int frame, int x, int y, double seconds)
    {
        var cell = TemplateImage.LoadPng(Fixture(name, frame));
        var pixels = new byte[1280 * 720 * 4];
        for (var row = 0; row < cell.Height; row++)
        {
            Buffer.BlockCopy(cell.Pixels.ToArray(), row * cell.Width * 4, pixels, ((y + row) * 1280 + x) * 4, cell.Width * 4);
        }
        return new CapturedFrame(1280, 720, 1280 * 4, pixels, TimeSpan.FromSeconds(seconds));
    }

    private sealed class Events : IEventPublisher
    {
        public List<IOverlayEvent> All { get; } = [];

        public void Publish(IOverlayEvent evt) => All.Add(evt);
    }

    [Fact]
    public void A_watched_no_flash_slot_gets_a_cooldown_detector_that_alerts_when_the_cooldown_ends()
    {
        var watch = new QuickslotWatch("burst", new QuickslotSlot(0, 5), null, NoFlash: true);
        var loader = new ProfileDetectorLoader(
            new MapleOverlay.Calibration.CalibrationProfileStore(_root), () => "default",
            () => new QuickslotBarSetup(QuickslotAlignment.Left, 15), () => [watch]);

        var load = loader.Load(new PixelSize(1280, 720));

        var detector = Assert.Single(load.Detectors);
        Assert.IsType<CooldownReadyDetector>(detector);
        var events = new Events();
        var t = 0.0;
        foreach (var frame in new[] { 24, 24, 25, 26, 27, 340, 342, 344, 345, 348 })
        {
            detector.Process(FrameWith("r1-burst", frame, 884, 640, t += 0.2), events);
        }
        var alerts = events.All.Where(e => e is not CooldownRead).ToList();
        // Up when watching starts (reported quietly), then used, then ready again.
        Assert.Equal(["SkillSeenReady", "SkillUsed", "SkillReady"], alerts.Select(e => e.GetType().Name));
        Assert.Contains(events.All, e => e is CooldownRead); // the number was read on the way
        Assert.All(alerts, e => Assert.Equal("burst", e switch
        {
            SkillReady r => r.SkillId,
            SkillSeenReady s => s.SkillId,
            _ => ((SkillUsed)e).SkillId,
        }));
    }

    [Fact]
    public void An_ordinary_watch_still_gets_only_the_flash_detector()
    {
        var loader = new ProfileDetectorLoader(
            new MapleOverlay.Calibration.CalibrationProfileStore(_root), () => "default",
            () => new QuickslotBarSetup(QuickslotAlignment.Left, 15), () => [new QuickslotWatch("w", new QuickslotSlot(0, 1), null)]);

        var load = loader.Load(new PixelSize(1280, 720));

        Assert.IsType<QuickslotReadyFlashDetector>(Assert.Single(load.Detectors));
    }

    [Fact]
    public void With_the_bar_state_the_bar_detector_runs_first_and_holds_the_quickslot_detectors_while_the_bar_is_gone()
    {
        var bar = new QuickslotBarTracker();
        var loader = new ProfileDetectorLoader(
            new MapleOverlay.Calibration.CalibrationProfileStore(_root), () => "default",
            () => new QuickslotBarSetup(QuickslotAlignment.Left, 15),
            () => [new QuickslotWatch("w", new QuickslotSlot(0, 1), null), new QuickslotWatch("burst", new QuickslotSlot(0, 5), null, NoFlash: true)],
            quickslotBar: bar);

        var load = loader.Load(new PixelSize(1280, 720));

        Assert.IsType<QuickslotBarDetector>(load.Detectors[0]);
        Assert.Contains(load.Detectors, d => d is QuickslotReadyFlashDetector);
        Assert.Contains(load.Detectors, d => d is CooldownReadyDetector);
        // A black screen: no bar, so nothing from the burst cell either however long it lasts.
        var events = new Events();
        var t = 0.0;
        for (var i = 0; i < 15 * 60; i++)
        {
            var frame = FrameWith("r1-burst", i % 20 < 10 ? 25 : 344, 884, 640, t += 1.0 / 15);
            foreach (var detector in load.Detectors)
            {
                detector.Process(frame, events);
            }
        }
        Assert.False(bar.Visible);
        Assert.Equal(["QuickslotBarHidden"], events.All.Select(e => e.GetType().Name));
    }

    [Fact]
    public void Rebuilt_detectors_share_the_bar_state()
    {
        var bar = new QuickslotBarTracker();
        var loader = new ProfileDetectorLoader(
            new MapleOverlay.Calibration.CalibrationProfileStore(_root), () => "default",
            () => new QuickslotBarSetup(QuickslotAlignment.Left, 15), () => [new QuickslotWatch("w", new QuickslotSlot(0, 1), null)],
            quickslotBar: bar);

        var first = (QuickslotBarDetector)loader.Load(new PixelSize(1280, 720)).Detectors[0];
        var second = (QuickslotBarDetector)loader.Load(new PixelSize(1920, 1080)).Detectors[0];

        Assert.Same(bar, first.Tracker);
        Assert.Same(bar, second.Tracker);
    }
}
