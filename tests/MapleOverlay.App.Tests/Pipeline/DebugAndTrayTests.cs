using MapleOverlay.TestSupport;
using MapleOverlay.Core;
using MapleOverlay.Core.Events;
using MapleOverlay.Vision.BossBar;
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
    public void The_snapshot_shows_where_a_frames_time_goes_once_frames_arrive()
    {
        var controller = Controller(new StubGameWindowTracker(GameStates.Visible()));
        using var capture = new MapleOverlay.Capture.CaptureService(new OneFrameSource());
        Assert.DoesNotContain(DebugSnapshot.Create(controller, capture).Lines, l => l.StartsWith("Per frame"));

        capture.CaptureOnce();

        Assert.Contains(DebugSnapshot.Create(controller, capture).Lines, l => l.StartsWith("Per frame: grab ") && l.Contains("detectors") && l.Contains("other"));
    }

    private sealed class OneFrameSource : MapleOverlay.Capture.IFrameSource
    {
        public MapleOverlay.Core.Detection.CapturedFrame? TryGetFrame() =>
            new(1, 1, 4, new byte[4], TimeSpan.Zero);

        public void Dispose()
        {
        }
    }

    [Fact]
    public void The_snapshot_says_whether_the_quickslot_bar_is_showing()
    {
        var tracker = new MapleOverlay.Vision.Quickslot.QuickslotBarTracker();
        var cells = Enumerable.Range(0, 4).Select(i => new MapleOverlay.Vision.Quickslot.QuickslotBox(10 + 40 * i, 10, 32, 32)).ToArray();
        var bar = new MapleOverlay.Vision.Quickslot.QuickslotBarDetector(1280, 720, cells, tracker);
        var loader = new FakeDetectorLoader { Detectors = _ => [bar] };
        var controller = Controller(new StubGameWindowTracker(GameStates.Visible()), loader);
        Assert.Contains("Quickslot bar: showing", DebugSnapshot.Create(controller).Lines);

        for (var i = 0; i < 15; i++)
        {
            bar.Process(new MapleOverlay.Core.Detection.CapturedFrame(1280, 720, 1280 * 4, new byte[1280 * 720 * 4], TimeSpan.FromSeconds(i / 15.0)), new RecordingEvents());
        }

        Assert.Contains("Quickslot bar: gone (skill alerts held)", DebugSnapshot.Create(controller).Lines);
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
    public void The_tray_menu_has_the_window_status_characters_detection_and_edit_layout()
    {
        var picked = new List<string>();
        var opened = 0;
        var toggled = 0;
        var edited = 0;
        var quit = 0;

        var menu = TrayMenu.Build(
            () => opened++, "Calibration needed",
            new CharacterMenu([("a", "Main"), ("b", "Alt")], "b", picked.Add, () => { }, () => { }, () => { }),
            new PipelineMenu("Paused", true, () => toggled++, false, () => { }),
            () => edited++, () => quit++);

        Assert.Equal(
            new[] { "Open MapleOverlay", "Calibration needed", "-", "Characters", "Detection", "Edit Layout", "-", "Quit" },
            menu.Select(i => i.Text));
        Assert.True(menu[0].IsDefault);
        Assert.Equal(new[] { ("Main", false), ("Alt", true) }, menu[3].Children!.Select(c => (c.Text, c.IsChecked)));
        Assert.True(menu[4].IsChecked);
        foreach (var item in new[] { menu[0], menu[1], menu[3].Children![0], menu[4], menu[5], menu[7] })
        {
            item.OnClick!();
        }
        Assert.Equal((2, 1, 1, 1), (opened, toggled, edited, quit));
        Assert.Equal(["a"], picked);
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
    public void An_unseen_fight_ends_only_while_the_game_is_away()
    {
        var clock = new FakeClock();
        var tracker = new BossFightTracker();
        tracker.Update(clock.Now, true, false);
        clock.AdvanceSeconds(1);
        tracker.Update(clock.Now, true, false);
        var dispatcher = new ManualUiDispatcher();
        var bus = new EventBus(dispatcher);
        var ended = new List<TimeSpan>();
        using var _ = bus.Subscribe<BossFightEnded>(e => ended.Add(e.Timestamp));
        var unseen = new UnseenFight(tracker, clock, bus);

        clock.AdvanceSeconds(60);
        unseen.Check(PipelineStatus.Running); // frames tell it then
        unseen.Check(PipelineStatus.Stopped);
        Assert.True(tracker.InFight);
        unseen.Check(PipelineStatus.Minimized);
        unseen.Check(PipelineStatus.Minimized);
        dispatcher.RunPending();
        Assert.Equal([TimeSpan.FromSeconds(61)], ended);
    }

    [Theory]
    [InlineData(1280, 720, 80)]
    [InlineData(640, 360, 60)]
    [InlineData(1280, 720, 4)]
    public void The_debug_lines_are_whole_on_the_screen_however_many(int width, int height, int count) => StaThread.Run(() =>
    {
        var lines = Enumerable.Range(1, count).Select(i => $"skill-notifier-{i}: present, score 0.97 in buff-bar").Append("Detectors: " + string.Join(", ", Enumerable.Range(1, 12).Select(i => $"detector-{i} 0.25 ms"))).ToList();
        var canvas = new System.Windows.Controls.Canvas { Width = width, Height = height };
        var status = DebugWindow.Status(lines, new System.Windows.Size(width, height));
        canvas.Children.Add(status);
        canvas.Measure(new System.Windows.Size(width, height));
        canvas.Arrange(new System.Windows.Rect(0, 0, width, height));
        canvas.UpdateLayout();
        Assert.InRange(status.ActualWidth, 100, width - 16);
        Assert.InRange(status.ActualHeight, 20, height - 16);
        // Nothing is cut off inside either.
        var text = (System.Windows.Controls.WrapPanel)((System.Windows.Controls.Border)((System.Windows.Controls.Viewbox)status).Child).Child;
        Assert.All(text.Children.Cast<System.Windows.FrameworkElement>(), t =>
        {
            var at = t.TransformToAncestor(canvas).TransformBounds(new System.Windows.Rect(t.RenderSize));
            Assert.True(at.Right <= width && at.Bottom <= height, $"{at}");
        });
        if (Environment.GetEnvironmentVariable("MAPLEOVERLAY_RENDER_DIR") is { Length: > 0 } folder)
        {
            var picture = new System.Windows.Media.Imaging.RenderTargetBitmap(width, height, 96, 96, System.Windows.Media.PixelFormats.Pbgra32);
            picture.Render(canvas);
            var png = new System.Windows.Media.Imaging.PngBitmapEncoder { Frames = { System.Windows.Media.Imaging.BitmapFrame.Create(picture) } };
            using var file = System.IO.File.Create(System.IO.Path.Combine(folder, $"debug-{width}-{count}.png"));
            png.Save(file);
        }
    });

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
