using System.Globalization;
using System.Windows.Data;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using MapleOverlay.Features.Common;

namespace MapleOverlay.Features.SkillNotifier;

/// <summary>A saved <see cref="SkillIcon"/> as an image; nothing without one.</summary>
internal sealed class SkillIconConverter : IValueConverter
{
    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        if (value is not SkillIcon icon || icon.ToImage() is not { } image)
        {
            return null;
        }
        return IconBitmap.From(image);
    }

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}
