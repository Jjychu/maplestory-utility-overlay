using MapleOverlay.App.Overlay;
using MapleOverlay.App.Pipeline;
using MapleOverlay.Core.Detection;
using MapleOverlay.Core.Events;

namespace MapleOverlay.App.Tests.Pipeline;

/// <summary>
/// <c>DetectionPaused</c> against the detectors' own events while the capture thread runs: after everything the old
/// detectors publish, before anything the new ones do.
/// </summary>
public class PauseOrderTests
{
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(10);

    private readonly StubGameWindowTracker _tracker = new(GameWindowState.NotFound);
    private readonly FakeDetectorLoader _loader = new();
    private readonly RecordingEvents _events = new();
    private readonly DetectionPipeline _pipeline;
    private int _generation;

    public PauseOrderTests()
    {
        _pipeline = new DetectionPipeline(_events);
        // Each load's detector says which load it came from, on every frame.
        _loader.Detectors = _ => [Publishing($"ready-{++_generation}")];
    }

    private static FakeDetector Publishing(string skillId, Action? first = null) =>
        new("fake", (frame, events) =>
        {
            first?.Invoke();
            events.Publish(new SkillReady(skillId, frame.Timestamp));
        });

    private IEnumerable<string> Published => _events.Events.Select(e => e switch
    {
        SkillReady ready => ready.SkillId,
        DetectionPaused paused => paused.Resumes ? "paused, resumes" : "paused",
        _ => e.GetType().Name,
    });

    private PipelineController Running(ICaptureRunner capture)
    {
        var controller = new PipelineController(_tracker, capture, _loader, _pipeline);
        controller.Start();
        _tracker.Update(GameStates.Visible());
        _events.Events.Clear();
        return controller;
    }

    /// <summary>Delivers a frame every time capture is told to run, as the live capture thread could at any time.</summary>
    private sealed class EagerCapture(DetectionPipeline pipeline) : ICaptureRunner
    {
        public bool IsRunning { get; private set; }

        public void Start()
        {
            IsRunning = true;
            pipeline.OnFrame(Frames.Blank());
        }

        public void Stop() => IsRunning = false;
    }

    [Fact]
    public void A_reload_reports_the_pause_before_the_new_detectors_publish()
    {
        var controller = Running(new EagerCapture(_pipeline));

        controller.Reload();

        Assert.Equal(["paused, resumes", "ready-2"], Published);
    }

    [Fact]
    public void A_reload_waits_for_the_old_detectors_frame_so_nothing_of_theirs_follows_the_pause()
    {
        using var inFrame = new ManualResetEventSlim();
        using var release = new ManualResetEventSlim();
        _loader.Detectors = _ => ++_generation == 1
            ? [Publishing("old", () => { inFrame.Set(); release.Wait(Timeout); })]
            : [Publishing("new")];
        var controller = Running(new FakeCaptureRunner());
        var capture = new Thread(() => _pipeline.OnFrame(Frames.Blank()));
        capture.Start();
        Assert.True(inFrame.Wait(Timeout));

        var reload = new Thread(controller.Reload);
        reload.Start();
        Assert.False(reload.Join(TimeSpan.FromMilliseconds(200)), "the reload didn't wait for the frame");
        release.Set();
        Assert.True(reload.Join(Timeout));
        Assert.True(capture.Join(Timeout));
        _pipeline.OnFrame(Frames.Blank());

        Assert.Equal(["old", "paused, resumes", "new"], Published);
    }

    public enum Stop
    {
        SwitchedOff,
        Minimized,
        GameLost,
        CalibrationGone,
    }

    [Theory]
    [InlineData(Stop.SwitchedOff)]
    [InlineData(Stop.Minimized)]
    [InlineData(Stop.GameLost)]
    [InlineData(Stop.CalibrationGone)]
    public void Stopping_reports_a_pause_that_does_not_resume_once_capture_has_stopped(Stop how)
    {
        var capture = new FakeCaptureRunner();
        var running = new List<bool>();
        var events = new PublishHook(_events, () => running.Add(capture.IsRunning));
        var pipeline = new DetectionPipeline(events);
        var controller = new PipelineController(_tracker, capture, _loader, pipeline);
        controller.Start();
        _tracker.Update(GameStates.Visible());

        switch (how)
        {
            case Stop.SwitchedOff:
                controller.SetEnabled(false);
                break;
            case Stop.Minimized:
                _tracker.Update(GameStates.Minimized());
                break;
            case Stop.GameLost:
                _tracker.Update(GameWindowState.NotFound);
                break;
            default:
                _loader.Detectors = _ => null;
                controller.Reload();
                break;
        }

        Assert.Equal(["paused"], Published);
        Assert.Equal([false], running);
    }

    [Fact]
    public void A_resize_reports_a_pause_that_resumes_and_coming_back_from_a_stop_reports_none()
    {
        var controller = Running(new FakeCaptureRunner());

        _tracker.Update(GameStates.Visible(width: 1920, height: 1080));
        Assert.Equal(["paused, resumes"], Published);

        controller.SetEnabled(false);
        _events.Events.Clear();
        controller.Reload(); // new detectors while nothing runs
        controller.SetEnabled(true);

        Assert.Empty(Published);
    }

    private sealed class PublishHook(IEventPublisher inner, Action onPublish) : IEventPublisher
    {
        public void Publish(IOverlayEvent evt)
        {
            onPublish();
            inner.Publish(evt);
        }
    }
}
