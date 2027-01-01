using System.Globalization;
using System.Windows;
using System.Windows.Data;

namespace MapleOverlay.Features.Common;

/// <summary>The other side of a two-way choice (neither is picked while it is mixed, null); with the parameter "Visibility", visible while the value is false.</summary>
internal sealed class NotConverter : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        parameter is "Visibility" ? (value is false ? Visibility.Visible : Visibility.Collapsed) : value is false;

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) => value is not true;
}

/// <summary>Whether a switch is on for any of what is edited: also while it is mixed (null), so its options can still be set.</summary>
internal sealed class OnForAnyConverter : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        targetType == typeof(Visibility) ? (value is false ? Visibility.Collapsed : Visibility.Visible) : value is not false;

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) => throw new NotSupportedException();
}
