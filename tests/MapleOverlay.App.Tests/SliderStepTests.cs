using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;

namespace MapleOverlay.App.Tests;

public sealed class SliderStepTests
{
    [Theory]
    [InlineData(0, 1, 0.05, 0.5, 0.55)]
    [InlineData(100, 10000, 50, 3000, 3050)]
    [InlineData(-30, 30, 1, 10, 11)]
    public void A_click_beside_the_dot_moves_one_tick(double min, double max, double tick, double from, double to) =>
        StaThread.Run(() =>
        {
            // The theme's address only loads once WPF's Application class has been initialised. Without this line the
            // test passed or failed depending on whether another test had happened to do that first.
            _ = Application.Current;

            var theme = new ResourceDictionary { Source = new Uri("/MapleOverlay;component/Theme/Theme.xaml", UriKind.Relative) };
            var slider = new Slider
            {
                Style = (Style)theme[typeof(Slider)],
                Minimum = min,
                Maximum = max,
                TickFrequency = tick,
                IsSnapToTickEnabled = true,
                Value = from,
            };
            slider.ApplyTemplate();
            var track = (Track)slider.Template.FindName("PART_Track", slider);

            ((RoutedCommand)track.IncreaseRepeatButton.Command).Execute(null, track.IncreaseRepeatButton);
            Assert.Equal(to, slider.Value, 6);

            ((RoutedCommand)track.DecreaseRepeatButton.Command).Execute(null, track.DecreaseRepeatButton);
            Assert.Equal(from, slider.Value, 6);
        });
}
