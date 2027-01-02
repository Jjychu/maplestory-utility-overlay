using System.ComponentModel;
using System.Runtime.CompilerServices;
using MapleOverlay.Core.Alerts;

namespace MapleOverlay.Features.Charges;

/// <summary>What one tracked skill does when its count reaches a number. Everything starts switched off.</summary>
public sealed class ChargeAlert : INotifyPropertyChanged, ISoundChoice, IGlowColorChoice, IGlowPreviewChoice
{
    public const int MaxNumber = 999;
    public const int DefaultNumber = 5;
    public const int MinOpacityPercent = 1;
    public const int MaxOpacityPercent = 100;

    private int _at = DefaultNumber;
    private bool _buildUp;
    private int _from = 1;
    private int? _peak;
    private bool _banner;
    private bool _sound;
    private string? _soundPath;
    private double _soundVolume = SoundDefaults.Volume;
    private bool _glow;
    private bool _glowTracker = true;
    private bool _glowGame;
    private GlowStyle? _glowStyle;
    private int? _glowSpeed;
    private bool _glowPlayOnce;
    private string _glowColor = AlertColor.DefaultGlow.ToHex();
    private int _fromPercent = 30;
    private int _toPercent = 100;
    public event PropertyChangedEventHandler? PropertyChanged;

    /// <summary>The banner and sound go off when the count reaches this; 0 is "the number is gone".</summary>
    public int At { get => _at; set => Set(ref _at, Math.Clamp(value, 0, MaxNumber)); }

    /// <summary>The glow starts faint at <see cref="From"/> and grow to full strength at <see cref="Peak"/>.</summary>
    public bool BuildUp { get => _buildUp; set => Set(ref _buildUp, value); }

    public int From { get => _from; set => Set(ref _from, Math.Clamp(value, 0, MaxNumber)); }

    /// <summary>Where the build-up reaches full strength; null is <see cref="At"/>.</summary>
    public int? Peak { get => _peak; set => Set(ref _peak, value is { } n ? Math.Clamp(n, 0, MaxNumber) : null); }

    public bool Banner { get => _banner; set => Set(ref _banner, value); }

    public bool Sound { get => _sound; set => Set(ref _sound, value); }

    public string? SoundPath { get => _soundPath; set => Set(ref _soundPath, string.IsNullOrWhiteSpace(value) ? null : value.Trim()); }

    public double SoundVolume { get => _soundVolume; set => Set(ref _soundVolume, SoundDefaults.Clamp(value)); }

    public bool Glow { get => _glow; set => Set(ref _glow, value); }

    /// <summary>Glow the icon this app shows.</summary>
    public bool GlowTracker { get => _glowTracker; set => Set(ref _glowTracker, value); }

    /// <summary>Glow the game's own icon: the quickslot cell, or the buff on the buff bar.</summary>
    public bool GlowGame { get => _glowGame; set => Set(ref _glowGame, value); }

    public GlowStyle? GlowStyle { get => _glowStyle; set => Set(ref _glowStyle, value); }

    /// <summary>How fast the moving styles go, in percent; null is the speed set for all glows.</summary>
    public int? GlowSpeed
    {
        get => _glowSpeed;
        set
        {
            Set(ref _glowSpeed, value is { } n ? Math.Clamp(n, AlertSettings.MinGlowSpeedPercent, AlertSettings.MaxGlowSpeedPercent) : null);
            Raise(nameof(IGlowPreviewChoice.GlowSpeedPercent)); // the preview goes by this name
        }
    }

    /// <summary>Play the glow once, then hold the glow round the edge (only the styles that <see cref="GlowStyles.CanPlayOnce"/>).</summary>
    public bool GlowPlayOnce { get => _glowPlayOnce; set => Set(ref _glowPlayOnce, value); }

    public string GlowColor
    {
        get => _glowColor;
        set
        {
            if (AlertColor.TryParse(value, out var color))
            {
                Set(ref _glowColor, color.ToHex());
            }
        }
    }

    /// <summary>Opacity of the glow where the build-up starts.</summary>
    public int FromPercent { get => _fromPercent; set => Set(ref _fromPercent, Math.Clamp(value, MinOpacityPercent, MaxOpacityPercent)); }

    /// <summary>Opacity at full strength; also the only one without a build-up.</summary>
    public int ToPercent
    {
        get => _toPercent;
        set
        {
            Set(ref _toPercent, Math.Clamp(value, MinOpacityPercent, MaxOpacityPercent));
            Raise(nameof(IGlowPreviewChoice.GlowIntensity)); // the preview goes by this name
        }
    }

    double IGlowPreviewChoice.GlowIntensity => ToPercent / 100.0;

    bool? IGlowPreviewChoice.GlowPlayOnce => GlowPlayOnce;

    int IGlowPreviewChoice.GlowSpeedPercent => GlowSpeed ?? AlertSettings.DefaultGlowSpeedPercent;

    /// <summary>Whether <paramref name="count"/> has reached <see cref="At"/>, from the side the count comes from.</summary>
    public bool Reached(int count) => At == 0 ? count == 0 : Falling ? count <= At : count >= At;

    /// <summary>The opacity of the glow at <paramref name="count"/>: 0 is off.</summary>
    public double Opacity(int count)
    {
        var level = Level(count);
        if (level <= 0)
        {
            return 0;
        }
        if (!BuildUp)
        {
            return ToPercent / 100.0;
        }
        // The first step of the build-up is at From, the last at To.
        var steps = Math.Abs((Peak ?? At) - From) + 1;
        var along = steps <= 1 ? 1 : (level * steps - 1) / (steps - 1);
        return Math.Round(FromPercent + (ToPercent - FromPercent) * along) / 100;
    }

    /// <summary>How far the build-up is at <paramref name="count"/>: 0 is off, 1 is full.</summary>
    public double Level(int count)
    {
        if (!BuildUp)
        {
            return Reached(count) ? 1 : 0;
        }
        var peak = Peak ?? At;
        var steps = Math.Abs(peak - From) + 1;
        var done = (Falling ? From - count : count - From) + 1;
        return Math.Clamp((double)done / steps, 0, 1);
    }

    private bool Falling => BuildUp && From > (Peak ?? At);

    private void Set<T>(ref T field, T value, [CallerMemberName] string? name = null)
    {
        if (!EqualityComparer<T>.Default.Equals(field, value))
        {
            field = value;
            Raise(name);
        }
    }

    private void Raise(string? name) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}
