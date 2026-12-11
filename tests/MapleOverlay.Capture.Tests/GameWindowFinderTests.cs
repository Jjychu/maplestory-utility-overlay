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

        Assert.Equal(new GameWindowInfo(2, 99, Hd, false, "MapleStoryClass", null, GameWindowMatch.Class), found);
    }

    [Fact]
    public void Reports_class_process_and_match_reason_for_a_class_match()
    {
        _windows.Add(1, "MapleStoryClass", 10, Hd);

        var found = _finder.Find()!.Value;

        Assert.Equal("MapleStoryClass", found.ClassName);
        Assert.Equal("MapleStory", found.ProcessName);
        Assert.Equal(GameWindowMatch.Class, found.MatchedBy);
    }

    [Fact]
    public void Finds_the_game_window_by_process_name_when_the_class_is_unknown()
    {
        _windows.Add(1, "SomeNewClass", 10, Hd);

        var found = _finder.Find()!.Value;

        Assert.Equal(1, found.Handle);
        Assert.Equal("SomeNewClass", found.ClassName);
        Assert.Equal("MapleStory", found.ProcessName);
        Assert.Equal(GameWindowMatch.Process, found.MatchedBy);
    }

    [Fact]
    public void Describe_prints_class_process_and_match_reason()
    {
        _windows.Add(1, "SomeNewClass", 10, Hd);

        var text = _finder.Find()!.Value.Describe();

        Assert.Contains("class=SomeNewClass", text);
        Assert.Contains("process=MapleStory", text);
        Assert.Contains("matchedBy=process", text);
        Assert.Contains("client=1280x720", text);
    }

    [Fact]
    public void Describe_marks_unknown_names()
    {
        var text = new GameWindowInfo(1, 0, Hd, false).Describe();

        Assert.Contains("class=?", text);
        Assert.Contains("process=?", text);
        Assert.Contains("matchedBy=unknown", text);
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
        var known = _finder.Find()!.Value;
        Assert.NotNull(_finder.Refresh(known));

        _windows.Remove(1);

        Assert.Null(_finder.Refresh(known));
    }

    [Fact]
    public void Refresh_keeps_class_process_and_match_reason()
    {
        var window = _windows.Add(1, "SomeNewClass", 10, Hd);
        var known = _finder.Find()!.Value;
        window.Client = new PixelRect(0, 0, 800, 600);

        var refreshed = _finder.Refresh(known)!.Value;

        Assert.Equal(new PixelRect(0, 0, 800, 600), refreshed.ClientBounds);
        Assert.Equal("SomeNewClass", refreshed.ClassName);
        Assert.Equal("MapleStory", refreshed.ProcessName);
        Assert.Equal(GameWindowMatch.Process, refreshed.MatchedBy);
    }
}
