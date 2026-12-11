using System.Windows;
using System.Windows.Controls;
using MapleOverlay.App.Overlay;

namespace MapleOverlay.App.Tests.Overlay;

public class OverlayWindowTests
{
    private const int ClickThrough = NativeMethods.WS_EX_TRANSPARENT;

    private const int NeverFocused = NativeMethods.WS_EX_LAYERED | NativeMethods.WS_EX_NOACTIVATE |
                                     NativeMethods.WS_EX_TOOLWINDOW;

    [Fact]
    public void Style_is_click_through_and_never_activates_except_that_edit_mode_takes_clicks()
    {
        var normal = OverlayWindow.OverlayStyle(NativeMethods.WS_EX_APPWINDOW, editing: false);
        var editing = OverlayWindow.OverlayStyle(normal, editing: true);

        Assert.Equal(NeverFocused | ClickThrough, normal);
        Assert.Equal(NeverFocused, editing);
        Assert.Equal(normal, OverlayWindow.OverlayStyle(editing, editing: false));
    }

    [Fact]
    public void The_real_window_gets_those_styles_and_toggles_click_through_with_edit_mode()
    {
        StaThread.Run(() =>
        {
            var window = new OverlayWindow();
            window.EnsureHandle();

            Assert.Equal(NeverFocused | ClickThrough, window.ExtendedStyle & (NeverFocused | ClickThrough));
            Assert.False(window.ShowActivated);
            Assert.False(window.ShowInTaskbar);

            window.SetEditMode(true);
            Assert.Equal(0, window.ExtendedStyle & ClickThrough);
            Assert.Equal(NeverFocused, window.ExtendedStyle & NeverFocused);

            window.SetEditMode(false);
            Assert.Equal(ClickThrough, window.ExtendedStyle & ClickThrough);
            window.Close();
        });
    }

    [Fact]
    public void Stays_hidden_while_the_game_cannot_be_overlaid()
    {
        StaThread.Run(() =>
        {
            var window = new OverlayWindow();

            window.ShowGameWindow(GameWindowState.NotFound);
            window.ShowGameWindow(new GameWindowState(GameWindowStatus.Minimized, new PixelRect(0, 0, 800, 600)));

            Assert.False(window.IsVisible);
            window.Close();
        });
    }

    [Fact]
    public void Widgets_without_content_show_only_in_edit_mode_and_widgets_can_be_rehosted()
    {
        StaThread.Run(() =>
        {
            var window = new OverlayWindow();
            var widget = new TextBlock { Text = "timer" };

            window.AddWidget("a", "Module a", widget, new PixelPoint(10, 20));
            window.AddWidget("b", "Module b", null, new PixelPoint(0, 0));
            var a = window.HostFor("a")!;
            var b = window.HostFor("b")!;
            Assert.Equal(Visibility.Visible, a.Visibility);
            Assert.False(a.IsHitTestVisible);
            Assert.Equal(Visibility.Collapsed, b.Visibility);

            window.SetEditMode(true);
            Assert.Equal(Visibility.Visible, b.Visibility);
            Assert.True(a.IsHitTestVisible && a.IsEditing);

            window.RemoveWidget("a");
            Assert.Null(window.HostFor("a"));
            window.AddWidget("a", "Module a", widget, new PixelPoint(10, 20)); // would throw if still parented
            Assert.True(window.HostFor("a")!.IsEditing);
            window.Close();
        });
    }

    [Fact]
    public void Clicking_done_asks_to_leave_edit_mode()
    {
        StaThread.Run(() =>
        {
            var window = new OverlayWindow();
            var asked = 0;
            window.EditDoneRequested += (_, _) => asked++;

            var done = (Button)window.FindName("DoneButton");
            done.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));

            Assert.Equal(1, asked);
            window.Close();
        });
    }
}
