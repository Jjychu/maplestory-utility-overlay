using System.IO;
using MapleOverlay.App.Calibration;
using MapleOverlay.App.Overlay;
using MapleOverlay.App.Pipeline;
using MapleOverlay.App.Settings;
using MapleOverlay.Calibration;
using MapleOverlay.Core;
using MapleOverlay.Core.Calibration;
using MapleOverlay.TestSupport;
using MapleOverlay.Vision.BattleAnalysis;
using MapleOverlay.Vision.BossBar;
using PixelRect = MapleOverlay.Calibration.PixelRect;

namespace MapleOverlay.App.Tests.Pipeline;

/// <summary>The Battle Analysis and boss HP detectors are there only while a module wants them, and change nothing otherwise.</summary>
public sealed class FightReadingsLoadingTests : IDisposable
{
    private static readonly PixelSize Client = new(1280, 720);
    private readonly string _root = Path.Combine(Path.GetTempPath(), "MapleOverlayTests", Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_root))
        {
            Directory.Delete(_root, recursive: true);
        }
    }

    private static IconTemplate Icon(string id) => new(
        id, id, [], new PixelRect(0, 0, 32, 32),
        new TemplateImage(32, 32, Enumerable.Range(0, 32 * 32 * 4).Select(i => (byte)(i * 7 % 251)).ToArray()));

    /// <summary>A store with a calibration for 1280x720: a buff bar and the bind icon.</summary>
    private CalibrationProfileStore Calibrated()
    {
        var store = new CalibrationProfileStore(_root);
        store.Save(new CalibrationProfile(
            new ProfileKey(Client, "default"), new PixelSize(32, 32),
            new Dictionary<string, PixelRect> { [KnownRegions.BuffBar] = new(900, 0, 300, 100) }, [Icon(BossBindDetector.IconId)]));
        return store;
    }

    private static DetectorLoad Load(CalibrationProfileStore store, bool? on, PixelSize? client = null, string uiScale = "default") =>
        new ProfileDetectorLoader(
            store, () => uiScale, bossFight: new BossFightTracker(), quickslotBar: new Vision.Quickslot.QuickslotBarTracker(),
            fightReadings: on is { } value ? () => value : null).Load(client ?? Client);

    private static IEnumerable<string> Ids(DetectorLoad load) => load.Detectors.Select(d => d.Id);

    private static IReadOnlyList<ClientRect>? RegionsOf(DetectorLoad load)
    {
        var pipeline = new DetectionPipeline(new RecordingEvents());
        pipeline.SetDetectors(load.Detectors, Client);
        return pipeline.Regions;
    }

    [Fact]
    public void Off_the_detectors_and_what_capture_reads_are_as_without_the_module()
    {
        var store = Calibrated();
        var before = Load(store, on: null);
        var off = Load(store, on: false);

        Assert.Equal(["quickslot-bar", "buff-bar", "boss-hp-bar", "boss-bind"], Ids(before));
        Assert.Equal(Ids(before), Ids(off));
        Assert.Equal(before.Regions, off.Regions);
        Assert.Equal(before.Message, off.Message);
        Assert.Equal(RegionsOf(before), RegionsOf(off));
    }

    [Fact]
    public void On_the_hp_reader_follows_the_boss_bar_and_the_analysis_reader_comes_last()
    {
        Assert.Equal(
            ["quickslot-bar", "buff-bar", "boss-hp-bar", BossHpDetector.DetectorId, "boss-bind", BattleAnalysisDetector.DetectorId],
            Ids(Load(Calibrated(), on: true)));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Cooldowns_that_go_up_are_looked_for_only_when_on(bool on)
    {
        var store = new CalibrationProfileStore(_root);
        var cell = new PixelRect(900, 600, 32, 32);
        var icon = new IconTemplate("skill", "skill", [KnownRegions.Quickslots], cell, Icon("skill").Image);
        store.Save(new CalibrationProfile(
            new ProfileKey(Client, "default"), new PixelSize(32, 32),
            new Dictionary<string, PixelRect> { [KnownRegions.Quickslots] = new(890, 590, 300, 80) }, [icon]));

        var load = new ProfileDetectorLoader(
            store, () => "default", watches: () => [new QuickslotWatch("skill", null, null)], bossFight: new BossFightTracker(), fightReadings: () => on).Load(Client);

        Assert.Contains(Vision.Quickslot.QuickslotReadyFlashDetector.DetectorId, Ids(load));
        Assert.Equal(on, Ids(load).Contains(Vision.Quickslot.CooldownRestartDetector.DetectorId));
    }

    [Fact]
    public void Without_any_calibration_they_are_there_with_the_boss_bar_and_only_when_on()
    {
        var store = new CalibrationProfileStore(_root);

        Assert.Empty(Load(store, on: false).Detectors);
        var load = Load(store, on: true);
        Assert.Equal(["quickslot-bar", "boss-hp-bar", BossHpDetector.DetectorId, BattleAnalysisDetector.DetectorId], Ids(load));
        Assert.Null(load.Profile);
        Assert.Contains("no calibration", load.Message);
    }

    [Fact]
    public void A_scale_the_readers_cannot_read_is_as_if_the_module_were_off()
    {
        var store = new CalibrationProfileStore(_root);
        var fullHd = new PixelSize(1920, 1080);

        Assert.Empty(Load(store, on: true, fullHd).Detectors); // Default draws the UI at 1.4 there
        Assert.Contains(BossHpDetector.DetectorId, Ids(Load(store, on: true, fullHd, "ideal")));
    }

    [Fact]
    public void The_question_to_calibrate_still_comes_while_the_readers_run()
    {
        var store = new CalibrationProfileStore(_root);
        var asked = 0;
        var needs = new CalibrationRequirements([new RegionRequirement(KnownRegions.BuffBar, "Buff bar")], []);
        var prompt = new RecalibrationPrompt(
            store, new InMemorySettingsSection(), new InMemorySettingsSection(), () => needs,
            _ => { asked++; return new CalibrationPromptAnswer(false, false); }, () => { });
        var controller = new PipelineController(
            new StubGameWindowTracker(GameStates.Visible()), new FakeCaptureRunner(),
            new ProfileDetectorLoader(store, () => "default", bossFight: new BossFightTracker(), fightReadings: () => true),
            new DetectionPipeline(new RecordingEvents()));
        controller.Start();

        Assert.Equal(PipelineStatus.Running, controller.Status);
        Assert.True(prompt.Check(Client));
        Assert.Equal(1, asked);
        Assert.True(HomeStatus.Calibration(store, GameStates.Visible(), "default", needs).Warning);
    }

    [Fact]
    public void Switching_the_module_counts_as_a_change_of_what_the_detectors_are_built_from()
    {
        var on = false;
        var inputs = new DetectorInputs(() => "bar", () => [], () => [], fightReadings: () => on);
        Assert.False(inputs.Changed());

        on = true;
        Assert.True(inputs.Changed());
        Assert.False(inputs.Changed());

        on = false;
        Assert.True(inputs.Changed());
    }
}
