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
}
