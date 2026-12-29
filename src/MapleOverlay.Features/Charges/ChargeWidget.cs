using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using MapleOverlay.Core;
using MapleOverlay.Core.Alerts;
using MapleOverlay.Features.Common;

namespace MapleOverlay.Features.Charges;

/// <summary>State of one tracked skill's widget.</summary>
public sealed class ChargeWidgetModel : IIconSource
{
    /// <summary>The count shown in edit layout.</summary>
    public const int SampleCount = 10;

    private int? _count;
    private bool _showsSample;
    private TemplateImageData? _icon;
    private int _digitSizePercent = ChargeSharedSettings.DefaultDigitSizePercent;
    private string _digitStyleId = DigitStyle.Classic.Id;
    private string _digitColorHex = DigitColor.Gold.Hex;
    private bool _isVisible = true;

    public event PropertyChangedEventHandler? PropertyChanged;

    TemplateImageData? IIconSource.IconImage => Icon;

    /// <summary>The count last read; null before the first.</summary>
    public int? Count
    {
        get => _count;
        set
        {
            if (_count != value)
            {
                _count = value;
                Raise(nameof(Count));
                Raise(nameof(Text));
                RaiseDigits();
            }
        }
    }

    /// <summary>Shows <see cref="SampleCount"/> in place of <see cref="Count"/>, which is kept.</summary>
    public bool ShowsSample
    {
        get => _showsSample;
        set
        {
            if (_showsSample != value)
            {
                _showsSample = value;
                Raise(nameof(Text));
                RaiseDigits();
            }
        }
    }

    public string Text => (_showsSample ? SampleCount : _count)?.ToString(System.Globalization.CultureInfo.InvariantCulture) ?? "";

    public int DigitSizePercent
    {
        get => _digitSizePercent;
        set
        {
            if (_digitSizePercent != value)
            {
                _digitSizePercent = value;
                RaiseDigits();
            }
        }
    }

    /// <summary>A <see cref="DigitStyle"/> id.</summary>
    public string DigitStyleId
    {
        get => _digitStyleId;
        set
        {
            if (_digitStyleId != value)
            {
                _digitStyleId = value;
                RaiseDigits();
            }
        }
    }

    /// <summary><c>#RRGGBB</c>.</summary>
    public string DigitColorHex
    {
        get => _digitColorHex;
        set
        {
            if (_digitColorHex != value)
            {
                _digitColorHex = value;
                RaiseDigits();
            }
        }
    }

    public bool IsVisible
    {
        get => _isVisible;
        set
        {
            if (_isVisible != value)
            {
                _isVisible = value;
                Raise(nameof(IsVisible));
            }
        }
    }

    public TemplateImageData? Icon
    {
        get => _icon;
        set
        {
            _icon = value;
            Raise(nameof(Image));
        }
    }

    /// <summary>The icon with its rounded corners cut away, as the Fatal widget shows its own.</summary>
    public ImageSource? Image => _icon is { } icon ? ToBitmap(IconTrimmer.Mask(icon)) : null;

    /// <summary>The count in pixel digits of the chosen style and colour; null before the first read.</summary>
    public ImageSource? Digits
    {
        get
        {
            var pixels = RenderDigits();
            return pixels.Width == 0 ? null : ToBitmap(new TemplateImageData(pixels.Width, pixels.Height, pixels.Bgra));
        }
    }

    public double DigitsWidth => DigitsSize.Width;

    public double DigitsHeight => DigitsSize.Height;

    private (double Width, double Height) DigitsSize
    {
        get
        {
            var pixels = RenderDigits();
            return pixels.Width == 0
                ? (0, 0)
                : PixelDigits.DisplaySize(
                    pixels.Width / (double)PixelDigits.Supersample * DigitStyle.Find(DigitStyleId).WidthScale,
                    pixels.Height / (double)PixelDigits.Supersample, ChargeWidget.IconSize, DigitSizePercent);
        }
    }

    private DigitImage RenderDigits() => DigitStyle.Find(DigitStyleId).Render(Text, DigitColor.Find(DigitColorHex));

    private void RaiseDigits()
    {
        Raise(nameof(Digits));
        Raise(nameof(DigitsWidth));
        Raise(nameof(DigitsHeight));
    }

    private static BitmapSource ToBitmap(TemplateImageData image)
    {
        var bitmap = BitmapSource.Create(
            image.Width, image.Height, 96, 96, PixelFormats.Bgra32, null, image.Bgra.ToArray(), image.Width * 4);
        bitmap.Freeze();
        return bitmap;
    }

    private void Raise(string property) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(property));
}

/// <summary>
/// The skill's icon with its count on top in pixel digits. DataContext is a
/// <see cref="ChargeWidgetModel"/>.
/// </summary>
public sealed class ChargeWidget : UserControl
{
    public const double IconSize = 48;

    public ChargeWidget()
    {
        var image = new Image { Stretch = Stretch.Fill };
        RenderOptions.SetBitmapScalingMode(image, BitmapScalingMode.NearestNeighbor);
        image.SetBinding(System.Windows.Controls.Image.SourceProperty, new Binding(nameof(ChargeWidgetModel.Image)));

        var digits = new Image
        {
            Stretch = Stretch.Fill, HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center, UseLayoutRounding = true, SnapsToDevicePixels = true,
        };
        RenderOptions.SetBitmapScalingMode(digits, BitmapScalingMode.Linear);
        digits.SetBinding(System.Windows.Controls.Image.SourceProperty, new Binding(nameof(ChargeWidgetModel.Digits)));
        digits.SetBinding(WidthProperty, new Binding(nameof(ChargeWidgetModel.DigitsWidth)));
        digits.SetBinding(HeightProperty, new Binding(nameof(ChargeWidgetModel.DigitsHeight)));

        // A dark tile behind, seen until there is an icon.
        var back = new Border
        {
            CornerRadius = new CornerRadius(5), Background = new SolidColorBrush(Color.FromArgb(0xB0, 0x20, 0x20, 0x20)),
        };
        var grid = new Grid { Width = IconSize, Height = IconSize };
        grid.Children.Add(back);
        grid.Children.Add(image);
        grid.Children.Add(digits);
        Content = grid;
        Focusable = false;
        SetBinding(VisibilityProperty, new Binding(nameof(ChargeWidgetModel.IsVisible))
        {
            Converter = new BooleanToVisibilityConverter(),
        });
    }
}
