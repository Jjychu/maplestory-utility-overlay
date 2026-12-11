using MapleOverlay.App.Debug;
using MapleOverlay.App.Overlay;
using MapleOverlay.App.Pipeline;
using MapleOverlay.App.Tray;

namespace MapleOverlay.App.Tests.Pipeline;

public class DebugAndTrayTests
{
    private static PipelineController Controller(StubGameWindowTracker tracker, FakeDetectorLoader? loader = null)
    {
        var controller = new PipelineController(
            tracker, new FakeCaptureRunner(), loader ?? new FakeDetectorLoader(), new DetectionPipeline(new RecordingEvents()));
        controller.Start();
        return controller;
    }

    [Fact]
    public void The_snapshot_lists_region_boxes_and_the_status()
    {
        var controller = Controller(new StubGameWindowTracker(GameStates.Visible()));

        var snapshot = DebugSnapshot.Create(controller);

        var region = Assert.Single(snapshot.Boxes);
        Assert.Equal(new DebugBox(DebugBoxKind.Region, "buff-bar", 1, 2, 3, 4), region);
        Assert.Contains("Running", snapshot.Lines[0]);
        Assert.Contains("1280x720, profile 1280x720_default", snapshot.Lines[1]);
    }

    [Fact]
    public void The_snapshot_explains_a_missing_calibration()
    {
        var loader = new FakeDetectorLoader { Detectors = _ => null };
        var controller = Controller(new StubGameWindowTracker(GameStates.Visible()), loader);

        var snapshot = DebugSnapshot.Create(controller);

        Assert.Empty(snapshot.Boxes);
        Assert.Contains("No calibration", snapshot.Lines[0]);
    }

    [Fact]
    public void The_tray_adds_detection_and_debug_items_when_given_a_pipeline_menu()
    {
        var registry = new MapleOverlay.App.Modules.ModuleRegistry();
        var tracker = new StubGameWindowTracker(GameStates.Visible());
        var overlay = new OverlayController(
            registry, _ => throw new InvalidOperationException(), new ModuleEnablement(new MapleOverlay.TestSupport.InMemorySettingsSection()),
            new WidgetLayout(new MapleOverlay.TestSupport.InMemorySettingsSection()), tracker, new NullView());
        var toggled = 0;
        var debug = 0;

        var menu = TrayMenu.Build(
            overlay, () => { }, () => { }, () => { },
            new PipelineMenu("Paused: game minimized", true, () => toggled++, false, () => debug++));

        Assert.Equal(
            new[] { "Modules", "Edit layout", "Detection: Paused: game minimized", "Debug view", "Settings...", "Calibrate...", "-", "Quit" },
            menu.Select(i => i.Text));
        Assert.True(menu[2].IsChecked);
        Assert.False(menu[3].IsChecked);
        menu[2].OnClick!();
        menu[3].OnClick!();
        Assert.Equal((1, 1), (toggled, debug));
    }

    private sealed class NullView : IOverlayView
    {
        public event EventHandler<WidgetMovedEventArgs>? WidgetMoved { add { } remove { } }

        public event EventHandler<WidgetResizedEventArgs>? WidgetResized { add { } remove { } }

        public event EventHandler? EditDoneRequested { add { } remove { } }

        public void ShowGameWindow(GameWindowState state) { }

        public void AddWidget(string moduleId, string displayName, object? widget, PixelPoint position, double scale = 1) { }

        public void RemoveWidget(string moduleId) { }

        public void SetEditMode(bool editing) { }
    }

    [Fact]
    public void The_debug_window_is_click_through_never_activated_and_only_shows_while_the_game_is_visible()
    {
        StaThread.Run(() =>
        {
            var tracker = new StubGameWindowTracker(GameWindowState.NotFound);
            var controller = Controller(tracker);
            var window = new DebugWindow(tracker, () => DebugSnapshot.Create(controller));
            try
            {
                window.EnsureHandle();
                var style = window.ExtendedStyle;
                Assert.NotEqual(0, style & NativeMethods.WS_EX_TRANSPARENT);
                Assert.NotEqual(0, style & NativeMethods.WS_EX_NOACTIVATE);
                Assert.NotEqual(0, style & NativeMethods.WS_EX_TOOLWINDOW);

                window.SetActive(true);
                Assert.False(window.IsVisible); // no game window yet

                tracker.Update(GameStates.Visible(x: 10, y: 10, width: 640, height: 360));
                Assert.True(window.IsVisible);
                window.Redraw();
                Assert.True(window.DrawnElementCount >= 3); // one region box + its label + the status text

                tracker.Update(GameStates.Minimized());
                Assert.False(window.IsVisible);

                tracker.Update(GameStates.Visible(x: 10, y: 10, width: 640, height: 360));
                window.SetActive(false);
                Assert.False(window.IsVisible);
            }
            finally
            {
                window.Close();
            }
        });
    }
}
