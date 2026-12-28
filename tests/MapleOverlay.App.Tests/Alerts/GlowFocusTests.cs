using MapleOverlay.App.Alerts;
using MapleOverlay.App.Overlay;

namespace MapleOverlay.App.Tests.Alerts;

/// <summary>Glows stop when the game loses focus, and a glow started while unfocused gets the fixed length.</summary>
public class GlowFocusTests
{
    private const int GamePid = 100;
    private const int OwnPid = 200;
    private const int OtherPid = 300;

    private static readonly GameWindowState Game = new(GameWindowStatus.Visible, new PixelRect(0, 0, 1280, 720), GamePid);

    private sealed class FakeForeground : IForegroundWindowReader
    {
        public int? Pid { get; set; } = GamePid;

        public int? GetForegroundProcessId() => Pid;
    }

    private sealed class FakeFocus : IGameFocus
    {
        public bool IsGameFocused { get; private set; } = true;

        public event EventHandler<bool>? GameFocusChanged;

        public void Set(bool focused)
        {
            IsGameFocused = focused;
            GameFocusChanged?.Invoke(this, focused);
        }
    }

    [Theory]
    [InlineData(GamePid, true)]
    [InlineData(OwnPid, true)] // settings window, wizard, message boxes
    [InlineData(OtherPid, false)]
    [InlineData(null, false)]
    public void The_game_counts_as_focused_when_it_or_this_app_is_in_front(int? foreground, bool expected) =>
        Assert.Equal(expected, OverlayVisibility.IsGameFocused(Game, foreground, OwnPid));

    [Fact]
    public void A_minimized_game_is_not_focused_and_an_unknown_process_counts_as_focused()
    {
        Assert.False(OverlayVisibility.IsGameFocused(Game with { Status = GameWindowStatus.Minimized }, GamePid, OwnPid));
        Assert.True(OverlayVisibility.IsGameFocused(Game with { ProcessId = 0 }, OtherPid, OwnPid));
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, true)]
    public void The_gate_reports_focus_whatever_the_hide_setting_and_edit_layout(bool hide, bool editing)
    {
        var foreground = new FakeForeground();
        var gate = new FocusGatedGameWindowTracker(
            new StubGameWindowTracker(Game), foreground, OwnPid, () => hide, () => editing, () => false, startTimer: false);
        var seen = new List<bool>();
        gate.GameFocusChanged += (_, f) => seen.Add(f);
        Assert.True(gate.IsGameFocused);

        foreground.Pid = OtherPid;
        gate.Reevaluate();
        Assert.False(gate.IsGameFocused);

        foreground.Pid = OwnPid;
        gate.Reevaluate();
        gate.Reevaluate(); // no change, no event
        Assert.True(gate.IsGameFocused);
        Assert.Equal([false, true], seen);
    }

    [Fact]
    public void Losing_focus_stops_all_glows_and_gaining_it_does_not()
    {
        var focus = new FakeFocus();
        var stops = 0;
        using var guard = new GlowFocusGuard(focus, () => stops++);

        focus.Set(false);
        Assert.Equal(1, stops);

        focus.Set(true);
        Assert.Equal(1, stops);
    }

    [Fact]
    public void An_until_used_glow_asked_for_while_unfocused_gets_the_fixed_length()
    {
        var focus = new FakeFocus();
        using var guard = new GlowFocusGuard(focus, () => { });
        var limit = TimeSpan.FromSeconds(60);

        Assert.Equal(limit, guard.LengthFor(limit));
        Assert.Null(guard.LengthFor(null));

        focus.Set(false);
        Assert.Null(guard.LengthFor(limit)); // null = the Alerts page's glow length
    }

    [Fact]
    public void Without_a_focus_source_the_game_counts_as_focused_and_dispose_unsubscribes()
    {
        using (var none = new GlowFocusGuard(null, () => { }))
        {
            Assert.True(none.IsGameFocused);
            Assert.Equal(TimeSpan.FromSeconds(5), none.LengthFor(TimeSpan.FromSeconds(5)));
        }

        var focus = new FakeFocus();
        var stops = 0;
        new GlowFocusGuard(focus, () => stops++).Dispose();
        focus.Set(false);
        Assert.Equal(0, stops);
    }
}
