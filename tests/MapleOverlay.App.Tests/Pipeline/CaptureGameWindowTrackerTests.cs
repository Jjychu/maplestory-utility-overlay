using MapleOverlay.App.Overlay;
using MapleOverlay.App.Pipeline;
using MapleOverlay.Capture;
using MapleOverlay.TestSupport;

namespace MapleOverlay.App.Tests.Pipeline;

public class CaptureGameWindowTrackerTests
{
    private sealed class FakeInner : MapleOverlay.Capture.IGameWindowTracker
    {
        public GameWindowInfo? Current { get; set; }

        public event EventHandler<GameWindowChangedEventArgs>? Changed;

        public void Raise(GameWindowChange change, GameWindowInfo? previous, GameWindowInfo? current)
        {
            Current = current;
            Changed?.Invoke(this, new GameWindowChangedEventArgs(change, previous, current));
        }
    }

    private static GameWindowInfo Window(int x = 10, int y = 20, int w = 1280, int h = 720, bool minimized = false) =>
        new(1234, 1, new MapleOverlay.Capture.PixelRect(x, y, w, h), minimized);

    [Fact]
    public void Starts_from_the_trackers_current_window()
    {
        var inner = new FakeInner { Current = Window() };
        using var tracker = new CaptureGameWindowTracker(inner, new ManualUiDispatcher());

        Assert.Equal(GameWindowStatus.Visible, tracker.State.Status);
        Assert.Equal(new MapleOverlay.App.Overlay.PixelRect(10, 20, 1280, 720), tracker.State.ClientBounds);
    }

    [Fact]
    public void Carries_the_game_process_id()
    {
        Assert.Equal(1, CaptureGameWindowTracker.ToState(Window()).ProcessId);
    }

    [Fact]
    public void Maps_missing_and_minimized_windows()
    {
        Assert.Equal(GameWindowState.NotFound, CaptureGameWindowTracker.ToState(null));

        var minimized = CaptureGameWindowTracker.ToState(Window(minimized: true));
        Assert.Equal(GameWindowStatus.Minimized, minimized.Status);
        Assert.False(minimized.CanOverlay);
    }

    [Fact]
    public void Reports_changes_on_the_ui_thread_only_when_the_state_differs()
    {
        var ui = new ManualUiDispatcher();
        var inner = new FakeInner();
        using var tracker = new CaptureGameWindowTracker(inner, ui);
        var seen = new List<GameWindowState>();
        tracker.Changed += (_, s) => seen.Add(s);

        inner.Raise(GameWindowChange.Found, null, Window());
        Assert.Empty(seen); // posted, not yet delivered
        ui.RunPending();
        inner.Raise(GameWindowChange.Resized, Window(), Window(w: 1920, h: 1080));
        inner.Raise(GameWindowChange.Minimized, Window(w: 1920, h: 1080), Window(w: 1920, h: 1080, minimized: true));
        inner.Raise(GameWindowChange.Restored, Window(w: 1920, h: 1080, minimized: true), Window(w: 1920, h: 1080));
        inner.Raise(GameWindowChange.Lost, Window(w: 1920, h: 1080), null);
        ui.RunPending();

        Assert.Equal(
            new[]
            {
                (GameWindowStatus.Visible, 1280), (GameWindowStatus.Visible, 1920), (GameWindowStatus.Minimized, 1920),
                (GameWindowStatus.Visible, 1920), (GameWindowStatus.NotFound, 0),
            },
            seen.Select(s => (s.Status, s.ClientBounds.Width)));
        Assert.Equal(GameWindowState.NotFound, tracker.State);
    }

    [Fact]
    public void A_move_with_the_same_size_updates_the_bounds()
    {
        var ui = new ManualUiDispatcher();
        var inner = new FakeInner { Current = Window() };
        using var tracker = new CaptureGameWindowTracker(inner, ui);
        var seen = 0;
        tracker.Changed += (_, _) => seen++;

        inner.Raise(GameWindowChange.Moved, Window(), Window(x: 300, y: 200));
        ui.RunPending();

        Assert.Equal(1, seen);
        Assert.Equal(300, tracker.State.ClientBounds.X);
    }

    [Fact]
    public void Ignores_changes_after_dispose()
    {
        var ui = new ManualUiDispatcher();
        var inner = new FakeInner();
        var tracker = new CaptureGameWindowTracker(inner, ui);
        var seen = 0;
        tracker.Changed += (_, _) => seen++;

        inner.Raise(GameWindowChange.Found, null, Window());
        tracker.Dispose();
        ui.RunPending();
        inner.Raise(GameWindowChange.Resized, Window(), Window(w: 640, h: 480));
        ui.RunPending();

        Assert.Equal(0, seen);
    }
}
