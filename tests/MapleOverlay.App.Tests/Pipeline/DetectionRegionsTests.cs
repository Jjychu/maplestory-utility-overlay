using MapleOverlay.App.Overlay;
using MapleOverlay.App.Pipeline;
using MapleOverlay.Calibration;
using MapleOverlay.Core;
using MapleOverlay.Core.Detection;

namespace MapleOverlay.App.Tests.Pipeline;

/// <summary>What capture is asked to read back: the union of what the detectors (and the UI-size watcher) read.</summary>
public class DetectionRegionsTests
{
    private static readonly PixelSize Client = new(1000, 500);

    private static FakeDetector Reads(string id, params ClientRect[] rects) => new(id, regions: () => rects);

    [Fact]
    public void Capture_is_told_the_merged_rectangles_of_the_detectors()
    {
        var told = new List<IReadOnlyList<ClientRect>?>();
        var pipeline = new DetectionPipeline(new RecordingEvents()) { RegionsChanged = told.Add };

        pipeline.SetDetectors([Reads("a", new ClientRect(100, 100, 40, 20)), Reads("b", new ClientRect(130, 100, 40, 20))], Client);

        var single = Assert.Single(told);
        Assert.Equal([new ClientRect(98, 98, 74, 24)], single);
        Assert.Same(single, pipeline.Regions);
    }

    [Fact]
    public void Without_a_client_size_or_with_a_detector_that_reads_anywhere_the_whole_frame_is_read()
    {
        var told = new List<IReadOnlyList<ClientRect>?>();
        var pipeline = new DetectionPipeline(new RecordingEvents()) { RegionsChanged = told.Add };

        pipeline.SetDetectors([Reads("a", new ClientRect(1, 1, 5, 5))]); // no size
        pipeline.SetDetectors([Reads("a", new ClientRect(1, 1, 5, 5)), new FakeDetector("anywhere")], Client);

        Assert.Null(pipeline.Regions);
        Assert.Empty(told); // it was null before and still is: nothing to tell
    }

    [Fact]
    public void A_detector_that_fails_to_say_what_it_reads_gets_the_whole_frame_and_is_reported()
    {
        var errors = new List<string>();
        var pipeline = new DetectionPipeline(new RecordingEvents(), (id, _) => errors.Add(id));

        pipeline.SetDetectors(
            [Reads("a", new ClientRect(1, 1, 5, 5)), new FakeDetector("bad", regions: () => throw new InvalidOperationException("boom"))],
            Client);

        Assert.Null(pipeline.Regions);
        Assert.Equal(["bad"], errors);
    }

    [Fact]
    public void Extra_areas_are_read_too_even_with_no_detectors()
    {
        var pipeline = new DetectionPipeline(new RecordingEvents())
        {
            ExtraRegions = size => [new ClientRect(0, size.Height - 40, size.Width, 40)],
        };

        pipeline.SetDetectors([], Client);

        Assert.Equal([new ClientRect(0, 458, 1000, 42)], pipeline.Regions);
    }

    [Fact]
    public void Refreshing_after_the_extra_areas_change_tells_capture_and_an_unchanged_answer_tells_nothing()
    {
        var wanted = false;
        var told = new List<IReadOnlyList<ClientRect>?>();
        var pipeline = new DetectionPipeline(new RecordingEvents())
        {
            RegionsChanged = told.Add,
            ExtraRegions = _ => wanted ? [new ClientRect(0, 450, 100, 20)] : [],
        };
        pipeline.SetDetectors([Reads("a", new ClientRect(500, 10, 50, 50))], Client);
        told.Clear();

        pipeline.RefreshRegions();
        Assert.Empty(told);

        wanted = true;
        pipeline.RefreshRegions();
        Assert.Equal(2, Assert.Single(told)!.Count);

        pipeline.RefreshRegions();
        Assert.Single(told); // same rectangles: the list capture holds stays
    }

    [Fact]
    public void The_same_rectangles_keep_the_list_capture_already_has_when_the_detectors_are_swapped()
    {
        var told = new List<IReadOnlyList<ClientRect>?>();
        var pipeline = new DetectionPipeline(new RecordingEvents()) { RegionsChanged = told.Add };
        pipeline.SetDetectors([Reads("a", new ClientRect(10, 10, 10, 10))], Client);
        var first = pipeline.Regions;

        pipeline.SetDetectors([Reads("b", new ClientRect(10, 10, 10, 10))], Client);

        Assert.Same(first, pipeline.Regions);
        Assert.Single(told);
    }

    [Fact]
    public void A_frame_read_for_older_rectangles_is_skipped_until_one_read_for_the_new_ones()
    {
        var pipeline = new DetectionPipeline(new RecordingEvents());
        var detector = Reads("a", new ClientRect(10, 10, 10, 10));
        pipeline.SetDetectors([detector], Client);
        var current = pipeline.Regions;
        IReadOnlyList<ClientRect> older = [new ClientRect(300, 300, 10, 10)];
        var pixels = new byte[1000 * 500 * 4];

        pipeline.OnFrame(new CapturedFrame(1000, 500, 4000, pixels, TimeSpan.Zero, older));
        Assert.Equal(0, pipeline.FramesProcessed);

        pipeline.OnFrame(new CapturedFrame(1000, 500, 4000, pixels, TimeSpan.Zero, current));
        Assert.Equal(1, pipeline.FramesProcessed);
    }

    [Fact]
    public void A_whole_frame_is_good_for_any_rectangles()
    {
        var pipeline = new DetectionPipeline(new RecordingEvents());
        pipeline.SetDetectors([Reads("a", new ClientRect(10, 10, 10, 10))], Client);

        pipeline.OnFrame(new CapturedFrame(1000, 500, 4000, new byte[1000 * 500 * 4], TimeSpan.Zero));

        Assert.Equal(1, pipeline.FramesProcessed);
    }

    [Fact]
    public void The_controller_gives_the_pipeline_the_client_size_the_detectors_were_loaded_for()
    {
        var tracker = new StubGameWindowTracker(GameStates.Visible(width: 1000, height: 500));
        var pipeline = new DetectionPipeline(new RecordingEvents());
        var loader = new FakeDetectorLoader { Detectors = _ => [Reads("a", new ClientRect(100, 100, 40, 20))] };
        using var controller = new PipelineController(tracker, new FakeCaptureRunner(), loader, pipeline);

        controller.Start();

        Assert.Equal([new ClientRect(98, 98, 44, 24)], pipeline.Regions);
    }
}
