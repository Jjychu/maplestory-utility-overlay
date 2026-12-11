using MapleOverlay.App.Overlay;

namespace MapleOverlay.App.Tests.Overlay;

public class StubGameWindowTrackerTests
{
    [Fact]
    public void Raises_changed_only_when_the_state_changes()
    {
        var start = new GameWindowState(GameWindowStatus.Visible, new PixelRect(0, 0, 100, 100));
        var tracker = new StubGameWindowTracker(start);
        var seen = new List<GameWindowState>();
        tracker.Changed += (_, s) => seen.Add(s);

        tracker.Update(start with { ClientBounds = new PixelRect(0, 0, 100, 100) });
        tracker.Update(GameWindowState.NotFound);

        Assert.Equal(new[] { GameWindowState.NotFound }, seen);
        Assert.Equal(GameWindowState.NotFound, tracker.State);
    }

    [Fact]
    public void Primary_monitor_stub_reports_a_visible_non_empty_area()
    {
        var state = StubGameWindowTracker.PrimaryMonitor().State;

        Assert.True(state.CanOverlay);
    }

    [Theory]
    [InlineData("Visible", 10, 10, true)]
    [InlineData("Visible", 0, 10, false)]
    [InlineData("Minimized", 10, 10, false)]
    [InlineData("NotFound", 10, 10, false)]
    public void Can_overlay_only_a_visible_non_empty_client_area(string status, int width, int height, bool expected)
    {
        var state = new GameWindowState(Enum.Parse<GameWindowStatus>(status), new PixelRect(5, 5, width, height));

        Assert.Equal(expected, state.CanOverlay);
    }
}
