using System.ComponentModel;
using System.Runtime.CompilerServices;

namespace MapleOverlay.Features.Fatal;

/// <summary>What the Fatal widget shows. Updated by <see cref="FatalModule"/> on the UI thread.</summary>
public sealed class FatalWidgetViewModel : INotifyPropertyChanged
{
    private bool _isVisible;
    private int _secondsRemaining;
    private double _size = FatalSettings.DefaultIconSize;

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

    public string CountdownText => SecondsRemaining.ToString(System.Globalization.CultureInfo.InvariantCulture);

    /// <summary>Widget width and height.</summary>
    public double Size
    {
        get => _size;
        set => Set(ref _size, value);
    }

    public void Show(TimeSpan remaining)
    {
        SecondsRemaining = Math.Max(0, (int)Math.Ceiling(remaining.TotalSeconds - 1e-9));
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
