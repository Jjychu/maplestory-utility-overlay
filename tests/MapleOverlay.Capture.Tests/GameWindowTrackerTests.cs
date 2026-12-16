using MapleOverlay.Core;

namespace MapleOverlay.Capture.Tests;

public class GameWindowTrackerTests
{
    private static readonly PixelRect Hd = new(100, 50, 1280, 720);

    private readonly FakeWindowSystem _windows = new();
    private readonly GameWindowTracker _tracker;
    private readonly List<GameWindowChangedEventArgs> _changes = [];

    public GameWindowTrackerTests()
    {
        _tracker = new GameWindowTracker(
            new GameWindowFinder(_windows, new CaptureOptions()), TimeSpan.FromMilliseconds(100));
        _tracker.Changed += (_, e) => _changes.Add(e);
    }

    [Fact]
    public void Nothing_happens_while_the_game_is_not_running()
    {
        _tracker.Poll();

        Assert.Null(_tracker.Current);
        Assert.Empty(_changes);
    }

    [Fact]
    public void Reports_the_game_starting()
    {
        _tracker.Poll();
        _windows.Add(1, "MapleStoryClass", 10, Hd);

        _tracker.Poll();

        var change = Assert.Single(_changes);
        Assert.Equal(GameWindowChange.Found, change.Change);
        Assert.Null(change.Previous);
        Assert.Equal(1, change.Current?.Handle);
        Assert.Equal(Hd, _tracker.Current?.ClientBounds);
    }

    [Fact]
    public void Polling_an_unchanged_window_raises_nothing()
    {
        _windows.Add(1, "MapleStoryClass", 10, Hd);
        _tracker.Poll();

        _tracker.Poll();
        _tracker.Poll();

        Assert.Single(_changes);
    }

    [Fact]
    public void Reports_moves_and_resizes()
    {
        var window = _windows.Add(1, "MapleStoryClass", 10, Hd);
        _tracker.Poll();

        window.Client = Hd with { X = 200 };
        _tracker.Poll();
        window.Client = Hd with { X = 200, Width = 1920, Height = 1080 };
        _tracker.Poll();
        window.Client = new PixelRect(0, 0, 800, 600);
        _tracker.Poll();

        Assert.Equal(
            [
                GameWindowChange.Found,
                GameWindowChange.Moved,
                GameWindowChange.Resized,
                GameWindowChange.Moved | GameWindowChange.Resized,
            ],
            _changes.Select(c => c.Change));
        Assert.Equal(new PixelRect(0, 0, 800, 600), _tracker.Current?.ClientBounds);
    }

    [Fact]
    public void Reports_minimize_and_restore_and_keeps_the_last_bounds_while_minimized()
    {
        var window = _windows.Add(1, "MapleStoryClass", 10, Hd);
        _tracker.Poll();

        window.Minimized = true;
        _tracker.Poll();
        var whileMinimized = _tracker.Current;
        _tracker.Poll();
        window.Minimized = false;
        _tracker.Poll();

        Assert.Equal(
            [GameWindowChange.Found, GameWindowChange.Minimized, GameWindowChange.Restored],
            _changes.Select(c => c.Change));
        Assert.True(whileMinimized?.IsMinimized);
        Assert.Equal(Hd, whileMinimized?.ClientBounds);
        Assert.False(_tracker.Current?.IsMinimized);
    }

    [Fact]
    public void Restoring_to_a_new_place_reports_the_move_too()
    {
        var window = _windows.Add(1, "MapleStoryClass", 10, Hd);
        _tracker.Poll();
        window.Minimized = true;
        _tracker.Poll();

        window.Minimized = false;
        window.Client = Hd with { Y = 0 };
        _tracker.Poll();

        Assert.Equal(GameWindowChange.Restored | GameWindowChange.Moved, _changes[^1].Change);
    }

    [Fact]
    public void Reports_the_game_closing()
    {
        _windows.Add(1, "MapleStoryClass", 10, Hd);
        _tracker.Poll();

        _windows.Remove(1);
        _tracker.Poll();

        Assert.Equal(GameWindowChange.Lost, _changes[^1].Change);
        Assert.Equal(1, _changes[^1].Previous?.Handle);
        Assert.Null(_tracker.Current);
    }

    [Fact]
    public void A_restart_reports_the_old_window_lost_then_the_new_one_found()
    {
        _windows.Add(1, "MapleStoryClass", 10, Hd);
        _tracker.Poll();

        _windows.Remove(1);
        _windows.Add(2, "MapleStoryClass", 11, Hd);
        _tracker.Poll();

        Assert.Equal(
            [GameWindowChange.Found, GameWindowChange.Lost, GameWindowChange.Found],
            _changes.Select(c => c.Change));
        Assert.Equal(1, _changes[1].Previous?.Handle);
        Assert.Equal(2, _changes[2].Current?.Handle);
        Assert.Equal(2, _tracker.Current?.Handle);
    }

    [Fact]
    public void Hiding_the_window_counts_as_lost()
    {
        var window = _windows.Add(1, "MapleStoryClass", 10, Hd);
        _tracker.Poll();

        window.Visible = false;
        _tracker.Poll();

        Assert.Equal(GameWindowChange.Lost, _changes[^1].Change);
    }

    [Fact]
    public void Start_polls_on_a_background_timer()
    {
        _windows.Add(1, "MapleStoryClass", 10, Hd);
        using var found = new ManualResetEventSlim();
        _tracker.Changed += (_, _) => found.Set();

        _tracker.Start();
        try
        {
            Assert.True(found.Wait(TimeSpan.FromSeconds(5)));
        }
        finally
        {
            _tracker.Dispose();
        }
        Assert.Equal(1, _tracker.Current?.Handle);
    }

    [Fact]
    public void Rejects_a_non_positive_poll_interval()
    {
        var finder = new GameWindowFinder(_windows, new CaptureOptions());

        Assert.Throws<ArgumentOutOfRangeException>(() => new GameWindowTracker(finder, TimeSpan.Zero));
    }
}

public class GameWindowTrackerGameAreaTests
{
    private readonly FakeWindowSystem _windows = new();
    private GameArea? _area;

    private GameWindowTracker NewTracker() =>
        new(new GameWindowFinder(_windows, new CaptureOptions()), TimeSpan.FromMilliseconds(100), () => _area);

    [Fact]
    public void Reports_the_scene_as_the_client_area_when_the_window_is_bigger()
    {
        _windows.Add(1, "MapleStoryClass", 10, new PixelRect(100, 50, 1896, 1032));
        _area = new GameArea(102, 1280, 720);
        var tracker = NewTracker();

        tracker.Poll();

        Assert.Equal(new PixelRect(202, 50, 1280, 720), tracker.Current?.ClientBounds);
    }

    [Fact]
    public void Without_a_saved_area_the_whole_client_area_is_reported()
    {
        var client = new PixelRect(100, 50, 1628, 720);
        _windows.Add(1, "MapleStoryClass", 10, client);
        var tracker = NewTracker();

        tracker.Poll();

        Assert.Equal(client, tracker.Current?.ClientBounds);
    }

    [Fact]
    public void A_newly_saved_area_is_reported_as_a_resize_on_the_next_poll()
    {
        _windows.Add(1, "MapleStoryClass", 10, new PixelRect(0, 0, 1896, 1032));
        var tracker = NewTracker();
        var changes = new List<GameWindowChangedEventArgs>();
        tracker.Poll();
        tracker.Changed += (_, e) => changes.Add(e);

        _area = new GameArea(102, 1280, 720);
        tracker.Poll();

        var change = Assert.Single(changes);
        Assert.True(change.Change.HasFlag(GameWindowChange.Resized));
        Assert.Equal(new PixelRect(102, 0, 1280, 720), change.Current?.ClientBounds);
    }

    [Fact]
    public void A_window_that_shrinks_below_the_saved_area_falls_back_to_the_whole_client_area()
    {
        var window = _windows.Add(1, "MapleStoryClass", 10, new PixelRect(0, 0, 1896, 1032));
        _area = new GameArea(102, 1280, 720);
        var tracker = NewTracker();
        tracker.Poll();

        window.Client = new PixelRect(0, 0, 1280, 720);
        tracker.Poll();

        Assert.Equal(new PixelRect(0, 0, 1280, 720), tracker.Current?.ClientBounds);
    }

    [Fact]
    public void Bounds_within_a_window_are_offset_by_the_window_position()
    {
        Assert.Equal(
            new PixelRect(300, 40, 1920, 1080),
            GameAreaBounds.Within(new PixelRect(200, 40, 2348, 1216), new GameArea(100, 1920, 1080)));
    }
}
