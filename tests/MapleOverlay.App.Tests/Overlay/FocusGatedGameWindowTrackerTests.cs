using MapleOverlay.App.Overlay;

namespace MapleOverlay.App.Tests.Overlay;

public class FocusGatedGameWindowTrackerTests
{
    private const int GamePid = 100;
    private const int OwnPid = 200;
    private const int OtherPid = 300;

    private static readonly GameWindowState Game =
        new(GameWindowStatus.Visible, new PixelRect(0, 0, 1280, 720), GamePid);

    private sealed class FakeForeground : IForegroundWindowReader
    {
        public int? Pid { get; set; } = GamePid;

        public int? GetForegroundProcessId() => Pid;
    }

    private sealed class Harness
    {
        public FakeForeground Foreground { get; } = new();

        public StubGameWindowTracker Inner { get; } = new(Game);

        public bool Hide { get; set; } = true;

        public bool Editing { get; set; }

        public bool SettingsInFront { get; set; }

        public FocusGatedGameWindowTracker Gate { get; }

        public List<GameWindowState> Seen { get; } = [];

        public Harness()
        {
            Gate = new FocusGatedGameWindowTracker(Inner, Foreground, OwnPid, () => Hide, () => Editing, () => SettingsInFront,
                startTimer: false);
            Gate.Changed += (_, s) => Seen.Add(s);
        }
    }

    [Theory]
    [InlineData(GamePid, true, false, true)]
    [InlineData(OtherPid, true, false, false)]
    [InlineData(OwnPid, true, false, true)]
    [InlineData(OtherPid, true, true, true)]
    [InlineData(OtherPid, false, false, true)]
    [InlineData(null, true, false, false)]
    public void Decides_visibility(int? foreground, bool hide, bool editing, bool expected) =>
        Assert.Equal(expected, OverlayVisibility.ShouldShow(Game, foreground, OwnPid, hide, editing));

    [Fact]
    public void Never_shows_when_the_game_cannot_be_overlaid()
    {
        var minimized = Game with { Status = GameWindowStatus.Minimized };

        Assert.False(OverlayVisibility.ShouldShow(minimized, GamePid, OwnPid, false, true));
        Assert.False(OverlayVisibility.ShouldShow(GameWindowState.NotFound, GamePid, OwnPid, false, true));
    }

    [Fact]
    public void Unknown_game_process_shows()
    {
        var unknown = Game with { ProcessId = 0 };

        Assert.True(OverlayVisibility.ShouldShow(unknown, OtherPid, OwnPid, true, false));
    }

    [Fact]
    public void Hides_when_another_app_takes_focus_and_returns_with_the_game()
    {
        var h = new Harness();
        Assert.Equal(Game, h.Gate.State);

        h.Foreground.Pid = OtherPid;
        h.Gate.Reevaluate();
        Assert.Equal(GameWindowState.NotFound, h.Gate.State);

        h.Foreground.Pid = GamePid;
        h.Gate.Reevaluate();
        Assert.Equal(Game, h.Gate.State);
        Assert.Equal(new[] { GameWindowState.NotFound, Game }, h.Seen);
    }

    [Fact]
    public void Stays_visible_while_this_apps_other_windows_have_focus()
    {
        var h = new Harness();

        h.Foreground.Pid = OwnPid;
        h.Gate.Reevaluate();

        Assert.Equal(Game, h.Gate.State);
        Assert.Empty(h.Seen);
    }

    [Fact]
    public void Hides_while_the_settings_window_has_focus_and_through_its_dialogs()
    {
        var h = new Harness();

        h.Foreground.Pid = OwnPid;
        h.SettingsInFront = true;
        h.Gate.Reevaluate();
        Assert.Equal(GameWindowState.NotFound, h.Gate.State);
        Assert.True(h.Gate.IsGameFocused); // alerts are not affected

        h.SettingsInFront = false; // a dialog opened from settings
        h.Gate.Reevaluate();
        Assert.Equal(GameWindowState.NotFound, h.Gate.State);

        h.Foreground.Pid = GamePid;
        h.Gate.Reevaluate();
        Assert.Equal(Game, h.Gate.State);
    }

    [Fact]
    public void A_test_keeps_the_widgets_up_over_the_settings_window_until_the_last_one_ends()
    {
        var h = new Harness();
        h.Foreground.Pid = OwnPid;
        h.SettingsInFront = true;
        h.Gate.Reevaluate();

        var first = h.Gate.KeepShown();
        Assert.Equal(Game, h.Gate.State);
        var second = h.Gate.KeepShown();
        first.Dispose();
        first.Dispose();
        Assert.Equal(Game, h.Gate.State);

        second.Dispose();
        Assert.Equal(GameWindowState.NotFound, h.Gate.State);
    }

    [Fact]
    public void A_test_does_not_show_the_widgets_over_another_program()
    {
        var h = new Harness();
        h.Foreground.Pid = OtherPid;
        h.Gate.Reevaluate();

        using var hold = h.Gate.KeepShown();

        Assert.Equal(GameWindowState.NotFound, h.Gate.State);
    }

    [Fact]
    public void Edit_layout_forces_visibility_and_leaving_it_hides_again()
    {
        var h = new Harness();
        h.Foreground.Pid = OtherPid;
        h.Gate.Reevaluate();

        h.Editing = true;
        h.Gate.Reevaluate();
        Assert.Equal(Game, h.Gate.State);

        h.Editing = false;
        h.Gate.Reevaluate();
        Assert.Equal(GameWindowState.NotFound, h.Gate.State);
    }

    [Fact]
    public void Turning_the_setting_off_shows_the_overlay_again()
    {
        var h = new Harness();
        h.Foreground.Pid = OtherPid;
        h.Gate.Reevaluate();

        h.Hide = false;
        h.Gate.Reevaluate();

        Assert.Equal(Game, h.Gate.State);
    }

    [Fact]
    public void Follows_the_game_window_while_focused_and_stays_hidden_while_unfocused()
    {
        var h = new Harness();
        var moved = Game with { ClientBounds = new PixelRect(50, 50, 1280, 720) };

        h.Inner.Update(moved);
        Assert.Equal(moved, h.Gate.State);

        h.Foreground.Pid = OtherPid;
        h.Gate.Reevaluate();
        h.Inner.Update(Game);
        Assert.Equal(GameWindowState.NotFound, h.Gate.State);
    }

    [Fact]
    public void Minimized_or_missing_game_stays_hidden_whatever_the_focus()
    {
        var h = new Harness();

        h.Inner.Update(Game with { Status = GameWindowStatus.Minimized });
        Assert.Equal(GameWindowState.NotFound, h.Gate.State);

        h.Inner.Update(GameWindowState.NotFound);
        Assert.Equal(GameWindowState.NotFound, h.Gate.State);
    }

    [Fact]
    public void Settings_default_to_hiding_when_unfocused() =>
        Assert.True(new OverlaySettings().HideWhenGameNotFocused);

    [Fact]
    public void Settings_default_to_opening_the_window_at_launch() =>
        Assert.True(new OverlaySettings().OpenSettingsAtLaunch);
}
