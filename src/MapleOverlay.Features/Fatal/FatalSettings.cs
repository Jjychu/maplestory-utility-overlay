using System.ComponentModel;
using System.Runtime.CompilerServices;

namespace MapleOverlay.Features.Fatal;

/// <summary>When the Fatal widget is on screen.</summary>
public enum FatalDisplayMode
{
    /// <summary>Always, until the module is turned off. Before the first trigger and after the countdown ran out it shows the dark icon without digits.</summary>
    AlwaysOn,

    /// <summary>Only while a boss fight is in progress (needs the boss HP bar detector, T14).</summary>
    BossFightsOnly,

    /// <summary>Hide once Fatal stops triggering (the countdown ran out and no new trigger came within the grace period).</summary>
    HideWhenStopped,
}

/// <summary>A choice for the settings view.</summary>
public sealed record FatalDisplayModeOption(FatalDisplayMode Mode, string Label);

/// <summary>
/// The Fatal tracker's settings. The settings view binds to it, the module reacts to changes and saves them
/// to its settings section (the "fatal" section of the settings file).
/// </summary>
public sealed class FatalSettings : INotifyPropertyChanged
{
    public const double MinIconSize = 24;
    public const double MaxIconSize = 128;
    public const double DefaultIconSize = 48;

    private bool _enabled = true;
    private double _iconSize = DefaultIconSize;
    private bool _playSoundAtZero;
    private FatalDisplayMode _displayMode = FatalDisplayMode.AlwaysOn;

    /// <summary>The choices for <see cref="DisplayMode"/>, as the settings view lists them.</summary>
    public static IReadOnlyList<FatalDisplayModeOption> DisplayModeOptions { get; } =
    [
        new(FatalDisplayMode.AlwaysOn, "Always on"),
        new(FatalDisplayMode.BossFightsOnly, "Only during boss fights"),
        new(FatalDisplayMode.HideWhenStopped, "Hide when Fatal stops triggering"),
    ];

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

    /// <summary>When to show the icon. Files saved before this setting existed load with the default, <see cref="FatalDisplayMode.AlwaysOn"/>.</summary>
    public FatalDisplayMode DisplayMode
    {
        get => _displayMode;
        set => Set(ref _displayMode, Enum.IsDefined(value) ? value : FatalDisplayMode.AlwaysOn);
    }

    /// <summary>Copies every setting from <paramref name="other"/>, raising change notifications for those that differ.</summary>
    public void CopyFrom(FatalSettings other)
    {
        ArgumentNullException.ThrowIfNull(other);
        Enabled = other.Enabled;
        IconSize = other.IconSize;
        PlaySoundAtZero = other.PlaySoundAtZero;
        DisplayMode = other.DisplayMode;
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
