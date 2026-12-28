using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using MapleOverlay.Features.Common;

namespace MapleOverlay.App.Tests;

public sealed class GentleScrollTests
{
    [Theory]
    [InlineData(-120, 140)]
    [InlineData(-30, 110)]
    [InlineData(120, 60)]
    public void The_page_moves_as_far_as_the_wheel_did_even_over_a_text_box(int delta, double expected) =>
        StaThread.Run(() =>
        {
            var box = new TextBox();
            var scroller = new ScrollViewer { Content = new StackPanel { Children = { new Border { Height = 200 }, box, new Border { Height = 600 } } } };
            GentleScroll.Attach(scroller);
            var window = new Window { Content = scroller, Width = 200, Height = 200, Left = -3000, ShowInTaskbar = false };
            window.Show();
            try
            {
                scroller.ScrollToVerticalOffset(100);
                window.UpdateLayout();

                box.RaiseEvent(new MouseWheelEventArgs(Mouse.PrimaryDevice, 0, delta) { RoutedEvent = UIElement.PreviewMouseWheelEvent });
                window.UpdateLayout();

                Assert.Equal(expected, scroller.VerticalOffset, 3);
            }
            finally
            {
                window.Close();
            }
        });
}
