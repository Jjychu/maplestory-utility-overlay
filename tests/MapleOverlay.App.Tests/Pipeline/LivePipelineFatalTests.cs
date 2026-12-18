using System.IO;
using MapleOverlay.App.Calibration;
using MapleOverlay.App.Debug;
using MapleOverlay.App.Overlay;
using MapleOverlay.App.Pipeline;
using MapleOverlay.Calibration;
using MapleOverlay.Core.Calibration;
using MapleOverlay.Core.Detection;
using MapleOverlay.Core.Events;
using MapleOverlay.TestSupport;
using MapleOverlay.Vision.BossBar;

namespace MapleOverlay.App.Tests.Pipeline;

/// <summary>Detector loading and the whole path from a frame to a module's event, on the golden screenshots.</summary>
public sealed class LivePipelineFatalTests : IDisposable
{
    private const string Screenshot720 = "03_720p_boss-bar_buff-timers.png";
    private readonly string _root = Path.Combine(Path.GetTempPath(), "mapleoverlay-t9-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_root))
        {
            Directory.Delete(_root, recursive: true);
        }
    }

    private static TemplateImage Golden720() => TemplateImage.LoadPng(RepoFiles.Screenshot(Screenshot720));

    private CalibrationProfileStore SaveDevProfile(string uiScale = "default")
    {
        var store = new CalibrationProfileStore(_root);
        var profile = CalibrationProfileFiles.LoadDefinition(RepoFiles.DevProfile("720p-default.json"), Golden720());
        // Re-key under the label under test.
        store.Save(new CalibrationProfile(
            new ProfileKey(profile.Key.ClientSize, uiScale), profile.IconSize, profile.Regions, profile.Templates));
        return store;
    }

    private static CapturedFrame FrameOf(TemplateImage image, double seconds) =>
        new(image.Width, image.Height, image.Width * 4, image.Pixels, TimeSpan.FromSeconds(seconds));

    [Fact]
    public void Live_buff_search_looks_for_fatal_every_second_frame_and_other_absent_buffs_every_sixth()
    {
        var options = DetectorFactory.LiveBuffBarOptions;

        Assert.Equal(6, options.AbsentSearchEveryFrames);
        Assert.Equal(2, Assert.Single(options.AbsentSearchEveryFramesById, p => p.Key == MapleOverlay.Features.Fatal.FatalModule.FatalIconId).Value);
    }

    [Fact]
    public void The_loader_builds_a_buff_bar_detector_from_the_saved_profile()
    {
        var loader = new ProfileDetectorLoader(SaveDevProfile(), () => "default");

        var load = loader.Load(new PixelSize(1280, 720));

        var detector = Assert.Single(load.Detectors);
        Assert.Equal("buff-bar", detector.Id);
        Assert.Equal("1280x720_default", load.Profile);
        Assert.Contains(load.Regions, r => r.Id == KnownRegions.BuffBar);
    }

    [Fact]
    public void With_the_fight_state_the_loader_adds_the_boss_bar_detector_and_it_finds_the_bar()
    {
        var tracker = new BossFightTracker();
        var loader = new ProfileDetectorLoader(SaveDevProfile(), () => "default", bossFight: tracker);

        var load = loader.Load(new PixelSize(1280, 720));

        var boss = Assert.IsType<BossHpBarDetector>(load.Detectors[^1]);
        Assert.Same(tracker, boss.Tracker);
        Assert.Contains(load.Regions, r => r.Id == "boss bar search");
        var pipeline = new DetectionPipeline(new RecordingEvents());
        pipeline.SetDetectors(load.Detectors, new PixelSize(1280, 720));
        Assert.Contains(pipeline.Regions!, r => r.Y == 0 && r.Width > 700);
        boss.Process(FrameOf(Golden720(), 0), new RecordingEvents());
        Assert.Equal(BossBarCue.RightEnd, boss.LastSighting?.Cue);
    }

    [Fact]
    public void Without_anything_else_to_detect_no_boss_bar_detector_is_added()
    {
        var loader = new ProfileDetectorLoader(new CalibrationProfileStore(_root), () => "default", bossFight: new BossFightTracker());

        Assert.Empty(loader.Load(new PixelSize(1280, 720)).Detectors);
    }

    [Fact]
    public void At_720p_a_profile_saved_under_another_ui_size_still_applies()
    {
        var loader = new ProfileDetectorLoader(SaveDevProfile("ideal"), () => "default");

        Assert.Single(loader.Load(new PixelSize(1280, 720)).Detectors);
    }

    [Fact]
    public void Without_a_profile_for_the_size_there_are_no_detectors()
    {
        var loader = new ProfileDetectorLoader(SaveDevProfile(), () => "default");

        var load = loader.Load(new PixelSize(1920, 1080));

        Assert.Empty(load.Detectors);
        Assert.Null(load.Profile);
    }

    [Fact]
    public void A_corrupt_profile_gives_no_detectors_instead_of_throwing()
    {
        var store = SaveDevProfile();
        File.WriteAllText(Path.Combine(store.DirectoryFor(new ProfileKey(new PixelSize(1280, 720), "default")), "profile.json"), "{ not json");
        var loader = new ProfileDetectorLoader(store, () => "default");

        Assert.Empty(loader.Load(new PixelSize(1280, 720)).Detectors);
    }

    [Fact]
    public void A_profile_without_a_buff_bar_region_gives_no_buff_detector()
    {
        var profile = new CalibrationProfile(
            new ProfileKey(new PixelSize(1280, 720), "default"), new PixelSize(32, 32),
            new Dictionary<string, MapleOverlay.Calibration.PixelRect>(), []);

        Assert.Null(DetectorFactory.CreateBuffBar(profile));
    }

    [Fact]
    public void A_partly_calibrated_profile_loads_with_only_what_it_has()
    {
        // An icon boxed in the favorites, with the buff bar (which the detector needs) still to do.
        var client = new PixelSize(1280, 720);
        var favorites = new MapleOverlay.Calibration.PixelRect(710, 560, 135, 65);
        var box = new MapleOverlay.Calibration.PixelRect(713, 593, 32, 32);
        var store = new CalibrationProfileStore(_root);
        store.Save(new CalibrationProfile(
            new ProfileKey(client, "default"), new PixelSize(32, 32),
            new Dictionary<string, MapleOverlay.Calibration.PixelRect> { [KnownRegions.BuffFavorites] = favorites },
            [new IconTemplate("fatal", "Fatal", [KnownRegions.BuffFavorites], box, Golden720().Crop(box))]));

        var load = new ProfileDetectorLoader(store, () => "default").Load(client);

        Assert.Empty(load.Detectors);
        Assert.Equal("1280x720_default", load.Profile);
    }

    [Fact]
    public void Fatal_appears_on_the_first_frame_that_shows_it_and_the_debug_snapshot_shows_the_hit()
    {
        var store = SaveDevProfile();
        var bus = new RecordingEvents();
        var pipeline = new DetectionPipeline(bus);
        var tracker = new StubGameWindowTracker(GameStates.Visible());
        var controller = new PipelineController(
            tracker, new FakeCaptureRunner(), new ProfileDetectorLoader(store, () => "default"), pipeline);
        controller.Start();
        Assert.Equal(PipelineStatus.Running, controller.Status);

        pipeline.OnFrame(FrameOf(Golden720(), 2.5));

        var appeared = Assert.IsType<BuffAppeared>(Assert.Single(bus.Events));
        Assert.Equal("fatal", appeared.BuffId);
        Assert.Equal(TimeSpan.FromSeconds(2.5), appeared.Timestamp);

        var snapshot = DebugSnapshot.Create(controller);
        Assert.Contains(snapshot.Boxes, b => b.Kind == DebugBoxKind.Region && b.Label == KnownRegions.BuffBar);
        var hit = Assert.Single(snapshot.Boxes, b => b.Kind == DebugBoxKind.Hit);
        Assert.StartsWith("fatal ", hit.Label);
        Assert.Contains(snapshot.Lines, l => l.StartsWith("fatal: present", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void A_countdown_modules_icon_is_read_only_while_it_is_watched(bool watched)
    {
        // A timed buff of screenshot 03 (1:51 left) stands in for a summon's icon.
        const string id = "summon-janus";
        var store = SaveDevProfile();
        var profile = store.Load(new ProfileKey(new PixelSize(1280, 720), "default"))!;
        var box = new MapleOverlay.Calibration.PixelRect(1162, 40, 32, 32);
        var summon = new IconTemplate(id, "Janus", [KnownRegions.BuffBar], box, Golden720().Crop(box));
        store.Save(new CalibrationProfile(profile.Key, profile.IconSize, profile.Regions, [.. profile.Templates, summon]));
        var icons = new CountdownIcons(
            watched ? new HashSet<string> { id } : new HashSet<string>(), name => name.StartsWith("summon-", StringComparison.Ordinal));
        var load = new ProfileDetectorLoader(store, () => "default", countdowns: () => icons).Load(profile.Key.ClientSize);
        var bus = new RecordingEvents();
        var pipeline = new DetectionPipeline(bus);
        pipeline.SetDetectors(load.Detectors);

        // The live app looks for a buff that isn't showing on every sixth frame (Fatal every second), each buff on its
        // own turn, so the summon may be found only on the sixth frame, and its number takes two frames to confirm.
        for (var second = 1; second <= 8; second++)
        {
            pipeline.OnFrame(FrameOf(Golden720(), second));
        }

        Assert.Contains(bus.Events, e => e is BuffAppeared { BuffId: "fatal" });
        Assert.Equal(
            watched ? [(id, TimeSpan.FromSeconds(111))] : [],
            bus.Events.OfType<BuffTimerRead>().Select(e => (e.BuffId, e.Remaining)));
        Assert.Equal(watched, bus.Events.Any(e => e is BuffAppeared { BuffId: id }));
    }

    [Fact]
    public void Frames_of_another_size_are_skipped_without_events()
    {
        var bus = new RecordingEvents();
        var pipeline = new DetectionPipeline(bus);
        pipeline.SetDetectors(new ProfileDetectorLoader(SaveDevProfile(), () => "default").Load(new PixelSize(1280, 720)).Detectors);

        pipeline.OnFrame(Frames.Blank(640, 360));

        Assert.Empty(bus.Events);
    }
}
