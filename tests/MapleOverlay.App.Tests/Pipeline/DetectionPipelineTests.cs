using MapleOverlay.App.Pipeline;
using MapleOverlay.Core.Events;

namespace MapleOverlay.App.Tests.Pipeline;

public class DetectionPipelineTests
{
    private sealed record TestEvent(TimeSpan Timestamp) : IOverlayEvent;

    [Fact]
    public void Gives_each_frame_to_every_detector_in_order()
    {
        var events = new RecordingEvents();
        var order = new List<string>();
        var pipeline = new DetectionPipeline(events);
        pipeline.SetDetectors([
            new FakeDetector("a", (_, e) => { order.Add("a"); e.Publish(new TestEvent(TimeSpan.Zero)); }),
            new FakeDetector("b", (_, _) => order.Add("b")),
        ]);

        pipeline.OnFrame(Frames.Blank());

        Assert.Equal(new[] { "a", "b" }, order);
        Assert.Single(events.Events);
        Assert.Equal(1, pipeline.FramesProcessed);
    }

    [Fact]
    public void A_throwing_detector_is_reported_once_and_does_not_stop_the_others()
    {
        var errors = new List<string>();
        var good = new FakeDetector("good");
        var pipeline = new DetectionPipeline(new RecordingEvents(), (id, _) => errors.Add(id));
        pipeline.SetDetectors([new FakeDetector("bad", (_, _) => throw new InvalidOperationException("boom")), good]);

        pipeline.OnFrame(Frames.Blank());
        pipeline.OnFrame(Frames.Blank());

        Assert.Equal(new[] { "bad" }, errors);
        Assert.Equal(2, good.Frames);
    }

    [Fact]
    public void Without_detectors_frames_are_ignored_and_the_list_can_be_swapped()
    {
        var pipeline = new DetectionPipeline(new RecordingEvents());
        pipeline.OnFrame(Frames.Blank());
        Assert.Equal(0, pipeline.FramesProcessed);

        var first = new FakeDetector("first");
        var second = new FakeDetector("second");
        pipeline.SetDetectors([first]);
        pipeline.OnFrame(Frames.Blank());
        pipeline.SetDetectors([second]);
        pipeline.OnFrame(Frames.Blank());

        Assert.Equal((1, 1), (first.Frames, second.Frames));
        Assert.Equal(2, pipeline.FramesProcessed);
        Assert.True(pipeline.AverageMilliseconds >= 0);
    }

    [Fact]
    public void The_slowest_detector_of_the_last_frame_is_named_and_a_slow_frame_line_says_where_the_time_went()
    {
        var pipeline = new DetectionPipeline(new RecordingEvents());
        pipeline.SetDetectors([
            new FakeDetector("quick"),
            new FakeDetector("slow", (_, _) => Thread.Sleep(30)),
        ]);

        pipeline.OnFrame(Frames.Blank());

        Assert.Equal("slow", pipeline.SlowestDetector.Id);
        Assert.InRange(pipeline.SlowestDetector.Milliseconds, 25, 5000);
        Assert.InRange(pipeline.LastMilliseconds, pipeline.SlowestDetector.Milliseconds, 5000);

        var line = CaptureServiceRunner.DescribeSlowFrame(
            new MapleOverlay.Capture.SlowFrame(TimeSpan.Zero, TimeSpan.FromMilliseconds(4), TimeSpan.FromMilliseconds(50)), pipeline, alsoSlow: 3);
        Assert.StartsWith("Slow frame: ", line);
        Assert.Contains("grab 4.0", line);
        Assert.Contains("(slowest slow ", line);
        Assert.Contains("other listeners", line);
        Assert.Contains("3 more slow frames", line);
    }

    [Fact]
    public void Each_current_detector_has_its_own_average_time_in_run_order()
    {
        var pipeline = new DetectionPipeline(new RecordingEvents());
        pipeline.SetDetectors([
            new FakeDetector("slow", (_, _) => Thread.Sleep(20)),
            new FakeDetector("quick"),
        ]);
        Assert.Empty(pipeline.DetectorAverages);

        pipeline.OnFrame(Frames.Blank());
        pipeline.OnFrame(Frames.Blank());

        var averages = pipeline.DetectorAverages;
        Assert.Equal(["slow", "quick"], averages.Select(a => a.Id));
        Assert.InRange(averages[0].Milliseconds, 15, 5000);
        Assert.True(averages[1].Milliseconds < averages[0].Milliseconds);

        pipeline.SetDetectors([new FakeDetector("other")]);
        Assert.Empty(pipeline.DetectorAverages); // a detector no longer running is left out
    }
}
