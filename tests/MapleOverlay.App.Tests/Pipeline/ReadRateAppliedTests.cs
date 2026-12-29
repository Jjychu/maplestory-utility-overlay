using System.IO;
using MapleOverlay.App.Pipeline;
using MapleOverlay.App.Settings;
using MapleOverlay.Calibration;
using MapleOverlay.Core.Detection;
using MapleOverlay.Core.Events;
using MapleOverlay.TestSupport;
using MapleOverlay.Vision.BossBar;
using MapleOverlay.Vision.BuffBar;
using MapleOverlay.Vision.Quickslot;

namespace MapleOverlay.App.Tests.Pipeline;

/// <summary>The read rate and the per-group check rates reach the capture and the detectors, and a change applies while running.</summary>
public sealed class ReadRateAppliedTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "mapleoverlay-rate-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_root))
        {
            Directory.Delete(_root, recursive: true);
        }
    }

    private LivePipeline Create(DetectionRates? rates)
    {
        var ui = new ManualUiDispatcher();
        return LivePipeline.Create(
            new FakeClock(), new EventBus(ui), ui, new CalibrationProfileStore(_root),
            new InMemorySettingsSection("calibration"), rates: rates);
    }

    [Fact]
    public void Without_a_setting_the_capture_reads_15_times_a_second_and_every_detector_checks_every_frame()
    {
        using var pipeline = Create(null);

        Assert.Equal(15, pipeline.Capture.FramesPerSecond);
        foreach (var family in Enum.GetValues<DetectorFamily>())
        {
            Assert.Equal(1, pipeline.Rates.Every(family));
            Assert.Equal(15, pipeline.Rates.For(family).FramesPerSecond);
        }
    }

    [Fact]
    public void The_saved_rate_is_the_capture_rate_and_a_change_applies_to_the_capture_and_the_detectors()
    {
        using var pipeline = Create(new DetectionRates(new ReadRateSettings { FramesPerSecond = 8 }));
        Assert.Equal(8, pipeline.Capture.FramesPerSecond);

        pipeline.SetRates(new ReadRateSettings { FramesPerSecond = 30, BuffBarChecksPerSecond = 10 });

        Assert.Equal(30, pipeline.Capture.FramesPerSecond);
        Assert.Equal(3, pipeline.Rates.Every(DetectorFamily.BuffBar));
        Assert.Equal(10, pipeline.Rates.For(DetectorFamily.BuffBar).FramesPerSecond);
        Assert.Equal(15, pipeline.Rates.For(DetectorFamily.BossBar).FramesPerSecond); // the default 15 a second
        Assert.Equal(2, pipeline.Rates.Every(DetectorFamily.BossBar));
    }

    [Fact]
    public void A_rate_out_of_range_means_15()
    {
        using var pipeline = Create(null);

        pipeline.SetRates(new ReadRateSettings { FramesPerSecond = 120 });

        Assert.Equal(15, pipeline.Capture.FramesPerSecond);
    }

    [Fact]
    public void A_detector_never_checks_more_often_than_the_read_rate()
    {
        var rates = new DetectionRates(new ReadRateSettings { FramesPerSecond = 8 }); // checks default to every frame

        Assert.Equal(1, rates.Every(DetectorFamily.Quickslots));
        Assert.Equal(8, rates.For(DetectorFamily.Quickslots).FramesPerSecond);

        rates.Update(new ReadRateSettings { FramesPerSecond = 15, QuickslotChecksPerSecond = 5 });
        Assert.Equal(3, rates.Every(DetectorFamily.Quickslots));
        Assert.Equal(5, rates.For(DetectorFamily.Quickslots).FramesPerSecond);
    }

    [Fact]
    public void Detectors_are_grouped_and_the_default_search_and_bind_timings_are_todays_frames_at_15()
    {
        Assert.Equal(DetectorFamily.Quickslots, DetectionRates.FamilyOf(QuickslotReadyFlashDetector.DetectorId));
        Assert.Equal(DetectorFamily.Quickslots, DetectionRates.FamilyOf(CooldownReadyDetector.DetectorId));
        Assert.Equal(DetectorFamily.BuffBar, DetectionRates.FamilyOf(BuffBarDetector.DetectorId));
        Assert.Equal(DetectorFamily.BossBar, DetectionRates.FamilyOf(BossBindDetector.DetectorId));
        Assert.Equal(DetectorFamily.BossBar, DetectionRates.FamilyOf(BossHpDetector.DetectorId));
        Assert.Null(DetectionRates.FamilyOf(MapleOverlay.Vision.BattleAnalysis.BattleAnalysisDetector.DetectorId)); // times its own looks
        Assert.Null(DetectionRates.FamilyOf("scaled-match-watcher"));

        var rates = new DetectionRates();
        var buff = rates.For(DetectorFamily.BuffBar);
        Assert.Equal(6, buff.Frames(rates.SearchEveryFramesAt15("any")!.Value));
        Assert.Equal(1, buff.Frames(rates.SearchEveryFramesAt15(MapleOverlay.Features.Fatal.FatalModule.FatalIconId)!.Value));
        Assert.Equal(6, rates.BindEndWaitFramesAt15());
    }

    [Fact]
    public void The_pipeline_runs_a_detector_on_every_nth_frame_and_follows_a_change_at_once()
    {
        var every = 3;
        var detector = new FakeDetector("buff-bar");
        var other = new FakeDetector("other");
        var pipeline = new DetectionPipeline(new RecordingEvents()) { CheckEvery = id => id == "buff-bar" ? every : 1 };
        pipeline.SetDetectors([detector, other]);

        for (var i = 0; i < 9; i++)
        {
            pipeline.OnFrame(Frames.Blank());
        }
        Assert.Equal(3, detector.Frames);
        Assert.Equal(9, other.Frames);

        every = 1;
        pipeline.OnFrame(Frames.Blank());
        Assert.Equal(4, detector.Frames);
    }
}
