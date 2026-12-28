using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Media;
using System.Windows.Threading;
using MapleOverlay.Features.Common;

namespace MapleOverlay.App.Tests;

public sealed class DropDownHoverScrollTests
{
    // Focusing a row is what WPF does when the pointer moves onto it; the rows are 25 high in a list 110 high, so the
    // fifth one is half shown.
    [Theory]
    [InlineData(true, 0)]
    [InlineData(false, 1)]
    public void Pointing_at_a_half_shown_row_leaves_the_list_where_it_is_and_the_keys_still_scroll(bool pointed, double expected) =>
        StaThread.Run(() =>
        {
            var combo = new ComboBox { MaxDropDownHeight = 110, Width = 120 };
            for (var i = 0; i < 30; i++)
            {
                combo.Items.Add(new ComboBoxItem { Content = "Effect " + i, Height = 25 });
            }
            var window = new Window { Content = combo, Width = 200, Height = 100, Left = -3000, ShowInTaskbar = false };
            var real = StillDropDowns.PointedAt;
            StillDropDowns.Register();
            window.Show();
            try
            {
                combo.IsDropDownOpen = true;
                Pump();
                var row = (ComboBoxItem)combo.Items[4];
                var list = Ancestor<ScrollViewer>(row);
                StillDropDowns.PointedAt = at => pointed && at == row;

                row.Focus();
                Pump();

                Assert.Equal(expected, list.VerticalOffset); // counted in rows
            }
            finally
            {
                StillDropDowns.PointedAt = real;
                window.Close();
            }
        });

    [Fact]
    public void A_themed_list_with_headings_scrolls_by_a_little_not_by_a_whole_group() =>
        StaThread.Run(() =>
        {
            var combo = new ComboBox { Width = 120, MaxDropDownHeight = 110 };
            for (var i = 0; i < 30; i++)
            {
                combo.Items.Add("Effect " + i);
            }
            combo.GroupStyle.Add(new GroupStyle());
            combo.Items.GroupDescriptions.Add(new PropertyGroupDescription("Length")); // two groups: names of 8 and 9 letters
            var window = new Window { Content = combo, Width = 200, Height = 100, Left = -3000, ShowInTaskbar = false };
            window.Resources.MergedDictionaries.Add(new ResourceDictionary { Source = new Uri("/MapleOverlay;component/Theme/Theme.xaml", UriKind.Relative) });
            window.Show();
            try
            {
                combo.IsDropDownOpen = true;
                Pump();
                var list = Ancestor<ScrollViewer>((ComboBoxItem)combo.ItemContainerGenerator.ContainerFromIndex(0));

                list.LineDown();
                Pump();

                Assert.Equal(16, list.VerticalOffset); // pixels; the first group alone is far taller
            }
            finally
            {
                window.Close();
            }
        });

    private static void Pump() => Dispatcher.CurrentDispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);

    private static T Ancestor<T>(DependencyObject from) where T : DependencyObject
    {
        var at = VisualTreeHelper.GetParent(from);
        while (at is not T)
        {
            at = VisualTreeHelper.GetParent(at);
        }
        return (T)at;
    }
}
