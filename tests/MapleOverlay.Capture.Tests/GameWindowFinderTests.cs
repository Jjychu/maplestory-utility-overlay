namespace MapleOverlay.Capture.Tests;

public class GameWindowFinderTests
{
    private static readonly PixelRect Hd = new(100, 50, 1280, 720);

    private readonly FakeWindowSystem _windows = new();
    private readonly GameWindowFinder _finder;

    public GameWindowFinderTests()
    {
        _windows.ProcessNames[10] = "MapleStory";
        _windows.ProcessNames[20] = "notepad";
        _finder = new GameWindowFinder(_windows, new CaptureOptions());
    }

    [Fact]
    public void Returns_null_when_the_game_is_not_running()
    {
        _windows.Add(1, "Notepad", 20, Hd);

        Assert.Null(_finder.Find());
    }

    [Fact]
    public void Finds_the_game_window_by_class()
    {
        _windows.Add(1, "Notepad", 20, Hd);
        _windows.Add(2, "MapleStoryClass", 99, Hd);

        var found = _finder.Find();

        Assert.Equal(new GameWindowInfo(2, 99, Hd, false), found);
    }

    [Fact]
    public void Finds_the_game_window_by_process_name_when_the_class_is_unknown()
    {
        _windows.Add(1, "SomeNewClass", 10, Hd);

        Assert.Equal(1, _finder.Find()?.Handle);
    }

    [Fact]
    public void Process_names_match_case_insensitively_and_ignore_exe()
    {
        var finder = new GameWindowFinder(
            _windows, new CaptureOptions { WindowClassNames = [], ProcessNames = ["maplestory.EXE"] });
        _windows.Add(1, "Whatever", 10, Hd);

        Assert.Equal(1, finder.Find()?.Handle);
    }

    [Fact]
    public void Prefers_a_class_match_over_a_larger_process_only_match()
    {
        _windows.Add(1, "LauncherClass", 10, new PixelRect(0, 0, 1920, 1080));
        _windows.Add(2, "MapleStoryClass", 10, Hd);

        Assert.Equal(2, _finder.Find()?.Handle);
    }

    [Fact]
    public void Prefers_the_larger_window_among_equal_matches()
    {
        _windows.Add(1, "Splash", 10, new PixelRect(0, 0, 300, 200));
        _windows.Add(2, "Main", 10, Hd);

        Assert.Equal(2, _finder.Find()?.Handle);
    }

    [Fact]
    public void Ignores_hidden_and_zero_size_windows()
    {
        _windows.Add(1, "MapleStoryClass", 10, Hd, visible: false);
        _windows.Add(2, "MapleStoryClass", 10, new PixelRect(0, 0, 0, 0));

        Assert.Null(_finder.Find());
    }

    [Fact]
    public void Finds_a_minimized_game_window()
    {
        _windows.Add(1, "MapleStoryClass", 10, Hd).Minimized = true;

        var found = _finder.Find();

        Assert.True(found?.IsMinimized);
    }

    [Fact]
    public void Refresh_returns_null_once_the_window_is_gone()
    {
        _windows.Add(1, "MapleStoryClass", 10, Hd);
        Assert.NotNull(_finder.Refresh(1));

        _windows.Remove(1);

        Assert.Null(_finder.Refresh(1));
    }
}
