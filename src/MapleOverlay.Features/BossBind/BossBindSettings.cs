using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Text.Json.Serialization;
using MapleOverlay.Core.Alerts;

namespace MapleOverlay.Features.BossBind;

/// <summary>
/// The Boss Bind page's settings, saved globally (not per character: a bind is the boss's, the same whichever character
/// is played). The page binds to it, the module reacts to changes and saves them to its settings section.
/// </summary>
public sealed class BossBindSettings : INotifyPropertyChanged, ISoundChoice, IScreenGlowChoice, IRecentColors
{
    /// <summary>Early warnings: whole seconds before the end, from 1 to this.</summary>
    public const int MaxWarnSeconds = 30;

    /// <summary>At most this many early warning times (the moment the bind ends is not counted).</summary>
    public const int MaxWarnings = 4;

    public const string DefaultGlowColor = "#FF5A4A";

    private const int MaxRecentColors = 8;

    private readonly ObservableCollection<int> _warnSeconds = [3];
    private bool _replacing;
    private bool _showBanner = true;
    private bool _playSound = true;
    private bool _screenGlow = true;
    private bool _alertAtEnd = true;
    private int _endDelayMilliseconds = DefaultEndDelayMilliseconds;
    private int _countdownSeconds;
    private bool _tickSound;
    private string? _tickSoundPath;
    private double _tickSoundVolume = SoundDefaults.Volume;
    private TickChoice? _tickChoice;
    private string? _soundPath;
    private double _soundVolume = SoundDefaults.Volume;
    private readonly ScreenGlowOptions _look = new() { GlowColor = DefaultGlowColor };
    private List<string> _recentColors = [];

    public BossBindSettings()
    {
        _warnSeconds.CollectionChanged += (_, _) =>
        {
            if (!_replacing)
            {
                Raise(nameof(WarnSeconds));
            }
        };
        _look.PropertyChanged += (_, e) => Raise(e.PropertyName!);
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    /// <summary>Early warnings: seconds before the end (1-30), longest first, at most <see cref="MaxWarnings"/>.</summary>
    public ObservableCollection<int> WarnSeconds
    {
        get => _warnSeconds;
        set
        {
            var cleaned = Normalize(value ?? []);
            if (!cleaned.SequenceEqual(_warnSeconds))
            {
                Replace(cleaned);
            }
        }
    }

    private List<int> _bannerOff = [];
    private List<int> _soundOff = [];

    /// <summary>The warning times (0: the end) that show no banner.</summary>
    public List<int> BannerOffTimes
    {
        get => [.. _bannerOff];
        set => SetOff(ref _bannerOff, value, nameof(BannerOffTimes));
    }

    /// <summary>The warning times (0: the end) that play no sound.</summary>
    public List<int> SoundOffTimes
    {
        get => [.. _soundOff];
        set => SetOff(ref _soundOff, value, nameof(SoundOffTimes));
    }

    private void SetOff(ref List<int> field, List<int>? value, string name)
    {
        List<int> next = [.. (value ?? []).Where(t => t is >= 0 and <= MaxWarnSeconds).Distinct().OrderDescending()];
        if (!next.SequenceEqual(field))
        {
            field = next;
            Raise(name);
        }
    }

    /// <summary>How late "Boss bind ended" can come after the estimated end, at most, in milliseconds.</summary>
    public const int MaxEndDelayMilliseconds = 1000;

    /// <summary>The end delay a new setup starts with, and what the Reset button goes back to: 0.1 s and then 0.3 s were early in game.</summary>
    public const int DefaultEndDelayMilliseconds = 700;

    /// <summary>
    /// How long after the estimated end "Boss bind ended" comes (0 to 1000 ms, steps of 50). The estimate is the last
    /// number read plus its seconds, which is accurate to a frame or two; raise this if the alert comes early, lower it if late.
    /// </summary>
    public int EndDelayMilliseconds
    {
        get => _endDelayMilliseconds;
        set => Set(ref _endDelayMilliseconds, (int)(Math.Round(Math.Clamp(value, 0, MaxEndDelayMilliseconds) / 50.0) * 50));
    }

    /// <summary>The longest countdown that can be set, in seconds.</summary>
    public const int MaxCountdownSeconds = 30;

    /// <summary>
    /// For this many seconds before the bind ends the banner counts down a second at a time ("Boss bind ending in 3s"),
    /// with the countdown sound if that is on (0: no countdown, the default).
    /// </summary>
    public int CountdownSeconds
    {
        get => _countdownSeconds;
        set => Set(ref _countdownSeconds, Math.Clamp(value, 0, MaxCountdownSeconds));
    }

    /// <summary>A sound at each second of the countdown.</summary>
    public bool TickSound
    {
        get => _tickSound;
        set => Set(ref _tickSound, value);
    }

    /// <summary>A .wav or .mp3 for the countdown's ticks; null plays the built-in tick.</summary>
    public string? TickSoundPath
    {
        get => _tickSoundPath;
        set => Set(ref _tickSoundPath, string.IsNullOrWhiteSpace(value) ? null : value.Trim());
    }

    /// <summary>The countdown ticks' volume, 0 to 1.</summary>
    public double TickSoundVolume
    {
        get => _tickSoundVolume;
        set => Set(ref _tickSoundVolume, SoundDefaults.Clamp(value));
    }

    /// <summary>The tick sound as a choice the sound options can edit.</summary>
    [JsonIgnore]
    public ISoundChoice TickSoundOptions => _tickChoice ??= new TickChoice(this);

    /// <summary>Alert too at the moment the bind ends.</summary>
    public bool AlertAtEnd
    {
        get => _alertAtEnd;
        set => Set(ref _alertAtEnd, value);
    }

    /// <summary>Show a banner at each time.</summary>
    public bool ShowBanner
    {
        get => _showBanner;
        set => Set(ref _showBanner, value);
    }

    /// <summary>Play the sound at each time.</summary>
    public bool PlaySound
    {
        get => _playSound;
        set => Set(ref _playSound, value);
    }

    /// <summary>Glow the screen's edges at each time (there is no quickslot cell for a bind, so it is the screen glow).</summary>
    public bool ScreenGlow
    {
        get => _screenGlow;
        set => Set(ref _screenGlow, value);
    }

    /// <summary>A .wav or .mp3; null plays the built-in sound.</summary>
    public string? SoundPath
    {
        get => _soundPath;
        set => Set(ref _soundPath, string.IsNullOrWhiteSpace(value) ? null : value.Trim());
    }

    public double SoundVolume
    {
        get => _soundVolume;
        set => Set(ref _soundVolume, SoundDefaults.Clamp(value));
    }

    // The screen glow's look is the same set of options as on the Skill notifier and Summons pages (see ScreenGlowOptions).
    // Files saved before they were added have only the colour; the rest start at the shared defaults.

    /// <summary>The screen glow's colour, <c>#RRGGBB</c>; anything else keeps the colour it had.</summary>
    public string GlowColor
    {
        get => _look.GlowColor;
        set => _look.GlowColor = value;
    }

    [JsonConverter(typeof(LenientEnumConverter<ScreenGlowPattern>))]
    public ScreenGlowPattern Pattern
    {
        get => _look.Pattern;
        set => _look.Pattern = value;
    }

    [JsonConverter(typeof(LenientEnumConverter<ScreenGlowMotion>))]
    public ScreenGlowMotion Motion
    {
        get => _look.Motion;
        set => _look.Motion = value;
    }

    public double Intensity
    {
        get => _look.Intensity;
        set => _look.Intensity = value;
    }

    /// <summary>The most it lasts, in ms.</summary>
    public int Milliseconds
    {
        get => _look.Milliseconds;
        set => _look.Milliseconds = value;
    }

    public int FadeMilliseconds
    {
        get => _look.FadeMilliseconds;
        set => _look.FadeMilliseconds = value;
    }

    public int MotionSpeed
    {
        get => _look.MotionSpeed;
        set => _look.MotionSpeed = value;
    }

    public int Cycles
    {
        get => _look.Cycles;
        set => _look.Cycles = value;
    }

    [JsonConverter(typeof(LenientEnumConverter<ScreenGlowAfter>))]
    public ScreenGlowAfter After
    {
        get => _look.After;
        set => _look.After = value;
    }

    public int RampMilliseconds
    {
        get => _look.RampMilliseconds;
        set => _look.RampMilliseconds = value;
    }

    public int BarPercent
    {
        get => _look.BarPercent;
        set => _look.BarPercent = value;
    }

    public int Corners
    {
        get => _look.Corners;
        set => _look.Corners = value;
    }

    public int SizePercent
    {
        get => _look.SizePercent;
        set => _look.SizePercent = value;
    }

    public int Sides
    {
        get => _look.Sides;
        set => _look.Sides = value;
    }

    [JsonConverter(typeof(LenientEnumConverter<ScreenGlowArea>))]
    public ScreenGlowArea Area
    {
        get => _look.Area;
        set => _look.Area = value;
    }

    public bool Choppy
    {
        get => _look.Choppy;
        set => _look.Choppy = value;
    }

    public bool Repeat
    {
        get => _look.Repeat;
        set => _look.Repeat = value;
    }

    public int FadeInMilliseconds
    {
        get => _look.FadeInMilliseconds;
        set => _look.FadeInMilliseconds = value;
    }

    public int PatternSpeed
    {
        get => _look.PatternSpeed;
        set => _look.PatternSpeed = value;
    }

    private ScreenGlowOptions? _secondGlow;

    /// <summary>The second screen glow layer, from the other kind than <see cref="Pattern"/>; off until switched on.</summary>
    public ScreenGlowOptions SecondGlow
    {
        get
        {
            if (_secondGlow is null)
            {
                SecondGlow = new ScreenGlowOptions();
            }
            return _secondGlow!;
        }
        set
        {
            _secondGlow = value ?? new ScreenGlowOptions();
            _secondGlow.PropertyChanged += (_, _) => Raise(nameof(SecondGlow));
        }
    }

    ScreenGlowOptions? IScreenGlowChoice.Second => SecondGlow;

    /// <summary>The colours last picked in the colour picker, newest first.</summary>
    public List<string> RecentColors
    {
        get => _recentColors;
        set => _recentColors = [.. (value ?? []).Where(c => AlertColor.TryParse(c, out _)).Distinct().Take(MaxRecentColors)];
    }

    public void RememberColor(string color)
    {
        if (!AlertColor.TryParse(color, out var parsed))
        {
            return;
        }
        var hex = parsed.ToHex();
        _recentColors.RemoveAll(c => string.Equals(c, hex, StringComparison.OrdinalIgnoreCase));
        _recentColors.Insert(0, hex);
        if (_recentColors.Count > MaxRecentColors)
        {
            _recentColors.RemoveRange(MaxRecentColors, _recentColors.Count - MaxRecentColors);
        }
        Raise(nameof(RecentColors));
    }

    /// <summary>Adds an early warning time (clamped to 1-30). False if it is already there or the list is full.</summary>
    public bool AddWarning(int seconds)
    {
        seconds = Math.Clamp(seconds, 1, MaxWarnSeconds);
        if (_warnSeconds.Contains(seconds) || _warnSeconds.Count >= MaxWarnings)
        {
            return false;
        }
        Replace(Normalize(_warnSeconds.Append(seconds)));
        return true;
    }

    public bool RemoveWarning(int seconds)
    {
        if (!_warnSeconds.Contains(seconds))
        {
            return false;
        }
        Replace(_warnSeconds.Where(s => s != seconds).ToList());
        return true;
    }

    public void CopyFrom(BossBindSettings other)
    {
        ArgumentNullException.ThrowIfNull(other);
        WarnSeconds = new ObservableCollection<int>(other.WarnSeconds);
        AlertAtEnd = other.AlertAtEnd;
        BannerOffTimes = other.BannerOffTimes;
        SoundOffTimes = other.SoundOffTimes;
        EndDelayMilliseconds = other.EndDelayMilliseconds;
        CountdownSeconds = other.CountdownSeconds;
        TickSound = other.TickSound;
        TickSoundPath = other.TickSoundPath;
        TickSoundVolume = other.TickSoundVolume;
        ShowBanner = other.ShowBanner;
        PlaySound = other.PlaySound;
        ScreenGlow = other.ScreenGlow;
        SoundPath = other.SoundPath;
        SoundVolume = other.SoundVolume;
        _look.CopyFrom(other);
        SecondGlow.CopyFrom(other.SecondGlow); // not part of the first layer's look
        RecentColors = [.. other.RecentColors];
    }

    public bool SameAs(BossBindSettings other)
    {
        ArgumentNullException.ThrowIfNull(other);
        return WarnSeconds.SequenceEqual(other.WarnSeconds) && AlertAtEnd == other.AlertAtEnd
            && BannerOffTimes.SequenceEqual(other.BannerOffTimes) && SoundOffTimes.SequenceEqual(other.SoundOffTimes)
            && EndDelayMilliseconds == other.EndDelayMilliseconds && CountdownSeconds == other.CountdownSeconds && TickSound == other.TickSound && TickSoundPath == other.TickSoundPath
            && TickSoundVolume == other.TickSoundVolume && ShowBanner == other.ShowBanner
            && PlaySound == other.PlaySound && ScreenGlow == other.ScreenGlow && SoundPath == other.SoundPath
            && SoundVolume == other.SoundVolume && _look.SameAs(other) && SecondGlow.Signature() == other.SecondGlow.Signature();
    }

    private static List<int> Normalize(IEnumerable<int> seconds) =>
        seconds.Where(s => s is >= 1 and <= MaxWarnSeconds).Distinct().OrderByDescending(s => s).Take(MaxWarnings).ToList();

    // The list instance stays (the page binds to it); only its content changes, with one notification once it is whole.
    private void Replace(List<int> cleaned)
    {
        _replacing = true;
        try
        {
            _warnSeconds.Clear();
            foreach (var seconds in cleaned)
            {
                _warnSeconds.Add(seconds);
            }
        }
        finally
        {
            _replacing = false;
        }
        Raise(nameof(WarnSeconds));
    }

    private sealed class TickChoice : ISwitchedSoundChoice
    {
        private readonly BossBindSettings _settings;

        public TickChoice(BossBindSettings settings)
        {
            _settings = settings;
            settings.PropertyChanged += (_, e) =>
            {
                if (e.PropertyName == nameof(TickSound))
                {
                    PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(ISwitchedSoundChoice.On)));
                }
                else if (e.PropertyName == nameof(TickSoundPath))
                {
                    PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(ISoundChoice.SoundPath)));
                }
                else if (e.PropertyName == nameof(TickSoundVolume))
                {
                    PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(ISoundChoice.SoundVolume)));
                }
            };
        }

        public event PropertyChangedEventHandler? PropertyChanged;

        public bool IsTick => true;

        public bool? On
        {
            get => _settings.TickSound;
            set => _settings.TickSound = value ?? _settings.TickSound;
        }

        public string? SoundPath
        {
            get => _settings.TickSoundPath;
            set => _settings.TickSoundPath = value;
        }

        public double SoundVolume
        {
            get => _settings.TickSoundVolume;
            set => _settings.TickSoundVolume = value;
        }
    }

    private void Raise(string name) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));

    private void Set<T>(ref T field, T value, [CallerMemberName] string? name = null)
    {
        if (EqualityComparer<T>.Default.Equals(field, value))
        {
            return;
        }
        field = value;
        Raise(name!);
    }
}
