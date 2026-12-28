using MapleOverlay.App.Alerts;
using MapleOverlay.App.Overlay;
using MapleOverlay.App.Pipeline;
using MapleOverlay.Calibration;
using MapleOverlay.Core;
using MapleOverlay.Core.Alerts;
using MapleOverlay.Core.Calibration;
using MapleOverlay.Core.Detection;
using MapleOverlay.Core.Events;
using CalRect = MapleOverlay.Calibration.PixelRect;

namespace MapleOverlay.App.Tests.Pipeline;

/// <summary>
/// What lets a glow stop on time: the cell's ready level from its calibration template, <c>DetectionPaused</c> when
/// detection stops or starts over, and the glow length a caller asks for.
/// </summary>
public class GlowStopTests
{
    private static readonly CalRect CellR = new(814, 640, 32, 32);

    private readonly StubGameWindowTracker _tracker = new(GameWindowState.NotFound);
    private readonly FakeCaptureRunner _capture = new();
    private readonly FakeDetectorLoader _loader = new();
    private readonly RecordingEvents _events = new();
    private readonly DetectionPipeline _pipeline;

    public GlowStopTests()
    {
        _pipeline = new DetectionPipeline(_events);
    }

    private PipelineController Create()
    {
        var controller = new PipelineController(_tracker, _capture, _loader, _pipeline);
        controller.Start();
        return controller;
    }

    private IEnumerable<DetectionPaused> Paused => _events.Events.OfType<DetectionPaused>();

    [Fact]
    public void Starting_detection_reports_no_pause()
    {
        Create();
        _tracker.Update(GameStates.Visible());

        Assert.Empty(Paused);
    }

    [Fact]
    public void Minimizing_reports_a_pause_stamped_with_the_last_frame_and_resuming_does_not()
    {
        Create();
        _tracker.Update(GameStates.Visible());
        _pipeline.OnFrame(new CapturedFrame(1, 1, 4, new byte[4], TimeSpan.FromSeconds(7)));

        _tracker.Update(GameStates.Minimized());
        Assert.Equal([new DetectionPaused(TimeSpan.FromSeconds(7))], Paused);

        _tracker.Update(GameStates.Visible());
        Assert.Single(Paused);
    }

    [Fact]
    public void Turning_detection_off_or_losing_the_game_reports_a_pause()
    {
        var controller = Create();
        _tracker.Update(GameStates.Visible());

        controller.SetEnabled(false);
        Assert.Single(Paused);

        controller.SetEnabled(true);
        _tracker.Update(GameWindowState.NotFound);
        Assert.Equal(2, Paused.Count());
    }

    [Fact]
    public void Rebuilding_the_detectors_while_running_reports_a_pause()
    {
        var controller = Create();
        _tracker.Update(GameStates.Visible());

        controller.Reload(); // a profile was saved
        Assert.Single(Paused);

        _tracker.Update(GameStates.Visible(width: 1920, height: 1080)); // new client size
        Assert.Equal(2, Paused.Count());
    }

    [Fact]
    public void Nothing_is_reported_while_detection_was_not_running()
    {
        var controller = Create();
        controller.SetEnabled(false);
        _tracker.Update(GameStates.Visible());
        _tracker.Update(GameStates.Minimized());
        controller.Reload();

        Assert.Empty(Paused);
    }

    [Fact]
    public void The_watched_cell_gets_its_ready_level_from_its_calibration_template()
    {
        var config = DetectorFactory.QuickslotConfig(Profile(Template("skill-notifier-1", CellR, grey: 120)));

        Assert.Equal(120, Assert.Single(config.Cells).ReadyLevel!.Value, 6);
    }

    [Fact]
    public void A_black_flash_bright_or_resampled_template_gives_no_ready_level()
    {
        var config = DetectorFactory.QuickslotConfig(Profile(
            Template("skill-notifier-1", CellR, grey: 0),
            Template("skill-notifier-2", CellR with { X = 849 }, grey: 230),
            Template("skill-notifier-3", CellR with { X = 884 }, grey: 120, imageSide: 16)));

        Assert.All(config.Cells, c => Assert.Null(c.ReadyLevel));
    }

    [Fact]
    public void A_flash_bright_check_follows_the_threshold_override()
    {
        // 190 grey is above the default flash threshold (180), so it looks like the flash: no level...
        Assert.Null(Assert.Single(DetectorFactory.QuickslotConfig(Profile(Template("skill-notifier-1", CellR, grey: 190))).Cells).ReadyLevel);

        // ...but with the flash threshold raised to 230 a 190 icon is an icon at rest.
        var thresholds = new QuickslotThresholds { ThresholdOverride = 230 };
        var cell = Assert.Single(DetectorFactory.QuickslotConfig(Profile(Template("skill-notifier-1", CellR, grey: 190)), thresholds).Cells);
        Assert.Equal(190, cell.ReadyLevel!.Value, 6);
    }

    [Fact]
    public void A_very_bright_icon_that_rests_above_the_re_arm_level_still_gets_its_ready_level()
    {
        // Seen in game: a skill resting at grey 171, between the re-arm level (165) and the flash threshold (180).
        var cell = Assert.Single(DetectorFactory.QuickslotConfig(Profile(Template("skill-notifier-1", CellR, grey: 171))).Cells);

        Assert.Equal(171, cell.ReadyLevel!.Value, 6);
    }

    [Fact]
    public void A_slot_with_two_looks_becomes_one_cell_listing_both_with_their_own_ready_level()
    {
        var key = new ProfileKey(new PixelSize(1280, 720), "default");
        var grid = new QuickslotGrid(1, 709, 640, 15);
        var dark = new TemplateImageData(2, 2, Enumerable.Repeat((byte)100, 16).ToArray());
        var bright = new TemplateImageData(2, 2, Enumerable.Repeat((byte)140, 16).ToArray());
        QuickslotWatch[] watches =
        [
            new("main", new QuickslotSlot(0, 3), dark, Looks: [new("main", dark), new("alt", bright)]),
            new("lone", new QuickslotSlot(1, 3), dark),
        ];

        var cells = DetectorFactory.QuickslotConfig(key, null, grid, watches).Cells;

        var pair = cells.Single(c => c.SkillId == "main");
        Assert.Equal(["main", "alt"], pair.Looks!.Select(l => l.SkillId));
        Assert.Equal([100d, 140d], pair.Looks!.Select(l => l.ReadyLevel!.Value));
        Assert.Null(cells.Single(c => c.SkillId == "lone").Looks);
    }

    [Fact]
    public void A_glow_lasts_the_callers_length_clamped_else_the_alerts_page_length()
    {
        var settings = new AlertSettings { FlashMilliseconds = 2500 };

        Assert.Equal(TimeSpan.FromMilliseconds(2500), FlashService.ResolveLength(null, settings));
        Assert.Equal(TimeSpan.FromSeconds(60), FlashService.ResolveLength(TimeSpan.FromSeconds(60), settings));
        Assert.Equal(FlashService.MinLength, FlashService.ResolveLength(TimeSpan.Zero, settings));
        Assert.Equal(FlashService.MaxLength, FlashService.ResolveLength(TimeSpan.FromDays(2), settings));
    }

    private static CalibrationProfile Profile(params IconTemplate[] templates) => new(
        new ProfileKey(new PixelSize(1280, 720), "default"),
        new PixelSize(32, 32),
        new Dictionary<string, CalRect> { [KnownRegions.Quickslots] = new(708, 638, 527, 70) },
        templates);

    private static IconTemplate Template(string id, CalRect source, byte grey, int? imageSide = null)
    {
        var w = imageSide ?? source.Width;
        var h = imageSide ?? source.Height;
        var pixels = new byte[w * h * 4];
        for (var i = 0; i < pixels.Length; i += 4)
        {
            pixels[i] = pixels[i + 1] = pixels[i + 2] = grey;
            pixels[i + 3] = 255;
        }
        return new IconTemplate(id, id, [KnownRegions.Quickslots], source, new TemplateImage(w, h, pixels));
    }
}
