using System.Windows;
using MapleOverlay.App.Overlay;
using MapleOverlay.App.Settings;

namespace MapleOverlay.App.Tests.Overlay;

public class TopmostMessageBoxTests
{
    [Fact]
    public void Flags_combine_buttons_icon_and_always_in_front()
    {
        var flags = TopmostMessageBox.Flags(MessageBoxButton.YesNo, MessageBoxImage.Question);

        Assert.Equal(0x4u | 0x20u | 0x00040000u | 0x00010000u, flags);
        Assert.Equal(0u, TopmostMessageBox.Flags(MessageBoxButton.OK, MessageBoxImage.None) & 0xFFu);
    }

    [Theory]
    [InlineData(1, MessageBoxResult.OK)]
    [InlineData(2, MessageBoxResult.Cancel)]
    [InlineData(6, MessageBoxResult.Yes)]
    [InlineData(7, MessageBoxResult.No)]
    [InlineData(0, MessageBoxResult.None)]
    public void Maps_win32_result_codes(int code, MessageBoxResult expected) =>
        Assert.Equal(expected, TopmostMessageBox.ToResult(code));

    [Fact]
    public void Settings_window_is_topmost_so_the_overlay_cannot_cover_it()
    {
        bool? topmost = null;
        Exception? failure = null;
        var thread = new Thread(() =>
        {
            try
            {
                var window = new SettingsWindow([new SettingsPage("First", "text")]);
                topmost = window.Topmost;
                window.Close();
            }
            catch (Exception ex)
            {
                failure = ex;
            }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();

        Assert.Null(failure);
        Assert.True(topmost);
    }
}
