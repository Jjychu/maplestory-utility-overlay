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

    [Fact]
    public void Edit_mode_shows_a_resize_grip_only_on_widgets_and_scale_is_a_layout_transform()
    {
        StaThread.Run(() =>
        {
            var window = new OverlayWindow();
            window.AddWidget("a", "Module a", new TextBlock { Text = "timer" }, new PixelPoint(10, 20), 2);
            window.AddWidget("b", "Module b", null, new PixelPoint(0, 0));
            var a = window.HostFor("a")!;
            var b = window.HostFor("b")!;

            Assert.Equal(2, a.Scale);
            var transform = Assert.IsType<System.Windows.Media.ScaleTransform>(a.ContentHost.LayoutTransform);
            Assert.Equal((2d, 2d), (transform.ScaleX, transform.ScaleY));
            Assert.Equal(Visibility.Collapsed, a.Grip.Visibility);

            window.SetEditMode(true);
            Assert.Equal(Visibility.Visible, a.Grip.Visibility);
            Assert.Equal(Visibility.Collapsed, b.Grip.Visibility);

            a.SetResizing("96 x 96 px");
            Assert.True(a.IsResizing);
            window.SetEditMode(false);
            Assert.False(a.IsResizing);
            Assert.Equal(Visibility.Collapsed, a.Grip.Visibility);
            window.Close();
        });
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(0.5)]
    public void Widget_is_at_the_same_place_and_size_in_edit_and_normal_mode(double scale)
    {
        StaThread.Run(() =>
        {
            var host = new WidgetHost("a", "A fairly long module name", new System.Windows.Shapes.Rectangle { Width = 48, Height = 48 })
            {
                Scale = scale,
            };
            (Rect Content, Size Host) Measure()
            {
                host.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
                host.Arrange(new Rect(host.DesiredSize));
                host.UpdateLayout();
                var topLeft = host.ContentHost.TransformToAncestor(host).Transform(new Point(0, 0));
                return (new Rect(topLeft, host.ContentHost.RenderSize), host.RenderSize);
            }

            var normal = Measure();
            host.SetEditMode(true);
            var editing = Measure();
            host.SetResizing("48 x 48 px (100%)");
            var resizing = Measure();

            Assert.Equal(new Point(0, 0), normal.Content.TopLeft);
            Assert.Equal(48 * scale, normal.Host.Width, 3);
            Assert.Equal(48 * scale, normal.Host.Height, 3);
            Assert.Equal(normal, editing);
            Assert.Equal(normal, resizing);
        });
    }

    [Fact]
    public void Placeholder_host_without_a_widget_has_a_box_in_edit_mode()
    {
        StaThread.Run(() =>
        {
            var host = new WidgetHost("b", "B", null);
            host.SetEditMode(true);
            host.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            Assert.Equal(WidgetHost.PlaceholderWidth, host.DesiredSize.Width);
            Assert.Equal(WidgetHost.PlaceholderHeight, host.DesiredSize.Height);
        });
    }

    [Fact]
    public void Host_scale_is_clamped_to_the_allowed_range()
    {
        StaThread.Run(() =>
        {
            var host = new WidgetHost("a", "Module a", new TextBlock());

            host.Scale = 50;
            Assert.Equal(WidgetLayout.MaxScale, host.Scale);
            host.Scale = 0.01;
            Assert.Equal(WidgetLayout.MinScale, host.Scale);
            host.Scale = double.NaN;
            Assert.Equal(1, host.Scale);
        });
    }
}
