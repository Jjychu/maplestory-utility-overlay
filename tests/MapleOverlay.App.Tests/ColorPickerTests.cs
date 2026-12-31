using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using MapleOverlay.App.Alerts;
using MapleOverlay.Core.Alerts;

namespace MapleOverlay.App.Tests;

public class ColorPickerTests
{
    [Fact]
    public void The_swatches_are_three_wide_and_fill_every_row() => StaThread.Run(() =>
    {
        var grid = Grid(new ColorPicker());

        Assert.Equal(3, grid.Columns);
        Assert.Equal(grid.Rows * grid.Columns, grid.Children.Count);
    });

    [Fact]
    public void A_swatch_picks_its_colour_but_showing_a_colour_does_not() => StaThread.Run(() =>
    {
        var picker = new ColorPicker();
        var picked = new List<string>();
        picker.Picked += picked.Add;
        AlertColor.TryParse("#123456", out var color);

        picker.Show(color);
        Assert.Empty(picked);

        var swatch = (Button)Grid(picker).Children[4];
        swatch.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
        Assert.Equal([(string)swatch.Tag], picked);
    });

    [Fact]
    public void Black_has_a_swatch() => StaThread.Run(() =>
    {
        var picker = new ColorPicker();
        var picked = new List<string>();
        picker.Picked += picked.Add;

        Grid(picker).Children.Cast<Button>().Single(b => (string)b.Tag == "#000000")
            .RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));

        Assert.Equal(["#000000"], picked);
    });

    [Theory]
    [InlineData(255, 59, 59)]
    [InlineData(51, 181, 255)]
    [InlineData(255, 255, 255)]
    [InlineData(18, 52, 86)]
    public void A_colour_keeps_its_value_through_hue_saturation_and_brightness(byte r, byte g, byte b)
    {
        var (hue, saturation, value) = Hsv.ToHsv(r, g, b);

        Assert.Equal((r, g, b), Hsv.FromHsv(hue, saturation, value));
    }

    private static UniformGrid Grid(ColorPicker picker) => picker.Children.OfType<UniformGrid>().Single();
}
