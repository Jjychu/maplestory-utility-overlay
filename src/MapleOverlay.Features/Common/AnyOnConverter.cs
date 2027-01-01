using System.Globalization;
using System.Windows.Data;

namespace MapleOverlay.Features.Common;

/// <summary>True while any of the bound switches is: the Alerts tab's box (banner and sound), and the countdown (banner and tick). Null while none is but one is mixed; something enabled by it then stays enabled.</summary>
internal sealed class AnyOnConverter : IMultiValueConverter
{
    public object Convert(object[] values, Type targetType, object? parameter, CultureInfo culture) =>
        values.Any(v => v is true) ? true : values.Any(v => v is null) ? (targetType == typeof(bool) ? true : null!) : false;

    public object[] ConvertBack(object value, Type[] targetTypes, object? parameter, CultureInfo culture) => throw new NotSupportedException();
}
