using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using MapleOverlay.Core;
using MapleOverlay.Features.Common;

namespace MapleOverlay.Features.Fatal;

/// <summary>What the Fatal widget shows. Updated by <see cref="FatalModule"/> on the UI thread.</summary>
public sealed class FatalWidgetViewModel : INotifyPropertyChanged
{
    private bool _isVisible;
    private bool _showDigits = true;
    private int _secondsRemaining;
    private double _size = FatalSettings.DefaultIconSize;
    private double _darkFraction;
    private ImageSource? _icon;
    private ImageSource? _cover;
    private double _iconAspect = 1;
    private ImageSource? _digitsImage;
    private double _digitsWidth;
    private double _digitsHeight;
    private int _digitSizePercent = FatalSettings.DefaultDigitSizePercent;
    private string _digitStyleId = DigitStyle.Classic.Id;
    private string _digitColorHex = DigitColor.Gold.Hex;

    public event PropertyChangedEventHandler? PropertyChanged;

    public bool IsVisible
    {
        get => _isVisible;
        private set => Set(ref _isVisible, value);
    }

    /// <summary>Whole seconds to the next trigger, rounded up (so it reads 30 right after a trigger and 0 when due).</summary>
    public int SecondsRemaining
    {
        get => _secondsRemaining;
        private set
        {
            if (Set(ref _secondsRemaining, value))
            {
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(CountdownText)));
                UpdateDigits();
            }
        }
    }

    /// <summary>False in the idle look (no countdown running): the icon is shown fully dark without digits.</summary>
    public bool ShowDigits
    {
        get => _showDigits;
        private set => Set(ref _showDigits, value);
    }

    public string CountdownText => SecondsRemaining.ToString(System.Globalization.CultureInfo.InvariantCulture);

    /// <summary>Digit height as a percentage of the icon height (clamped to the settings range).</summary>
    public int DigitSizePercent
    {
        get => _digitSizePercent;
        set
        {
            if (Set(ref _digitSizePercent, Math.Clamp(value, FatalSettings.MinDigitSizePercent, FatalSettings.MaxDigitSizePercent)))
            {
                UpdateDigits();
            }
        }
    }

    /// <summary>A <see cref="DigitStyle"/> id.</summary>
    public string DigitStyleId
    {
        get => _digitStyleId;
        set
        {
            if (Set(ref _digitStyleId, value))
            {
                UpdateDigits();
            }
        }
    }

    /// <summary><c>#RRGGBB</c>.</summary>
    public string DigitColorHex
    {
        get => _digitColorHex;
        set
        {
            if (Set(ref _digitColorHex, value))
            {
                UpdateDigits();
            }
        }
    }

    /// <summary>Widget width and height.</summary>
    public double Size
    {
        get => _size;
        set
        {
            if (Set(ref _size, value))
            {
                NotifyGeometry();
            }
        }
    }

    /// <summary>The player's own Fatal icon, or null to show the drawn placeholder tile. Set with <see cref="SetIcon"/>.</summary>
    public ImageSource? Icon
    {
        get => _icon;
        private set
        {
            if (Set(ref _icon, value))
            {
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(HasIcon)));
            }
        }
    }

    public bool HasIcon => _icon is not null;

    /// <summary>How much of the icon is dark, 0 (fresh, right after a trigger) to 1 (due); the dark area rises from the bottom.</summary>
    public double DarkFraction
    {
        get => _darkFraction;
        private set
        {
            if (Set(ref _darkFraction, value))
            {
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(DarkHeight)));
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(IconCoverHeight)));
            }
        }
    }

    /// <summary>Height of the dark cover over the bottom of the widget (placeholder tile).</summary>
    public double DarkHeight => Size * DarkFraction;

    /// <summary>Black silhouette of the masked icon, drawn bottom-up as the darkening cover. Null without an icon.</summary>
    public ImageSource? Cover
    {
        get => _cover;
        private set => Set(ref _cover, value);
    }

    /// <summary>Width of the (aspect-preserving) icon inside the square widget.</summary>
    public double IconWidth => _iconAspect >= 1 ? Size : Size * _iconAspect;

    /// <summary>Height of the (aspect-preserving) icon inside the square widget.</summary>
    public double IconHeight => _iconAspect >= 1 ? Size / _iconAspect : Size;

    /// <summary>Height of the dark cover over the bottom of the icon.</summary>
    public double IconCoverHeight => IconHeight * DarkFraction;

    /// <summary>The countdown as pixel digits (linearly scaled to <see cref="DigitsWidth"/> x <see cref="DigitsHeight"/>); null when there are none.</summary>
    public ImageSource? DigitsImage
    {
        get => _digitsImage;
        private set => Set(ref _digitsImage, value);
    }

    public double DigitsWidth
    {
        get => _digitsWidth;
        private set => Set(ref _digitsWidth, value);
    }

    public double DigitsHeight
    {
        get => _digitsHeight;
        private set => Set(ref _digitsHeight, value);
    }

    /// <summary>Shows <paramref name="image"/> (BGRA) as the icon; null, or an unusable image, goes back to the placeholder.</summary>
    public void SetIcon(TemplateImageData? image)
    {
        if (image is null || image.Width <= 0 || image.Height <= 0 || image.Bgra.Length < (long)image.Width * image.Height * 4)
        {
            Icon = null;
            Cover = null;
            _iconAspect = 1;
            NotifyGeometry();
            return;
        }
        var masked = IconTrimmer.Mask(image);
        _iconAspect = (double)masked.Width / masked.Height;
        Cover = ToBitmap(IconTrimmer.Silhouette(masked, CoverOpacity));
        Icon = ToBitmap(masked);
        NotifyGeometry();
    }

    /// <summary>Opacity of the darkening cover (matches the placeholder's #A6 black).</summary>
    public const double CoverOpacity = 0.65;

    private static BitmapSource ToBitmap(TemplateImageData image)
    {
        var bitmap = BitmapSource.Create(
            image.Width, image.Height, 96, 96, PixelFormats.Bgra32, null, image.Bgra.ToArray(), image.Width * 4);
        bitmap.Freeze();
        return bitmap;
    }

    private void NotifyGeometry()
    {
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(DarkHeight)));
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(IconWidth)));
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(IconHeight)));
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(IconCoverHeight)));
        UpdateDigits();
    }

    /// <summary>
    /// The on-screen size of the digit image for a given icon size: whole units, about <paramref name="percent"/>% of the icon height,
    /// never smaller than the glyph grid (the bitmap is supersampled). The width and height are nudged by at most one unit so that
    /// the space left on each side of the icon is a whole number (even difference), which puts the ink exactly in the icon's middle
    /// instead of half a unit off (layout rounding would otherwise push it up or left).
    /// </summary>
    public static (double Width, double Height) DigitSize(double imageWidth, double imageHeight, double iconHeight, int percent, double? iconWidth = null)
    {
        return PixelDigits.DisplaySize(imageWidth, imageHeight, iconHeight, percent, iconWidth);
    }

    /// <summary>Rebuilds the pixel digits, sized to <see cref="DigitSizePercent"/> of the icon height.</summary>
    private void UpdateDigits()
    {
        var style = DigitStyle.Find(DigitStyleId);
        var pixels = style.Render(CountdownText, DigitColor.Find(DigitColorHex));
        if (pixels.Width == 0)
        {
            DigitsImage = null;
            DigitsWidth = DigitsHeight = 0;
            return;
        }
        var (width, height) = DigitSize(pixels.Width / (double)PixelDigits.Supersample * style.WidthScale, pixels.Height / (double)PixelDigits.Supersample, IconHeight, DigitSizePercent, IconWidth);
        var bitmap = BitmapSource.Create(
            pixels.Width, pixels.Height, 96, 96, PixelFormats.Bgra32, null,
            pixels.Bgra, pixels.Width * 4);
        bitmap.Freeze();
        DigitsImage = bitmap;
        DigitsWidth = width;
        DigitsHeight = height;
    }

    public void Show(TimeSpan remaining)
    {
        SecondsRemaining = Math.Max(0, (int)Math.Ceiling(remaining.TotalSeconds - 1e-9));
        var elapsed = FatalTracker.TriggerInterval - remaining;
        DarkFraction = Math.Clamp(elapsed / FatalTracker.TriggerInterval, 0, 1);
        ShowDigits = true;
        IsVisible = true;
    }

    /// <summary>Idle look: the icon fully dark and no digits (no countdown is running).</summary>
    public void ShowIdle()
    {
        SecondsRemaining = 0;
        DarkFraction = 1;
        ShowDigits = false;
        IsVisible = true;
    }

    public void Hide() => IsVisible = false;

    private bool Set<T>(ref T field, T value, [CallerMemberName] string? name = null)
    {
        if (EqualityComparer<T>.Default.Equals(field, value))
        {
            return false;
        }
        field = value;
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
        return true;
    }
}
