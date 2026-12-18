using System.Globalization;
using System.Windows.Data;

namespace MapleOverlay.App.Theme;

/// <summary>Shows a heading in capitals (Better dark's small group labels); the text itself is unchanged.</summary>
internal sealed class UpperCaseConverter : IValueConverter
{
    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        (value as string)?.ToUpper(culture);

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}
