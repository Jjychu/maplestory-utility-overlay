using MapleOverlay.Core.Calibration;
using MapleOverlay.Core.Detection;
using MapleOverlay.Core.Events;
using MapleOverlay.Vision.Quickslot;

namespace MapleOverlay.Vision.Tests.Quickslot;

/// <summary>Synthetic frames: a small image where each test paints cells to a chosen grey level.</summary>
public class QuickslotDetectorUnitTests
{
    private const int Width = 40;
    private const int Height = 20;
    private static readonly QuickslotBox CellA = new(2, 2, 8, 8);
    private static readonly QuickslotBox CellB = new(20, 2, 8, 8);

    private static CapturedFrame Frame(double seconds, params (QuickslotBox Box, byte Grey)[] cells)
    {
        // Stride padded past the row to check the detector honours it.
        const int stride = Width * 4 + 12;
        var pixels = new byte[stride * Height];
        foreach (var (box, grey) in cells)
        {
            for (var y = box.Y; y < box.Y + box.Height; y++)
            {
                for (var x = box.X; x < box.X + box.Width; x++)
                {
                    var i = y * stride + x * 4;
                    pixels[i] = pixels[i + 1] = pixels[i + 2] = grey;
                    pixels[i + 3] = 255;
                }
            }
        }
        return new CapturedFrame(Width, Height, stride, pixels, TimeSpan.FromSeconds(seconds));
    }

    [Fact]
    public void MeanGrey_of_a_flat_grey_cell_is_that_grey_and_ignores_pixels_outside_the_box()
    {
        var frame = Frame(0, (CellA, 200), (CellB, 50));

        Assert.Equal(200, QuickslotBrightness.MeanGrey(frame, CellA), 3);
        Assert.Equal(50, QuickslotBrightness.MeanGrey(frame, CellB), 3);
    }

    [Fact]
    public void MeanGrey_uses_luma_weights()
    {
        var pixels = new byte[4];
        pixels[2] = 255; // pure red, BGRA
        var frame = new CapturedFrame(1, 1, 4, pixels, TimeSpan.Zero);

        Assert.Equal(0.299 * 255, QuickslotBrightness.MeanGrey(frame, new QuickslotBox(0, 0, 1, 1)), 3);
    }

    [Fact]
    public void MeanGrey_rejects_a_box_outside_the_frame()
    {
        Assert.Throws<ArgumentOutOfRangeException>(
            () => QuickslotBrightness.MeanGrey(Frame(0), new QuickslotBox(35, 0, 8, 8)));
    }

    [Fact]
    public void Hysteresis_band_does_not_re_arm()
    {
        var detector = new QuickslotReadyFlashDetector(new QuickslotWatchSource(
            new QuickslotWatchConfig([new WatchedQuickslotCell("a", CellA)])));
        var events = new RecordingPublisher();

        // Default threshold 180, re-arm below 165.
        foreach (var (t, grey) in new (double, byte)[] { (0, 120), (1, 230), (2, 170), (3, 230), (4, 160), (5, 230) })
        {
            detector.Process(Frame(t, (CellA, grey)), events);
        }

        Assert.Equal(
            [TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(5)],
            events.Events.Cast<SkillReady>().Select(e => e.Timestamp));
    }

    [Fact]
    public void Calibrated_cell_threshold_is_used_per_cell()
    {
        var detector = new QuickslotReadyFlashDetector(new QuickslotWatchSource(new QuickslotWatchConfig(
        [
            new WatchedQuickslotCell("a", CellA, ReadyThreshold: 150),
            new WatchedQuickslotCell("b", CellB),
        ])));
        var events = new RecordingPublisher();

        detector.Process(Frame(0, (CellA, 100), (CellB, 100)), events);
        detector.Process(Frame(1, (CellA, 160), (CellB, 160)), events);

        Assert.Equal(["a"], events.Events.Cast<SkillReady>().Select(e => e.SkillId));
    }

    [Fact]
    public void Swapping_the_config_applies_from_the_next_frame_and_keeps_unchanged_cells_armed()
    {
        var source = new QuickslotWatchSource(new QuickslotWatchConfig([new WatchedQuickslotCell("a", CellA)]));
        var detector = new QuickslotReadyFlashDetector(source);
        var events = new RecordingPublisher();

        detector.Process(Frame(0, (CellA, 100), (CellB, 100)), events);
        source.Current = new QuickslotWatchConfig(
            [new WatchedQuickslotCell("a", CellA), new WatchedQuickslotCell("b", CellB)]);
        detector.Process(Frame(1, (CellA, 230), (CellB, 230)), events);

        // "a" stayed armed; "b" is new and hasn't been seen at rest yet.
        Assert.Equal(["a"], events.Events.Cast<SkillReady>().Select(e => e.SkillId));

        detector.Process(Frame(2, (CellA, 100), (CellB, 100)), events);
        source.Current = QuickslotWatchConfig.Empty;
        detector.Process(Frame(3, (CellA, 230), (CellB, 230)), events);

        Assert.Single(events.Events);
    }

    [Fact]
    public void Moving_a_cell_resets_its_state()
    {
        var source = new QuickslotWatchSource(new QuickslotWatchConfig([new WatchedQuickslotCell("a", CellA)]));
        var detector = new QuickslotReadyFlashDetector(source);
        var events = new RecordingPublisher();

        detector.Process(Frame(0, (CellA, 100), (CellB, 230)), events);
        source.Current = new QuickslotWatchConfig([new WatchedQuickslotCell("a", CellB)]);
        detector.Process(Frame(1, (CellA, 100), (CellB, 230)), events);

        Assert.Empty(events.Events);
    }

    [Fact]
    public void Declares_the_quickslot_region_only()
    {
        var detector = new QuickslotReadyFlashDetector(new QuickslotWatchSource());

        Assert.Equal("quickslot-ready-flash", detector.Id);
        Assert.Equal([KnownRegions.Quickslots], detector.CalibrationRequirements.Regions.Select(r => r.RegionId));
        Assert.Empty(detector.CalibrationRequirements.Icons);
    }

    [Fact]
    public void Config_rejects_bad_input()
    {
        Assert.Throws<ArgumentException>(() => new QuickslotWatchConfig(
            [new WatchedQuickslotCell("a", CellA), new WatchedQuickslotCell("a", CellB)]));
        Assert.Throws<ArgumentException>(() => new QuickslotWatchConfig(
            [new WatchedQuickslotCell(" ", CellA)]));
        Assert.Throws<ArgumentException>(() => new QuickslotWatchConfig(
            [new WatchedQuickslotCell("a", new QuickslotBox(0, 0, 0, 8))]));
        Assert.Throws<ArgumentOutOfRangeException>(() => new QuickslotWatchConfig(
            [new WatchedQuickslotCell("a", CellA, ReadyThreshold: 300)]));
        Assert.Throws<ArgumentOutOfRangeException>(() => new QuickslotWatchConfig([], thresholdOverride: 0));
        Assert.Throws<ArgumentOutOfRangeException>(() => new QuickslotWatchConfig([], rearmMargin: -1));
        Assert.Throws<ArgumentException>(() => new QuickslotWatchConfig([], expectedFrameWidth: 1280));
        Assert.Throws<ArgumentOutOfRangeException>(
            () => new QuickslotWatchConfig([], expectedFrameWidth: 0, expectedFrameHeight: 720));
    }

    [Fact]
    public void ThresholdFor_prefers_override_then_calibrated_then_default()
    {
        var calibrated = new WatchedQuickslotCell("a", CellA, ReadyThreshold: 160);
        var uncalibrated = new WatchedQuickslotCell("b", CellB);

        Assert.Equal(160, new QuickslotWatchConfig([calibrated]).ThresholdFor(calibrated));
        Assert.Equal(QuickslotWatchConfig.DefaultReadyThreshold, new QuickslotWatchConfig([uncalibrated]).ThresholdFor(uncalibrated));
        Assert.Equal(200, new QuickslotWatchConfig([calibrated], thresholdOverride: 200).ThresholdFor(calibrated));
    }

    [Fact]
    public void Calibrator_uses_the_midpoint_between_not_ready_and_flash()
    {
        var result = ReadyFlashCalibrator.Calibrate([110, 70, 98], [230, 200]);

        Assert.Equal(155, result.Threshold);
        Assert.True(result.IsReliable);
        Assert.Equal(110, result.MaxNotReady);
        Assert.Equal(200, result.MinReadyFlash);
    }

    [Fact]
    public void Calibrator_flags_flash_samples_too_close_to_rest()
    {
        var result = ReadyFlashCalibrator.Calibrate([180], [200]);

        Assert.False(result.IsReliable);
    }

    [Fact]
    public void Calibrator_without_flash_samples_stays_above_a_bright_resting_icon()
    {
        Assert.Equal(190, ReadyFlashCalibrator.Calibrate([150]).Threshold);
        Assert.Equal(QuickslotWatchConfig.DefaultReadyThreshold, ReadyFlashCalibrator.Calibrate([100]).Threshold);
        Assert.False(ReadyFlashCalibrator.Calibrate([220]).IsReliable);
    }

    [Fact]
    public void Calibrator_rejects_bad_samples()
    {
        Assert.Throws<ArgumentException>(() => ReadyFlashCalibrator.Calibrate([]));
        Assert.Throws<ArgumentOutOfRangeException>(() => ReadyFlashCalibrator.Calibrate([300]));
        Assert.Throws<ArgumentOutOfRangeException>(() => ReadyFlashCalibrator.Calibrate([100], [double.NaN]));
    }
}
