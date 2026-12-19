using System.IO;
using MapleOverlay.App.Pipeline;
using MapleOverlay.Calibration;
using MapleOverlay.Core.Detection;
using MapleOverlay.Core.Events;
using MapleOverlay.TestSupport;

namespace MapleOverlay.App.Tests.Pipeline;

/// <summary>The read rate reaches the capture, and a change applies while the pipeline exists (no restart).</summary>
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

    private LivePipeline Create(ReadRate? rate)
    {
        var ui = new ManualUiDispatcher();
        return LivePipeline.Create(
            new FakeClock(), new EventBus(ui), ui, new CalibrationProfileStore(_root),
            new InMemorySettingsSection("calibration"), rate: rate);
    }

    [Fact]
    public void Without_a_setting_the_capture_reads_15_times_a_second()
    {
        using var pipeline = Create(null);

        Assert.Equal(15, pipeline.Capture.FramesPerSecond);
        Assert.Equal(15, pipeline.Rate.FramesPerSecond);
    }

    [Fact]
    public void The_saved_rate_is_the_capture_rate_and_a_change_applies_to_the_capture_and_the_detectors()
    {
        using var pipeline = Create(new ReadRate(8));
        Assert.Equal(8, pipeline.Capture.FramesPerSecond);

        pipeline.SetReadRate(30);

        Assert.Equal(30, pipeline.Capture.FramesPerSecond);
        Assert.Equal(12, pipeline.Rate.Frames(6));
    }

    [Fact]
    public void A_rate_out_of_range_is_kept_within_it()
    {
        using var pipeline = Create(null);

        pipeline.SetReadRate(120);

        Assert.Equal(ReadRate.Max, pipeline.Capture.FramesPerSecond);
    }
}
