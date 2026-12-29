using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using MapleOverlay.Features.Common;

namespace MapleOverlay.App.Tests;

public sealed class NumberBoxTests
{
    [Fact]
    public void Open_then_press_and_drag_at_once_drags_and_does_not_type() => Shown(box =>
    {
        Down(box, 1000);
        Up(box, 1050);
        Down(box.NumberSlot!, 1150);
        box.Drag(box.OpenBar!.Width / 2);
        Up(box.NumberSlot!, 1400);

        Assert.False(box.IsTyping);
        Assert.Equal(10, box.Value);
    });

    [Fact]
    public void A_double_click_types_when_the_second_click_is_let_go() => Shown(box =>
    {
        Down(box, 1000);
        Up(box, 1050);
        Down(box.NumberSlot!, 1150);
        Assert.False(box.IsTyping);
        Up(box.NumberSlot!, 1200);
        Assert.True(box.IsTyping);
    });

    [Fact]
    public void A_single_click_and_slow_second_click_never_type() => Shown(box =>
    {
        Down(box, 1000);
        Up(box, 1050);
        Assert.True(box.IsOpen);
        Down(box.NumberSlot!, 3000);
        Up(box.NumberSlot!, 3050);
        Assert.False(box.IsTyping);
        Assert.Equal(5, box.Value);
    });

    [Fact]
    public void A_click_beside_the_fill_edge_steps_once() => Shown(box =>
    {
        box.Open();
        box.Click(box.OpenBar!.Width - 2);
        Assert.Equal(6, box.Value);
        box.Click(2);
        box.Click(2);
        Assert.Equal(4, box.Value);
    });

    [Fact]
    public void Typed_values_are_clamped_rounded_to_the_step_and_non_numbers_ignored() => Shown(box =>
    {
        box.Type("7.4 s");
        Assert.Equal(7, box.Value);
        box.Type("99");
        Assert.Equal(10, box.Value);
        box.Type("soon");
        Assert.Equal(10, box.Value);
        box.Type("off");
        Assert.Equal((0, "Off"), (box.Value, box.Text));
    });

    [Fact]
    public void Beside_a_slider_one_click_types_and_there_is_no_bar() => Shown(box =>
    {
        box.HasSlider = true;
        Down(box, 1000);
        Up(box, 1050);

        Assert.True(box.IsTyping);
        Assert.Equal(Visibility.Hidden, box.OpenBar!.Visibility);
        box.Editor!.Text = "8";
        box.Close();
        Assert.Equal(8, box.Value);
    });

    [Fact]
    public void A_click_on_a_slider_track_is_one_step() => StaThread.Run(() =>
    {
        var box = new NumberBox { Minimum = 0.1, Maximum = 1, SmallChange = 0.01, Value = 0.5 };
        var slider = new SliderBox(box).Children.OfType<Slider>().Single();

        Assert.Equal(0.01, slider.LargeChange);
        Assert.True(box.HasSlider);
    });

    private static void Down(UIElement on, int time) => Raise(on, Mouse.MouseDownEvent, time);

    private static void Up(UIElement on, int time) => Raise(on, Mouse.MouseUpEvent, time);

    private static void Raise(UIElement on, RoutedEvent routed, int time) =>
        on.RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice, time, MouseButton.Left) { RoutedEvent = routed });

    // A box from 0 to 10, at 5, in a window that is on screen but out of sight.
    private static void Shown(Action<NumberBox> test) => StaThread.Run(() =>
    {
        var box = new NumberBox { Maximum = 10, Value = 5, Unit = " s", OffAtZero = true };
        var window = new Window
        {
            Width = 400, Height = 200, Left = -3000, ShowActivated = false, ShowInTaskbar = false,
            Content = new StackPanel { Margin = new Thickness(100, 40, 0, 0), Children = { box } },
        };
        // The real pointer, moved with its button held while the tests run, would otherwise drag the box.
        window.PreviewMouseMove += (_, e) => e.Handled = true;
        window.Show();
        try
        {
            window.UpdateLayout();
            test(box);
        }
        finally
        {
            window.Close();
        }
    });
}
