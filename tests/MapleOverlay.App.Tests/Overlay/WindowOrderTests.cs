using System.Windows;
using MapleOverlay.App.Overlay;

namespace MapleOverlay.App.Tests.Overlay;

public class WindowOrderTests
{
    [Theory]
    [InlineData(200, 0, true)] // the game or another program
    [InlineData(100, 0, false)] // one of this app's own windows
    [InlineData(200, 0x00000008, false)] // a topmost window
    [InlineData(null, 0, false)]
    public void A_window_left_for_another_program_goes_behind_it(int? front, int style, bool behind)
    {
        Assert.Equal(behind, WindowOrder.ShouldGoBehind(front, 100, style));
    }

    [Fact]
    public void Only_shown_topmost_windows_are_raised_over_the_overlay()
    {
        StaThread.Run(() =>
        {
            var settings = new Window { Topmost = true, Width = 10, Height = 10, ShowInTaskbar = false, ShowActivated = false };
            var overlay = new OverlayWindow();
            Assert.False(WindowOrder.StaysAboveOverlay(settings)); // not shown yet
            Assert.False(WindowOrder.StaysAboveOverlay(overlay));
            settings.Show();
            Assert.True(WindowOrder.StaysAboveOverlay(settings));
            settings.Topmost = false;
            Assert.False(WindowOrder.StaysAboveOverlay(settings));
            settings.Close();
            overlay.Close();
        });
    }
}
