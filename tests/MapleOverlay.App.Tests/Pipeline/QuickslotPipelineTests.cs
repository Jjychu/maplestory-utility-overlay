using System.IO;
using MapleOverlay.App.Modules;
using MapleOverlay.App.Overlay;
using MapleOverlay.App.Pipeline;
using MapleOverlay.Calibration;
using MapleOverlay.Core;
using MapleOverlay.Core.Alerts;
using MapleOverlay.Core.Calibration;
using MapleOverlay.Core.Detection;
using MapleOverlay.Core.Events;
using MapleOverlay.Core.Settings;
using MapleOverlay.Features.SkillNotifier;
using MapleOverlay.TestSupport;
using MapleOverlay.Vision.Quickslot;
using CalRect = MapleOverlay.Calibration.PixelRect;

namespace MapleOverlay.App.Tests.Pipeline;

/// <summary>T11: the quickslot detector built from the profile, its thresholds file, and the path from frames to the skill notifier's glow.</summary>
public sealed class QuickslotPipelineTests : IDisposable
{
    private const string Rest720 = "10_720p_quickslots-at-rest_favorites-no-fatal.png";
    private const string Flash720R = "01_720p_quickslot-white-flash-R_no-boss-bar.png";
    private const string SkillId = "skill-notifier-1";

    // 720p default UI: the quickslots and the R cell (see the Vision golden tests).
    private static readonly CalRect Quickslots = new(708, 638, 527, 70);
    private static readonly CalRect CellR = new(814, 640, 32, 32);

    private readonly string _root = Path.Combine(Path.GetTempPath(), "mapleoverlay-t11-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_root))
        {
            Directory.Delete(_root, recursive: true);
        }
    }

    private static CapturedFrame FrameOf(string name, double seconds)
    {
        var image = TemplateImage.LoadPng(RepoFiles.Screenshot(name));
        return new(image.Width, image.Height, image.Width * 4, image.Pixels, TimeSpan.FromSeconds(seconds));
    }

    private static CalibrationProfile Profile(params IconTemplate[] templates) => new(
        new ProfileKey(new PixelSize(1280, 720), "default"),
        new PixelSize(32, 32),
        new Dictionary<string, CalRect> { [KnownRegions.Quickslots] = Quickslots },
        templates);

    private static CalibrationProfile ProfileWithBuffBar(params IconTemplate[] templates) => new(
        new ProfileKey(new PixelSize(1280, 720), "default"),
        new PixelSize(32, 32),
        new Dictionary<string, CalRect> { [KnownRegions.Quickslots] = Quickslots, [KnownRegions.BuffBar] = new(840, 0, 440, 180) },
        templates);

    private static IconTemplate Template(string id, CalRect source, params string[] regions) =>
        new(id, id, regions.Length == 0 ? [KnownRegions.Quickslots] : regions, source, new TemplateImage(source.Width, source.Height, new byte[source.Width * source.Height * 4]));

    private CalibrationProfileStore Save(CalibrationProfile profile)
    {
        var store = new CalibrationProfileStore(_root);
        store.Save(profile);
        return store;
    }

    private void WriteThresholds(string json)
    {
        Directory.CreateDirectory(_root);
        File.WriteAllText(Path.Combine(_root, QuickslotThresholds.FileName), json);
    }

    [Fact]
    public void A_slot_is_watched_at_a_size_that_was_never_calibrated()
    {
        // The R cell of the 720p left-aligned bar: upper row, fourth column.
        var loader = new ProfileDetectorLoader(
            new CalibrationProfileStore(_root), () => "default",
            () => new QuickslotBarSetup(QuickslotAlignment.Left, 15),
            () => [new QuickslotWatch(SkillId, new QuickslotSlot(0, 3), null)]);
        var load = loader.Load(new PixelSize(1280, 720));
        var events = new List<SkillReady>();
        var dispatcher = new ManualUiDispatcher();
        var bus = new EventBus(dispatcher);
        bus.Subscribe<SkillReady>(events.Add);
        var pipeline = new DetectionPipeline(bus);
        pipeline.SetDetectors(load.Detectors);

        pipeline.OnFrame(FrameOf(Rest720, 0));
        pipeline.OnFrame(FrameOf(Flash720R, 1));
        dispatcher.RunPending();

        Assert.Equal(SkillId, Assert.Single(events).SkillId);
    }

    [Fact]
    public void A_slot_the_bar_no_longer_has_is_not_watched()
    {
        var loader = new ProfileDetectorLoader(
            new CalibrationProfileStore(_root), () => "default",
            () => new QuickslotBarSetup(QuickslotAlignment.Left, 8),
            () => [new QuickslotWatch(SkillId, new QuickslotSlot(0, 12), null)]);

        Assert.Empty(loader.Load(new PixelSize(1280, 720)).Detectors);
    }

    [Fact]
    public void Quickslot_templates_become_watched_cells_at_their_boxes()
    {
        var config = DetectorFactory.QuickslotConfig(ProfileWithBuffBar(
            Template(SkillId, CellR),
            Template("fatal", new CalRect(900, 10, 32, 32), KnownRegions.BuffBar),
            Template("skill-notifier-2", new CalRect(10, 10, 32, 32)))); // boxed outside the quickslots: no cell

        var cell = Assert.Single(config.Cells);
        Assert.Equal(SkillId, cell.SkillId);
        Assert.Equal(new QuickslotBox(814, 640, 32, 32), cell.Box);
        Assert.Null(cell.ReadyThreshold);
        Assert.Null(config.ThresholdOverride);
        Assert.Equal((1280, 720), (config.ExpectedFrameWidth, config.ExpectedFrameHeight));
    }

    [Fact]
    public void No_quickslot_region_or_no_cells_gives_no_quickslot_detector()
    {
        var noRegion = new CalibrationProfile(
            new ProfileKey(new PixelSize(1280, 720), "default"), new PixelSize(32, 32), new Dictionary<string, CalRect>(), []);
        Assert.Empty(DetectorFactory.QuickslotConfig(noRegion).Cells);
        Assert.Null(DetectorFactory.CreateQuickslot(noRegion));
        Assert.Null(DetectorFactory.CreateQuickslot(Profile()));
        Assert.NotNull(DetectorFactory.CreateQuickslot(Profile(Template(SkillId, CellR))));
    }

    [Fact]
    public void Thresholds_come_from_the_file_by_profile_and_skill()
    {
        WriteThresholds("""
            {
              // hand-edited
              "thresholdOverride": 200,
              "profiles": { "1280x720_default": { "skill-notifier-1": 170.5, "skill-notifier-2": 999 } }
            }
            """);

        var thresholds = QuickslotThresholds.Load(_root);
        var config = DetectorFactory.QuickslotConfig(Profile(Template(SkillId, CellR), Template("skill-notifier-2", new CalRect(849, 640, 32, 32))), thresholds);

        Assert.Equal(200, config.ThresholdOverride);
        Assert.Equal(170.5, config.Cells[0].ReadyThreshold);
        Assert.Null(config.Cells[1].ReadyThreshold); // out of range: ignored
        Assert.Null(thresholds.For("1920x1080_default", SkillId));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("{ not json")]
    [InlineData("""{ "thresholdOverride": -5, "profiles": null }""")]
    public void A_missing_bad_or_out_of_range_thresholds_file_uses_the_defaults(string? json)
    {
        if (json is not null)
        {
            WriteThresholds(json);
        }

        var thresholds = QuickslotThresholds.Load(_root);

        Assert.Null(thresholds.ValidOverride);
        Assert.Null(thresholds.For("1280x720_default", SkillId));
        Assert.Equal(QuickslotWatchConfig.DefaultUsedDropShare, thresholds.ValidUsedDropShare);
        Assert.Equal(QuickslotWatchConfig.DefaultUsedFrames, thresholds.ValidUsedFrames);
    }

    [Fact]
    public void The_thresholds_file_does_not_disturb_the_profile_store()
    {
        var store = Save(Profile(Template(SkillId, CellR)));
        WriteThresholds("{}");

        Assert.Single(store.ListKeys());
    }

    [Fact]
    public void The_loader_adds_the_quickslot_detector_and_applies_the_override()
    {
        var store = Save(Profile(Template(SkillId, CellR)));
        var loader = new ProfileDetectorLoader(store, () => "default");

        var detector = Assert.Single(loader.Load(new PixelSize(1280, 720)).Detectors);
        Assert.Equal(QuickslotReadyFlashDetector.DetectorId, detector.Id);

        // An override above the flash's brightness (~220) means no ready flash is seen.
        WriteThresholds("""{ "thresholdOverride": 250 }""");
        var strict = Assert.Single(loader.Load(new PixelSize(1280, 720)).Detectors);
        var events = new RecordingEvents();
        strict.Process(FrameOf(Rest720, 0), events);
        strict.Process(FrameOf(Flash720R, 0.1), events);
        Assert.Empty(events.Events);
    }

    [Fact]
    public void A_ready_flash_reaches_the_skill_notifier_and_glows_around_the_calibrated_cell()
    {
        var store = Save(Profile(Template(SkillId, CellR)));

        // Pipeline -> event bus (UI thread stand-in) -> skill notifier, with the real profile-backed template images.
        var ui = new ManualUiDispatcher();
        var bus = new EventBus(ui);
        var pipeline = new DetectionPipeline(bus);
        var tracker = new StubGameWindowTracker(GameStates.Visible());
        var controller = new PipelineController(tracker, new FakeCaptureRunner(), new ProfileDetectorLoader(store, () => "default"), pipeline);
        controller.Start();
        Assert.Equal(PipelineStatus.Running, controller.Status);

        var alerts = new FakeAlertServices();
        using var images = new ProfileTemplateImages(store, () => "default", tracker);
        var section = new InMemorySettingsSection(SkillNotifierModule.ModuleId);
        var module = new SkillNotifierModule();
        module.Initialize(new ModuleContext(bus, new FakeClock(), section, alerts, images));
        module.Start();
        var skill = module.Settings.AddSkill("Ultimate")!;
        Assert.Equal(SkillId, skill.Id);
        Assert.True(skill.IsCalibrated);

        pipeline.OnFrame(FrameOf(Rest720, 1));
        pipeline.OnFrame(FrameOf(Flash720R, 1.1));
        ui.RunPending();

        Assert.Equal(["Available"], alerts.Banners);
        Assert.Equal([SkillId], alerts.BannerKeys);
        Assert.NotNull(Assert.Single(alerts.BannerIcons)); // the calibrated template
        Assert.Equal(1, alerts.Sounds);
        Assert.Equal((new ClientRect(814, 640, 32, 32), AlertColor.DefaultGlow), Assert.Single(alerts.Glows));
        Assert.Equal(SkillId, Assert.Single(alerts.GlowSkillIds));

        // The player uses the skill: the cell darkens (cooldown overlay) for a few frames and the glow is stopped.
        pipeline.OnFrame(FrameOf(Rest720, 1.2));
        pipeline.OnFrame(FrameOf(Rest720, 1.3));
        for (var i = 0; i < QuickslotWatchConfig.DefaultUsedFrames; i++)
        {
            pipeline.OnFrame(Darkened(FrameOf(Rest720, 1.4 + i * 0.1), CellR, 0.6));
        }
        ui.RunPending();

        Assert.Equal([SkillId], alerts.CancelledGlows);
        Assert.Single(alerts.Banners); // banner and sound unchanged
        Assert.Equal(1, alerts.Sounds);
        module.Stop();
    }

    [Fact]
    public void The_used_darkening_and_frame_count_come_from_the_thresholds_file()
    {
        WriteThresholds("""{ "usedDropShare": 0.2, "usedFrames": 5 }""");
        var config = DetectorFactory.QuickslotConfig(Profile(Template(SkillId, CellR)), QuickslotThresholds.Load(_root));
        Assert.Equal(0.2, config.UsedDropShare);
        Assert.Equal(5, config.UsedFrames);

        WriteThresholds("""{ "usedDropShare": 1.5, "usedFrames": 0 }""");
        var defaults = DetectorFactory.QuickslotConfig(Profile(Template(SkillId, CellR)), QuickslotThresholds.Load(_root));
        Assert.Equal(QuickslotWatchConfig.DefaultUsedDropShare, defaults.UsedDropShare);
        Assert.Equal(QuickslotWatchConfig.DefaultUsedFrames, defaults.UsedFrames);
    }

    /// <summary><paramref name="frame"/> with the pixels inside <paramref name="box"/> scaled by <paramref name="factor"/> (a cooldown overlay stand-in).</summary>
    private static CapturedFrame Darkened(CapturedFrame frame, CalRect box, double factor)
    {
        var pixels = frame.Pixels.ToArray();
        for (var y = box.Y; y < box.Y + box.Height; y++)
        {
            for (var x = box.X; x < box.X + box.Width; x++)
            {
                var i = y * frame.Stride + x * 4;
                for (var c = 0; c < 3; c++)
                {
                    pixels[i + c] = (byte)(pixels[i + c] * factor);
                }
            }
        }
        return new CapturedFrame(frame.Width, frame.Height, frame.Stride, pixels, frame.Timestamp);
    }
}
