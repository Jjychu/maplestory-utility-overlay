using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using MapleOverlay.Core;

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

    /// <summary>Widget width and height.</summary>
    public double Size
    {
        get => _size;
        set
        {
            if (Set(ref _size, value))
            {
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(DarkHeight)));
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
            }
        }
    }

    /// <summary>Height of the dark cover over the bottom of the widget.</summary>
    public double DarkHeight => Size * DarkFraction;

    /// <summary>Shows <paramref name="image"/> (BGRA) as the icon; null, or an unusable image, goes back to the placeholder.</summary>
    public void SetIcon(TemplateImageData? image)
    {
        if (image is null || image.Width <= 0 || image.Height <= 0 || image.Bgra.Length < (long)image.Width * image.Height * 4)
        {
            Icon = null;
            return;
        }
        var bitmap = BitmapSource.Create(
            image.Width, image.Height, 96, 96, PixelFormats.Bgra32, null, image.Bgra.ToArray(), image.Width * 4);
        bitmap.Freeze();
        Icon = bitmap;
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
