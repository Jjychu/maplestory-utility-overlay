using System.ComponentModel;
using System.Runtime.CompilerServices;

namespace MapleOverlay.Features.Fatal;

/// <summary>
/// The Fatal tracker's settings. The settings view binds to it and the module reacts to changes.
/// Not persisted yet: saving/loading through the settings store is connected once that store exists (T4).
/// </summary>
public sealed class FatalSettings : INotifyPropertyChanged
{
    public const double MinIconSize = 24;
    public const double MaxIconSize = 128;
    public const double DefaultIconSize = 48;

    private bool _enabled = true;
    private double _iconSize = DefaultIconSize;
    private bool _playSoundAtZero;

    public event PropertyChangedEventHandler? PropertyChanged;

    /// <summary>When false the module ignores Fatal events and hides its widget.</summary>
    public bool Enabled
    {
        get => _enabled;
        set => Set(ref _enabled, value);
    }

    /// <summary>Widget width and height in device-independent pixels, clamped to [<see cref="MinIconSize"/>, <see cref="MaxIconSize"/>].</summary>
    public double IconSize
    {
        get => _iconSize;
        set => Set(ref _iconSize, double.IsNaN(value) ? DefaultIconSize : Math.Clamp(value, MinIconSize, MaxIconSize));
    }

    /// <summary>Play a sound when the countdown reaches zero.</summary>
    public bool PlaySoundAtZero
    {
        get => _playSoundAtZero;
        set => Set(ref _playSoundAtZero, value);
    }

    private void Set<T>(ref T field, T value, [CallerMemberName] string? name = null)
    {
        if (EqualityComparer<T>.Default.Equals(field, value))
        {
            return;
        }
        field = value;
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
    }
}
