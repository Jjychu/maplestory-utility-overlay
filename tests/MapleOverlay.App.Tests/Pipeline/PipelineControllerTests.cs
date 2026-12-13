using MapleOverlay.App.Overlay;
using MapleOverlay.App.Pipeline;
using MapleOverlay.Calibration;

namespace MapleOverlay.App.Tests.Pipeline;

public class PipelineControllerTests
{
    private readonly StubGameWindowTracker _tracker = new(GameWindowState.NotFound);
    private readonly FakeCaptureRunner _capture = new();
    private readonly FakeDetectorLoader _loader = new();
    private readonly DetectionPipeline _pipeline = new(new RecordingEvents());

    private PipelineController Create()
    {
        var controller = new PipelineController(_tracker, _capture, _loader, _pipeline);
        controller.Start();
        return controller;
    }

    [Fact]
    public void Waits_for_the_game_without_capturing()
    {
        var controller = Create();

        Assert.Equal(PipelineStatus.WaitingForGame, controller.Status);
        Assert.False(_capture.IsRunning);
        Assert.Empty(_loader.Requests);
    }

    [Fact]
    public void Loads_detectors_and_captures_when_the_game_is_visible()
    {
        var controller = Create();

        _tracker.Update(GameStates.Visible());

        Assert.Equal(PipelineStatus.Running, controller.Status);
        Assert.True(_capture.IsRunning);
        Assert.Equal(new[] { new PixelSize(1280, 720) }, _loader.Requests);
        Assert.Single(_pipeline.Detectors);
        Assert.Equal(new PixelSize(1280, 720), controller.LoadedSize);
    }

    [Fact]
    public void Captures_with_nothing_to_detect_when_frames_are_still_wanted()
    {
        var wanted = true;
        var controller = new PipelineController(_tracker, _capture, new ProfileLessLoader(), _pipeline, _ => wanted);
        controller.Start();

        _tracker.Update(GameStates.Visible());
        Assert.Equal(PipelineStatus.NoCalibration, controller.Status);
        Assert.True(_capture.IsRunning);

        wanted = false;
        controller.Reload();
        Assert.False(_capture.IsRunning);
    }

    private sealed class ProfileLessLoader : IDetectorLoader
    {
        public DetectorLoad Load(PixelSize clientSize) => DetectorLoad.None("none");
    }

    [Fact]
    public void Pauses_while_minimized_and_resumes_without_reloading()
    {
        var controller = Create();
        _tracker.Update(GameStates.Visible());

        _tracker.Update(GameStates.Minimized());
        Assert.Equal(PipelineStatus.Minimized, controller.Status);
        Assert.False(_capture.IsRunning);

        _tracker.Update(GameStates.Visible());
        Assert.Equal(PipelineStatus.Running, controller.Status);
        Assert.True(_capture.IsRunning);
        Assert.Single(_loader.Requests);
    }

    [Fact]
    public void Pauses_when_the_game_is_lost_and_loads_fresh_detectors_when_it_returns()
    {
        var controller = Create();
        _tracker.Update(GameStates.Visible());

        _tracker.Update(GameWindowState.NotFound);
        Assert.Equal(PipelineStatus.WaitingForGame, controller.Status);
        Assert.False(_capture.IsRunning);

        _tracker.Update(GameStates.Visible());
        Assert.Equal(2, _loader.Requests.Count);
        Assert.True(_capture.IsRunning);
    }

    [Fact]
    public void Moving_the_game_does_not_reload_but_resizing_does()
    {
        Create();
        _tracker.Update(GameStates.Visible());

        _tracker.Update(GameStates.Visible(x: 400, y: 300));
        Assert.Single(_loader.Requests);

        _tracker.Update(GameStates.Visible(width: 1920, height: 1080));
        Assert.Equal(new[] { new PixelSize(1280, 720), new PixelSize(1920, 1080) }, _loader.Requests);
    }

    [Fact]
    public void Without_a_calibration_there_are_no_detectors_and_no_capture()
    {
        _loader.Detectors = _ => null;
        var controller = Create();

        _tracker.Update(GameStates.Visible());

        Assert.Equal(PipelineStatus.NoCalibration, controller.Status);
        Assert.False(_capture.IsRunning);
        Assert.Empty(_pipeline.Detectors);
    }

    [Fact]
    public void Reload_picks_up_a_newly_saved_calibration()
    {
        var calibrated = false;
        _loader.Detectors = _ => calibrated ? [new FakeDetector("fake")] : null;
        var controller = Create();
        _tracker.Update(GameStates.Visible());
        Assert.Equal(PipelineStatus.NoCalibration, controller.Status);

        calibrated = true;
        controller.Reload();

        Assert.Equal(PipelineStatus.Running, controller.Status);
        Assert.True(_capture.IsRunning);
        Assert.Single(_pipeline.Detectors);
    }

    [Fact]
    public void The_tray_switch_stops_and_restarts_detection()
    {
        var controller = Create();
        _tracker.Update(GameStates.Visible());

        controller.SetEnabled(false);
        Assert.Equal(PipelineStatus.Stopped, controller.Status);
        Assert.False(_capture.IsRunning);

        // Stays stopped through window events.
        _tracker.Update(GameStates.Visible(x: 5));
        Assert.False(_capture.IsRunning);

        controller.SetEnabled(true);
        Assert.Equal(PipelineStatus.Running, controller.Status);
        Assert.True(_capture.IsRunning);
    }

    [Fact]
    public void Dispose_stops_capture_and_following_the_game()
    {
        var controller = Create();
        _tracker.Update(GameStates.Visible());

        controller.Dispose();
        Assert.False(_capture.IsRunning);

        _tracker.Update(GameStates.Visible(x: 9));
        Assert.False(_capture.IsRunning);
    }

    [Fact]
    public void Status_text_describes_every_state()
    {
        var controller = Create();
        Assert.Equal("Waiting for the game", controller.StatusText);
        _tracker.Update(GameStates.Minimized());
        Assert.Equal("Paused: game minimized", controller.StatusText);
        _tracker.Update(GameStates.Visible());
        Assert.Equal("Running", controller.StatusText);
        controller.SetEnabled(false);
        Assert.Equal("Stopped", controller.StatusText);
    }
}
