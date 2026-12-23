using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;

namespace MapleOverlay.Features.Common;

/// <summary>The banner and the sound of an Alerts tab: side by side where there is room for both, else one under the other.</summary>
internal static class AlertColumns
{
    private const double TwoFrom = 400;
    private const double Gap = 16;

    public static void Size(object sender, SizeChangedEventArgs e)
    {
        if (!e.WidthChanged || sender is not WrapPanel panel)
        {
            return;
        }
        var two = e.NewSize.Width >= TwoFrom;
        var columns = panel.Children.OfType<FrameworkElement>().ToList();
        for (var i = 0; i < columns.Count; i++)
        {
            var right = two && i == 0 ? Gap : 0;
            columns[i].Margin = new Thickness(0, 0, right, 8);
            columns[i].Width = Math.Max(0, Math.Floor(two ? e.NewSize.Width / 2 : e.NewSize.Width) - right);
        }
    }
}

/// <summary>Ticked while any of the bound switches is: the Alerts tab's box, for the banner and the sound.</summary>
internal sealed class AnyOnConverter : IMultiValueConverter
{
    public object Convert(object[] values, Type targetType, object? parameter, CultureInfo culture) => values.Any(v => v is true);

    public object[] ConvertBack(object value, Type[] targetTypes, object? parameter, CultureInfo culture) => throw new NotSupportedException();
}
