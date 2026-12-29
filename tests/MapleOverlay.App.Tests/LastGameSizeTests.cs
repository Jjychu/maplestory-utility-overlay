using MapleOverlay.App.Overlay;
using MapleOverlay.Calibration;
using MapleOverlay.TestSupport;
using ScreenRect = MapleOverlay.App.Overlay.PixelRect;

namespace MapleOverlay.App.Tests;

public sealed class LastGameSizeTests
{
    private readonly InMemorySettingsSection _section = new(LastGameSizeSettings.SectionKey);

    [Fact]
    public void The_size_seen_in_one_run_is_known_at_the_next_start()
    {
        var window = new StubGameWindowTracker(GameWindowState.NotFound);
        using (var first = new LastGameSize(_section, window))
        {
            Assert.Null(first.AtStart);
            window.Update(Visible(0, 1920, 1080));
            window.Update(new GameWindowState(GameWindowStatus.Minimized, new ScreenRect(0, 0, 160, 28)));
            window.Update(GameWindowState.NotFound);
        }

        using var next = new LastGameSize(_section, window);

        Assert.Equal(new PixelSize(1920, 1080), next.AtStart);
    }

    [Fact]
    public void Only_a_new_size_is_written()
    {
        var window = new StubGameWindowTracker(Visible(0, 1280, 720));
        using var size = new LastGameSize(_section, window);
        Assert.Equal(1, _section.SaveCount);

        window.Update(Visible(50, 1280, 720)); // moved
        window.Update(GameWindowState.NotFound);
        window.Update(Visible(0, 1280, 720));
        Assert.Equal(1, _section.SaveCount);

        window.Update(Visible(0, 1920, 1080));
        Assert.Equal(2, _section.SaveCount);
    }

    private static GameWindowState Visible(int x, int width, int height) =>
        new(GameWindowStatus.Visible, new ScreenRect(x, 0, width, height));
}
