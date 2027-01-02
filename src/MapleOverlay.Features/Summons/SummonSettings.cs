using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Text.Json.Serialization;
using MapleOverlay.Core;
using MapleOverlay.Core.Alerts;

namespace MapleOverlay.Features.Summons;

/// <summary>One more time a summon warns at, besides <see cref="Summon.WarnSeconds"/>.</summary>
public sealed class SummonWarning : INotifyPropertyChanged
{
    private int _seconds = Summon.DefaultExtraWarnSeconds;

    public event PropertyChangedEventHandler? PropertyChanged;

    public int Seconds
    {
        get => _seconds;
        set
        {
            var clamped = Math.Clamp(value, Summon.MinWarnSeconds, Summon.MaxWarnSeconds);
            if (clamped != _seconds)
            {
                _seconds = clamped;
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Seconds)));
            }
        }
    }
}

/// <summary>The picked quickslot's picture while ready: what its ready flash is measured against.</summary>
public sealed class SlotPicture
{
    public int Width { get; set; }

    public int Height { get; set; }

    public byte[] Bgra { get; set; } = [];

    public static SlotPicture? From(TemplateImageData? image) =>
        image is null ? null : new SlotPicture { Width = image.Width, Height = image.Height, Bgra = image.Bgra.ToArray() };

    public TemplateImageData? ToImage() =>
        Width > 0 && Height > 0 && Bgra.Length == Width * Height * 4 ? new TemplateImageData(Width, Height, Bgra) : null;
}

/// <summary>One summon the player can be warned about, and how. Its icon is calibrated under <see cref="Id"/>.</summary>
public sealed class Summon : ISoundChoice, IGlowColorChoice, IIconSource, System.Text.Json.Serialization.IJsonOnDeserialized
{
    /// <summary>Below zero: that long after the summon ran out, if it wasn't recast.</summary>
    public const int MinWarnSeconds = -30;
    public const int MaxWarnSeconds = 30;
    public const int MinRepeatSeconds = 3;
    public const int MaxRepeatSeconds = 30;
    public const int DefaultRepeatSeconds = 3;
    public const int DefaultWarnSeconds = 10;
    public const int DefaultExtraWarnSeconds = 20;
    public const int MaxExtraWarnings = 3;
    public const int DefaultGlowSeconds = 10;

    /// <summary>No glow outlasts this, whatever ends it.</summary>
    public const int MaxGlowSeconds = 60;
    public const int MaxNameLength = 40;

    private string _id = "";
    private string _name = "";
    private bool _enabled;
    private bool _universal;
    private int _warnSeconds = DefaultWarnSeconds;
    private bool _showBanner = true;
    private bool _playSound = true;
    private string? _soundPath;
    private double _soundVolume = SoundDefaults.Volume;
    private bool _glow = true;
    private string _glowColor = AlertColor.DefaultGlow.ToHex();
    private GlowStyle? _glowStyle;
    private QuickslotSlot? _slot;
    private string _status = "";
    private bool _isMissing;
    private TemplateImageData? _icon;
    private bool _glowWhenReady;
    private double _glowSeconds = DefaultGlowSeconds;
    private bool _hasOwnGlow;
    private double _glowIntensity = 0.7;
    private int _glowStopFadeMilliseconds = AlertSettings.DefaultGlowStopFadeMilliseconds;
    private int _glowSpeedPercent = AlertSettings.DefaultGlowSpeedPercent;
    private bool _glowPlayOnce;
    private bool _legacyGlowTimed;
    private int? _legacyGlowLimitSeconds;
    private bool _repeatUntilRecast;
    private int _repeatSeconds = DefaultRepeatSeconds;
    private int _countdownSeconds;
    private bool _onlyInBossFights;
    private bool _endsWithIcon;
    private bool _borderGlow;
    private string _borderColor = AlertColor.DefaultGlow.ToHex();
    private ScreenGlowPattern _borderPattern;
    private ScreenGlowMotion _borderMotion;
    private int _borderFadeMilliseconds = DefaultBorderFadeMilliseconds;
    private double _borderIntensity = 0.7;
    private int _borderMilliseconds = 5000;
    private int _borderMotionSpeed = ScreenGlowLimits.DefaultMotionSpeed;
    private int _borderCycles;
    private ScreenGlowAfter _borderAfter;
    private int _borderRampMilliseconds = ScreenGlowLimits.DefaultRampMilliseconds;
    private int _borderBarPercent = ScreenGlowLimits.DefaultBarPercent;
    private bool _borderRepeat;
    private int _borderCorners = (int)ScreenCorners.All;
    private int _borderSizePercent = ScreenGlowLimits.DefaultSizePercent;
    private int _borderSides = (int)ScreenSides.All;
    private ScreenGlowArea _borderArea;
    private bool _borderChoppy;
    private BorderGlowChoice? _borderGlowChoice;
    private bool _tickSound;
    private string? _tickSoundPath;
    private double _tickSoundVolume = SoundDefaults.Volume;
    private TickSoundChoice? _tickSoundChoice;
    private SlotPicture? _picture;

    public Summon() => ExtraWarnings.CollectionChanged += OnWarningsChanged;

    public event PropertyChangedEventHandler? PropertyChanged;

    public string Id
    {
        get => _id;
        set => Set(ref _id, value ?? "");
    }

    public string Name
    {
        get => _name;
        set
        {
            var trimmed = (value ?? "").Trim();
            if (trimmed.Length > 0)
            {
                Set(ref _name, trimmed[..Math.Min(trimmed.Length, MaxNameLength)]);
            }
        }
    }

    /// <summary>One the player added that every character has, with the same settings (its slot stays each character's own).</summary>
    public bool Universal
    {
        get => _universal;
        set => Set(ref _universal, value);
    }

    /// <summary>Off until the player turns it on: an enabled summon needs its icon calibrated.</summary>
    public bool Enabled
    {
        get => _enabled;
        set
        {
            if (Set(ref _enabled, value))
            {
                Raise(nameof(CanToggleGlow));
            }
        }
    }

    /// <summary>
    /// Warn when this many seconds are left. The game shows no number under 5, so from there on the time is counted
    /// from the last number read.
    /// </summary>
    public int WarnSeconds
    {
        get => _warnSeconds;
        set => Set(ref _warnSeconds, Math.Clamp(value, MinWarnSeconds, MaxWarnSeconds));
    }

    /// <summary>More times to warn at, up to <see cref="MaxExtraWarnings"/>; each warns once per cast.</summary>
    public ObservableCollection<SummonWarning> ExtraWarnings { get; } = [];

    /// <summary>For loading: System.Text.Json needs a setter.</summary>
    [JsonInclude]
    [JsonPropertyName("MoreWarnings")]
    public List<int> MoreWarnings
    {
        get => ExtraWarnings.Select(w => w.Seconds).ToList();
        private set
        {
            ExtraWarnings.Clear();
            foreach (var seconds in (value ?? []).Take(MaxExtraWarnings))
            {
                ExtraWarnings.Add(new SummonWarning { Seconds = seconds });
            }
        }
    }

    /// <summary>Every time it warns at, longest first.</summary>
    [JsonIgnore]
    public IReadOnlyList<int> WarnTimes => [.. MoreWarnings.Append(WarnSeconds).Distinct().OrderDescending()];

    private List<int> _bannerOff = [];
    private List<int> _soundOff = [];

    /// <summary>The warning times that show no banner.</summary>
    public List<int> BannerOff
    {
        get => [.. _bannerOff];
        set => SetTimes(ref _bannerOff, value);
    }

    /// <summary>The warning times that play no sound.</summary>
    public List<int> SoundOff
    {
        get => [.. _soundOff];
        set => SetTimes(ref _soundOff, value);
    }

    private void SetTimes(ref List<int> field, List<int>? value, [CallerMemberName] string? name = null)
    {
        List<int> next = [.. (value ?? []).Where(t => t is >= MinWarnSeconds and <= MaxWarnSeconds).Distinct().OrderDescending()];
        if (!next.SequenceEqual(field))
        {
            field = next;
            Raise(name!);
        }
    }

    [JsonIgnore]
    public bool CanAddWarning => ExtraWarnings.Count < MaxExtraWarnings;

    public void AddWarning()
    {
        if (CanAddWarning)
        {
            ExtraWarnings.Add(new SummonWarning());
        }
    }

    /// <summary>After the first warning of a cast, warn again every <see cref="RepeatSeconds"/> until recast.</summary>
    /// <summary>
    /// A class summon's alerts (warnings, the countdown and a glow when ready) go off only during a boss fight. Janus and Erda
    /// Shower are for mobbing and ignore it (<see cref="WaitsForBossFight"/>).
    /// </summary>
    public bool OnlyInBossFights
    {
        get => _onlyInBossFights;
        set => Set(ref _onlyInBossFights, value);
    }

    /// <summary>
    /// The end is when the icon goes, not when the counted-on timer reaches 0: for a buff whose icon lingers after its
    /// number has run out. The time left stops at 0 until the icon is gone, and the times after the end count from then.
    /// Off (the default): the end is the time the number gave.
    /// </summary>
    public bool EndsWithIcon
    {
        get => _endsWithIcon;
        set => Set(ref _endsWithIcon, value);
    }

    /// <summary>The summon's alerts wait for a boss fight to start.</summary>
    [JsonIgnore]
    public bool WaitsForBossFight => IsClassSummon && OnlyInBossFights;

    public bool RepeatUntilRecast
    {
        get => _repeatUntilRecast;
        set => Set(ref _repeatUntilRecast, value);
    }

    public int RepeatSeconds
    {
        get => _repeatSeconds;
        set => Set(ref _repeatSeconds, Math.Clamp(value, MinRepeatSeconds, MaxRepeatSeconds));
    }

    public bool ShowBanner
    {
        get => _showBanner;
        set => Set(ref _showBanner, value);
    }

    public bool PlaySound
    {
        get => _playSound;
        set => Set(ref _playSound, value);
    }

    public string? SoundPath
    {
        get => _soundPath;
        set => Set(ref _soundPath, string.IsNullOrWhiteSpace(value) ? null : value);
    }

    public double SoundVolume
    {
        get => _soundVolume;
        set => Set(ref _soundVolume, SoundDefaults.Clamp(value));
    }

    public const int DefaultBorderFadeMilliseconds = 500;
    public const int MaxBorderFadeMilliseconds = ScreenGlowLimits.MaxFadeMilliseconds;
    public const int MinBorderMilliseconds = 200;
    public const int MaxBorderMilliseconds = ScreenGlowLimits.MaxMilliseconds;

    /// <summary>Flash the edges of the whole game screen at each warning.</summary>
    public bool BorderGlow
    {
        get => _borderGlow;
        set => Set(ref _borderGlow, value);
    }

    /// <summary>The screen glow's colour as <c>#RRGGBB</c>; text that isn't a colour keeps the old one.</summary>
    public string BorderColor
    {
        get => _borderColor;
        set
        {
            if (AlertColor.TryParse(value, out var color))
            {
                Set(ref _borderColor, color.ToHex());
            }
        }
    }

    /// <summary>Where the screen glow's colour sits.</summary>
    [JsonConverter(typeof(LenientEnumConverter<ScreenGlowPattern>))]
    public ScreenGlowPattern BorderPattern
    {
        get => _borderPattern;
        set => Set(ref _borderPattern, Enum.IsDefined(value) ? value : ScreenGlowPattern.Edges);
    }

    /// <summary>How the screen glow's strength moves.</summary>
    [JsonConverter(typeof(LenientEnumConverter<ScreenGlowMotion>))]
    public ScreenGlowMotion BorderMotion
    {
        get => _borderMotion;
        set => Set(ref _borderMotion, Enum.IsDefined(value) ? value : ScreenGlowMotion.Steady);
    }

    /// <summary>How long the screen glow takes to fade out when its time is up or the skill is used; 0: gone at once.</summary>
    public int BorderFadeMilliseconds
    {
        get => _borderFadeMilliseconds;
        set => Set(ref _borderFadeMilliseconds, Math.Clamp(value, 0, MaxBorderFadeMilliseconds));
    }

    /// <summary>The screen glow fades away at the end; off, it is gone at once. Derived from <see cref="BorderFadeMilliseconds"/> (older files have only this).</summary>
    public bool BorderFade
    {
        get => _borderFadeMilliseconds > 0;
        set
        {
            if (!value)
            {
                BorderFadeMilliseconds = 0;
            }
            else if (_borderFadeMilliseconds == 0)
            {
                BorderFadeMilliseconds = DefaultBorderFadeMilliseconds;
            }
        }
    }

    public double BorderIntensity
    {
        get => _borderIntensity;
        set => Set(ref _borderIntensity, double.IsFinite(value) ? Math.Clamp(value, 0.1, 1) : _borderIntensity);
    }

    /// <summary>How fast the repeating motions go, in percent of normal.</summary>
    public int BorderMotionSpeed
    {
        get => _borderMotionSpeed;
        set => Set(ref _borderMotionSpeed, Math.Clamp(value, ScreenGlowLimits.MinMotionSpeed, ScreenGlowLimits.MaxMotionSpeed));
    }

    /// <summary>For the motions that play in cycles (<see cref="ScreenGlowMotions.HasCycles"/>): how many times, or 0 to keep repeating.</summary>
    public int BorderCycles
    {
        get => _borderCycles;
        set => Set(ref _borderCycles, Math.Clamp(value, 0, ScreenGlowLimits.MaxCycles));
    }

    /// <summary>What comes after the last of those cycles.</summary>
    [JsonConverter(typeof(LenientEnumConverter<ScreenGlowAfter>))]
    public ScreenGlowAfter BorderAfter
    {
        get => _borderAfter;
        set => Set(ref _borderAfter, Enum.IsDefined(value) ? value : ScreenGlowAfter.Steady);
    }

    /// <summary>For the ramp up motion: how long it takes to reach full strength, in ms.</summary>
    public int BorderRampMilliseconds
    {
        get => _borderRampMilliseconds;
        set => Set(ref _borderRampMilliseconds, Math.Clamp(value, ScreenGlowLimits.MinRampMilliseconds, ScreenGlowLimits.MaxRampMilliseconds));
    }

    /// <summary>For Cinema bars: how far each bar reaches in, in percent of the screen's height.</summary>
    public int BorderBarPercent
    {
        get => _borderBarPercent;
        set => Set(ref _borderBarPercent, Math.Clamp(value, ScreenGlowLimits.MinBarPercent, ScreenGlowLimits.MaxBarPercent));
    }

    /// <summary>For Cinema bars and Corner blooms: start over, rather than hold once built up.</summary>
    public bool BorderRepeat
    {
        get => _borderRepeat;
        set => Set(ref _borderRepeat, value);
    }

    public int BorderCorners
    {
        get => _borderCorners;
        set => Set(ref _borderCorners, ScreenGlowLimits.ValidCorners(value));
    }

    public int BorderSizePercent
    {
        get => _borderSizePercent;
        set => Set(ref _borderSizePercent, Math.Clamp(value, ScreenGlowLimits.MinSizePercent, ScreenGlowLimits.MaxSizePercent));
    }

    public int BorderSides
    {
        get => _borderSides;
        set => Set(ref _borderSides, ScreenGlowLimits.ValidSides(value));
    }

    /// <summary>Whether a particle pattern is all over the screen or only near its edges.</summary>
    [JsonConverter(typeof(LenientEnumConverter<ScreenGlowArea>))]
    public ScreenGlowArea BorderArea
    {
        get => _borderArea;
        set => Set(ref _borderArea, Enum.IsDefined(value) ? value : ScreenGlowArea.Own);
    }

    /// <summary>Whether a pattern that Windows moves holds still between 20 steps a second.</summary>
    public bool BorderChoppy
    {
        get => _borderChoppy;
        set => Set(ref _borderChoppy, value);
    }

    /// <summary>The most the screen glow lasts at each warning.</summary>
    public int BorderMilliseconds
    {
        get => _borderMilliseconds;
        set => Set(ref _borderMilliseconds, Math.Clamp(value, MinBorderMilliseconds, MaxBorderMilliseconds));
    }

    private int _borderFadeInMilliseconds = ScreenGlowLimits.DefaultFadeInMilliseconds;

    /// <summary>How long the screen glow takes to come up, in ms.</summary>
    public int BorderFadeInMilliseconds
    {
        get => _borderFadeInMilliseconds;
        set => Set(ref _borderFadeInMilliseconds, Math.Clamp(value, 0, ScreenGlowLimits.MaxFadeInMilliseconds));
    }

    private int _borderPatternSpeed = ScreenGlowLimits.DefaultPatternSpeed;

    /// <summary>How fast the screen glow's pattern moves, in percent.</summary>
    public int BorderPatternSpeed
    {
        get => _borderPatternSpeed;
        set => Set(ref _borderPatternSpeed, Math.Clamp(value, ScreenGlowLimits.MinPatternSpeed, ScreenGlowLimits.MaxPatternSpeed));
    }

    private ScreenGlowOptions? _borderSecond;

    /// <summary>The second screen glow layer, from the other kind than <see cref="BorderPattern"/>; off until switched on.</summary>
    public ScreenGlowOptions BorderSecond
    {
        get
        {
            if (_borderSecond is null)
            {
                BorderSecond = new ScreenGlowOptions();
            }
            return _borderSecond!;
        }
        set
        {
            _borderSecond = value ?? new ScreenGlowOptions();
            _borderSecond.PropertyChanged += (_, _) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(BorderSecond)));
        }
    }

    /// <summary>The screen glow as the shared screen glow options take it.</summary>
    [JsonIgnore]
    public IScreenGlowChoice BorderGlowOptions => _borderGlowChoice ??= new BorderGlowChoice(this);

    private sealed class BorderGlowChoice : IScreenGlowChoice
    {
        private readonly Summon _summon;

        public BorderGlowChoice(Summon summon)
        {
            _summon = summon;
            summon.PropertyChanged += (_, e) =>
            {
                var name = e.PropertyName switch
                {
                    nameof(BorderColor) => nameof(GlowColor),
                    nameof(BorderPattern) => nameof(Pattern),
                    nameof(BorderMotion) => nameof(Motion),
                    nameof(BorderIntensity) => nameof(Intensity),
                    nameof(BorderMilliseconds) => nameof(Milliseconds),
                    nameof(BorderFadeMilliseconds) => nameof(FadeMilliseconds),
                    nameof(BorderMotionSpeed) => nameof(MotionSpeed),
                    nameof(BorderCycles) => nameof(Cycles),
                    nameof(BorderAfter) => nameof(After),
                    nameof(BorderRampMilliseconds) => nameof(RampMilliseconds),
                    nameof(BorderBarPercent) => nameof(BarPercent),
                    nameof(BorderRepeat) => nameof(Repeat),
                    nameof(BorderCorners) => nameof(Corners),
                    nameof(BorderSizePercent) => nameof(SizePercent),
                    nameof(BorderSides) => nameof(Sides),
                    nameof(BorderArea) => nameof(Area),
                    nameof(BorderChoppy) => nameof(Choppy),
                    nameof(BorderFadeInMilliseconds) => nameof(FadeInMilliseconds),
                    nameof(BorderPatternSpeed) => nameof(PatternSpeed),
                    _ => null,
                };
                if (name is not null)
                {
                    PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
                }
            };
        }

        public event PropertyChangedEventHandler? PropertyChanged;

        public string GlowColor { get => _summon.BorderColor; set => _summon.BorderColor = value; }

        public ScreenGlowPattern Pattern { get => _summon.BorderPattern; set => _summon.BorderPattern = value; }

        public ScreenGlowMotion Motion { get => _summon.BorderMotion; set => _summon.BorderMotion = value; }

        public double Intensity { get => _summon.BorderIntensity; set => _summon.BorderIntensity = value; }

        public int Milliseconds { get => _summon.BorderMilliseconds; set => _summon.BorderMilliseconds = value; }

        public int FadeMilliseconds { get => _summon.BorderFadeMilliseconds; set => _summon.BorderFadeMilliseconds = value; }

        public int MotionSpeed { get => _summon.BorderMotionSpeed; set => _summon.BorderMotionSpeed = value; }

        public int Cycles { get => _summon.BorderCycles; set => _summon.BorderCycles = value; }
        public ScreenGlowAfter After { get => _summon.BorderAfter; set => _summon.BorderAfter = value; }

        public int RampMilliseconds { get => _summon.BorderRampMilliseconds; set => _summon.BorderRampMilliseconds = value; }
        public int BarPercent { get => _summon.BorderBarPercent; set => _summon.BorderBarPercent = value; }
        public bool Repeat { get => _summon.BorderRepeat; set => _summon.BorderRepeat = value; }
        public int Corners { get => _summon.BorderCorners; set => _summon.BorderCorners = value; }
        public int SizePercent { get => _summon.BorderSizePercent; set => _summon.BorderSizePercent = value; }
        public int Sides { get => _summon.BorderSides; set => _summon.BorderSides = value; }
        public ScreenGlowArea Area { get => _summon.BorderArea; set => _summon.BorderArea = value; }
        public bool Choppy { get => _summon.BorderChoppy; set => _summon.BorderChoppy = value; }

        public ScreenGlowOptions? Second => _summon.BorderSecond;

        public int PatternSpeed { get => _summon.BorderPatternSpeed; set => _summon.BorderPatternSpeed = value; }

        public int FadeInMilliseconds { get => _summon.BorderFadeInMilliseconds; set => _summon.BorderFadeInMilliseconds = value; }
    }

    /// <summary>The longest countdown that can be set, in seconds.</summary>
    public const int MaxCountdownSeconds = 30;

    /// <summary>
    /// For this many seconds before it runs out the banner counts down a second at a time ("ending in 3s"), with the
    /// countdown sound if that is on (0: no countdown).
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
    public ISoundChoice TickSoundOptions => _tickSoundChoice ??= new TickSoundChoice(this);

    private sealed class TickSoundChoice : ISwitchedSoundChoice
    {
        private readonly Summon _summon;

        public TickSoundChoice(Summon summon)
        {
            _summon = summon;
            summon.PropertyChanged += (_, e) =>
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
            get => _summon.TickSound;
            set => _summon.TickSound = value ?? _summon.TickSound;
        }

        public string? SoundPath
        {
            get => _summon.TickSoundPath;
            set => _summon.TickSoundPath = value;
        }

        public double SoundVolume
        {
            get => _summon.TickSoundVolume;
            set => _summon.TickSoundVolume = value;
        }
    }

    /// <summary>Glow on <see cref="Slot"/>, when <see cref="GlowWhenReady"/> says; does nothing without a slot.</summary>
    public bool Glow
    {
        get => _glow;
        set
        {
            if (Set(ref _glow, value))
            {
                Raise(nameof(GlowOptionsOn));
            }
        }
    }

    /// <summary>A glow needs a slot to be on: without one its switch is greyed out.</summary>
    [JsonIgnore]
    public bool CanToggleGlow => Enabled && Slot is not null;

    /// <summary>Whether the glow's own options mean anything.</summary>
    [JsonIgnore]
    public bool GlowOptionsOn => Glow && Slot is not null;

    /// <summary>
    /// False: the glow starts at each warning and lasts until a recast. True: it starts when the slot comes off
    /// cooldown and lasts until the skill is used, for summons whose cooldown outlasts them.
    /// </summary>
    public bool GlowWhenReady
    {
        get => _glowWhenReady;
        set
        {
            Set(ref _glowWhenReady, value);
        }
    }

    /// <summary>
    /// The glow's max duration, 1-60 s: it stays until the summon is recast (or, with <see cref="GlowWhenReady"/>, until
    /// the skill is used) and stops after this long at the latest, in case that was not seen.
    /// </summary>
    public double GlowSeconds
    {
        get => _glowSeconds;
        set => Set(ref _glowSeconds, Math.Round(Math.Clamp(value, 1, MaxGlowSeconds), 1));
    }

    /// <summary>
    /// Whether the glow has its own strength, fade and speed yet. They are copied from the glow settings for all skills when
    /// a summon is first loaded without them, and are the summon's own from then on.
    /// </summary>
    public bool HasOwnGlow
    {
        get => _hasOwnGlow;
        set => Set(ref _hasOwnGlow, value);
    }

    /// <summary>The glow's strength, 0.1-1.</summary>
    public double GlowIntensity
    {
        get => _glowIntensity;
        set => Set(ref _glowIntensity, double.IsFinite(value) ? Math.Clamp(value, 0.1, 1) : _glowIntensity);
    }

    /// <summary>How long the glow takes to fade out when it is stopped early (recast, skill used).</summary>
    public int GlowStopFadeMilliseconds
    {
        get => _glowStopFadeMilliseconds;
        set => Set(ref _glowStopFadeMilliseconds, Math.Clamp(value, 0, AlertSettings.MaxGlowStopFadeMilliseconds));
    }

    /// <summary>How fast the moving glow styles go, in percent of normal.</summary>
    public int GlowSpeedPercent
    {
        get => _glowSpeedPercent;
        set => Set(ref _glowSpeedPercent, Math.Clamp(value, AlertSettings.MinGlowSpeedPercent, AlertSettings.MaxGlowSpeedPercent));
    }

    /// <summary>Play the glow once, then hold the glow round the edge (only the styles that <see cref="GlowStyles.CanPlayOnce"/>).</summary>
    public bool GlowPlayOnce { get => _glowPlayOnce; set => Set(ref _glowPlayOnce, value); }

    /// <summary>Whether the page offers <see cref="GlowPlayOnce"/>.</summary>
    [JsonIgnore]
    public bool OffersGlowPlayOnce => GlowStyles.CanPlayOnce(GlowStyle);

    /// <summary>Copies the glow settings for all skills (strength, fade, speed) into this summon.</summary>
    public void UseGlowDefaults(GlowTuning shared)
    {
        GlowIntensity = shared.Intensity;
        GlowStopFadeMilliseconds = shared.StopFadeMilliseconds;
        GlowSpeedPercent = shared.SpeedPercent;
        GlowPlayOnce = shared.PlayOnce;
        HasOwnGlow = true;
    }

    // Older files had "Until recast" / "Until used" with an "At most" limit, or "Set time" with a length. They are one
    // max duration now (GlowSeconds): read here, folded into it once the summon is loaded, never written again.
    public bool GlowTimed
    {
        set => _legacyGlowTimed = value;
    }

    public int GlowLimitSeconds
    {
        set => _legacyGlowLimitSeconds = value;
    }

    void System.Text.Json.Serialization.IJsonOnDeserialized.OnDeserialized()
    {
        if (!_legacyGlowTimed && _legacyGlowLimitSeconds is { } limit)
        {
            GlowSeconds = limit;
        }
        _legacyGlowTimed = false;
        _legacyGlowLimitSeconds = null;
    }

    public SlotPicture? Picture
    {
        get => _picture;
        set => Set(ref _picture, value);
    }

    public string GlowColor
    {
        get => _glowColor;
        set => Set(ref _glowColor, AlertColor.TryParse(value, out var color) ? color.ToHex() : AlertColor.DefaultGlow.ToHex());
    }

    /// <summary>Null: the style chosen for all skills.</summary>
    [JsonConverter(typeof(LenientOptionalGlowStyleConverter))]
    public GlowStyle? GlowStyle
    {
        get => _glowStyle;
        set
        {
            if (Set(ref _glowStyle, value))
            {
                Raise(nameof(GlowStyleChoice));
                Raise(nameof(OffersGlowPlayOnce));
            }
        }
    }

    public QuickslotSlot? Slot
    {
        get => _slot;
        set
        {
            if (Set(ref _slot, value))
            {
                Raise(nameof(SlotText));
                Raise(nameof(CanToggleGlow));
                Raise(nameof(GlowOptionsOn));
            }
        }
    }

    [JsonIgnore]
    public AlertColor Color => AlertColor.TryParse(GlowColor, out var color) ? color : AlertColor.DefaultGlow;

    /// <summary>What the style box binds to: a style name, or empty for the default.</summary>
    [JsonIgnore]
    public string? GlowStyleChoice
    {
        get => GlowStyle?.ToString() ?? "";
        set => GlowStyle = GlowStyles.TryParse(value);
    }

    [JsonIgnore]
    public string SlotText => Slot is { } slot ? $"Row {slot.Row + 1} \u2022 Slot {slot.Column + 1}" : "No slot picked";

    /// <summary>A summon the player added, which they can rename and remove.</summary>
    [JsonIgnore]
    public bool IsClassSummon => !SummonSettings.BuiltInNames.Any(b => b.Id == Id);

    /// <summary>Shown under the name; set by the module.</summary>
    [JsonIgnore]
    public string Status
    {
        get => _status;
        internal set => Set(ref _status, value, saved: false);
    }

    /// <summary>On, but its icon isn't calibrated for this size; set by the module.</summary>
    [JsonIgnore]
    public bool IsMissing
    {
        get => _isMissing;
        internal set => Set(ref _isMissing, value, saved: false);
    }

    /// <summary>The calibrated icon, if any; set by the module.</summary>
    [JsonIgnore]
    public TemplateImageData? Icon
    {
        get => _icon;
        internal set => Set(ref _icon, value, saved: false);
    }

    TemplateImageData? IIconSource.IconImage => Icon;

    internal Summon Copy()
    {
        var copy = CopyWithoutWarnings();
        foreach (var seconds in MoreWarnings)
        {
            copy.ExtraWarnings.Add(new SummonWarning { Seconds = seconds });
        }
        return copy;
    }

    /// <summary>Takes every saved value of <paramref name="from"/> except the id.</summary>
    internal void Restore(Summon from)
    {
        Name = from.Name;
        Universal = from.Universal;
        Enabled = from.Enabled;
        Picture = from.Picture;
        Slot = from.Slot;
        OnlyInBossFights = from.OnlyInBossFights;
        TakeAlerts(from);
        TakeGlow(from);
        TakeScreenEffect(from);
    }

    /// <summary>Takes the alert times of <paramref name="from"/>, and which of them show a banner and play a sound.</summary>
    internal void TakeTimes(Summon from)
    {
        WarnSeconds = from.WarnSeconds;
        BannerOff = from.BannerOff;
        SoundOff = from.SoundOff;
        if (!MoreWarnings.SequenceEqual(from.MoreWarnings))
        {
            ExtraWarnings.Clear();
            foreach (var seconds in from.MoreWarnings)
            {
                ExtraWarnings.Add(new SummonWarning { Seconds = seconds });
            }
        }
    }

    /// <summary>Warns at the same times as <paramref name="other"/>, each with the same banner and sound.</summary>
    internal bool HasTimesOf(Summon other)
    {
        static IEnumerable<(int, bool, bool)> Times(Summon s) =>
            s.MoreWarnings.Append(s.WarnSeconds).Order().Select(t => (t, s._bannerOff.Contains(t), s._soundOff.Contains(t)));
        return Times(this).SequenceEqual(Times(other));
    }

    /// <summary>Takes what the Alerts tab sets, with its on/off boxes. Only added summons have <see cref="OnlyInBossFights"/>.</summary>
    internal void TakeAlerts(Summon from)
    {
        TakeTimes(from);
        ShowBanner = from.ShowBanner;
        PlaySound = from.PlaySound;
        SoundPath = from.SoundPath;
        SoundVolume = from.SoundVolume;
        EndsWithIcon = from.EndsWithIcon;
        RepeatUntilRecast = from.RepeatUntilRecast;
        RepeatSeconds = from.RepeatSeconds;
        CountdownSeconds = from.CountdownSeconds;
        TickSound = from.TickSound;
        TickSoundPath = from.TickSoundPath;
        TickSoundVolume = from.TickSoundVolume;
        if (IsClassSummon && from.IsClassSummon)
        {
            OnlyInBossFights = from.OnlyInBossFights;
        }
    }

    /// <summary>Takes what the Glow tab sets, with its on/off box.</summary>
    internal void TakeGlow(Summon from)
    {
        Glow = from.Glow;
        GlowColor = from.GlowColor;
        GlowStyle = from.GlowStyle;
        GlowWhenReady = from.GlowWhenReady;
        GlowSeconds = from.GlowSeconds;
        GlowIntensity = from.GlowIntensity;
        GlowStopFadeMilliseconds = from.GlowStopFadeMilliseconds;
        GlowSpeedPercent = from.GlowSpeedPercent;
        GlowPlayOnce = from.GlowPlayOnce;
        HasOwnGlow = from.HasOwnGlow;
    }

    /// <summary>Takes what the Screen Effect tab sets, with its on/off box.</summary>
    internal void TakeScreenEffect(Summon from)
    {
        BorderGlow = from.BorderGlow;
        BorderColor = from.BorderColor;
        BorderPattern = from.BorderPattern;
        BorderMotion = from.BorderMotion;
        BorderFadeMilliseconds = from.BorderFadeMilliseconds;
        BorderIntensity = from.BorderIntensity;
        BorderMilliseconds = from.BorderMilliseconds;
        BorderMotionSpeed = from.BorderMotionSpeed;
        BorderCycles = from.BorderCycles;
        BorderAfter = from.BorderAfter;
        BorderRampMilliseconds = from.BorderRampMilliseconds;
        BorderBarPercent = from.BorderBarPercent;
        BorderRepeat = from.BorderRepeat;
        BorderCorners = from.BorderCorners;
        BorderSizePercent = from.BorderSizePercent;
        BorderSides = from.BorderSides;
        BorderArea = from.BorderArea;
        BorderChoppy = from.BorderChoppy;
        BorderSecond.CopyFrom(from.BorderSecond);
        BorderFadeInMilliseconds = from.BorderFadeInMilliseconds;
        BorderPatternSpeed = from.BorderPatternSpeed;
    }

    private Summon CopyWithoutWarnings() => new()
    {
        Id = Id,
        _name = Name,
        _universal = Universal,
        Enabled = Enabled,
        WarnSeconds = WarnSeconds,
        ShowBanner = ShowBanner,
        PlaySound = PlaySound,
        SoundPath = SoundPath,
        SoundVolume = SoundVolume,
        Glow = Glow,
        GlowColor = GlowColor,
        GlowStyle = GlowStyle,
        Slot = Slot,
        GlowWhenReady = GlowWhenReady,
        GlowSeconds = GlowSeconds,
        GlowIntensity = GlowIntensity,
        GlowStopFadeMilliseconds = GlowStopFadeMilliseconds,
        GlowSpeedPercent = GlowSpeedPercent,
        GlowPlayOnce = GlowPlayOnce,
        HasOwnGlow = HasOwnGlow,
        OnlyInBossFights = OnlyInBossFights,
        EndsWithIcon = EndsWithIcon,
        RepeatUntilRecast = RepeatUntilRecast,
        RepeatSeconds = RepeatSeconds,
        CountdownSeconds = CountdownSeconds,
        BorderGlow = BorderGlow,
        BorderColor = BorderColor,
        BorderPattern = BorderPattern,
        BorderMotion = BorderMotion,
        BorderFadeMilliseconds = BorderFadeMilliseconds,
        BorderIntensity = BorderIntensity,
        BorderMilliseconds = BorderMilliseconds,
        BorderMotionSpeed = BorderMotionSpeed,
        BorderCycles = BorderCycles,
        BorderAfter = BorderAfter,
        BorderRampMilliseconds = BorderRampMilliseconds,
        BorderBarPercent = BorderBarPercent,
        BorderRepeat = BorderRepeat,
        BorderCorners = BorderCorners,
        BorderSizePercent = BorderSizePercent,
        BorderSides = BorderSides,
        BorderArea = BorderArea,
        BorderChoppy = BorderChoppy,
        BorderSecond = BorderSecond.Clone(),
        BorderFadeInMilliseconds = BorderFadeInMilliseconds,
        BorderPatternSpeed = BorderPatternSpeed,
        TickSound = TickSound,
        TickSoundPath = TickSoundPath,
        TickSoundVolume = TickSoundVolume,
        BannerOff = BannerOff,
        SoundOff = SoundOff,
        Picture = Picture,
    };

    private void OnWarningsChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        foreach (var warning in e.OldItems?.OfType<SummonWarning>() ?? [])
        {
            warning.PropertyChanged -= OnWarningChanged;
        }
        foreach (var warning in e.NewItems?.OfType<SummonWarning>() ?? [])
        {
            warning.PropertyChanged += OnWarningChanged;
        }
        Raise(nameof(CanAddWarning));
        Raise(nameof(ExtraWarnings));
    }

    private void OnWarningChanged(object? sender, PropertyChangedEventArgs e) => Raise(nameof(ExtraWarnings));

    /// <summary>True for changes to shown-only values, which need no saving.</summary>
    internal static bool IsShownOnly(string? property) =>
        property is nameof(Status) or nameof(IsMissing) or nameof(Icon) or nameof(CanAddWarning)
            or nameof(CanToggleGlow) or nameof(GlowOptionsOn);

    private bool Set<T>(ref T field, T value, bool saved = true, [CallerMemberName] string? name = null)
    {
        if (EqualityComparer<T>.Default.Equals(field, value))
        {
            return false;
        }
        field = value;
        Raise(name);
        return true;
    }

    private void Raise(string? name) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}

/// <summary>
/// A named set of summons and their options, for a player who switches keybind presets in game. The chosen preset's
/// summons are <see cref="SummonSettings.Summons"/>, so its own list here stays empty until another one is chosen.
/// </summary>
public sealed class SummonPreset
{
    public string Name { get; set; } = "";

    public List<Summon> Summons { get; set; } = [];
}

/// <summary>
/// The active character's summons (the built-in rows first, then the class summons they added) and what all
/// characters share. A change to any summon raises <c>PropertyChanged(nameof(Summons))</c>.
/// </summary>
public sealed class SummonSettings : IRecentColors
{
    public const string IconPrefix = "summon-";
    public const string JanusId = IconPrefix + "janus";
    public const string ErdaShowerId = IconPrefix + "erda-shower";
    public const string RestraintRingId = IconPrefix + "ring-restraint";

    /// <summary>The rows every preset has, in order. Off until the player switches one on, so none has to be set up.</summary>
    internal static readonly (string Id, string Name)[] BuiltInNames =
    [
        (JanusId, "Janus"), (ErdaShowerId, "Erda Shower"), (RestraintRingId, "Ring of Restraint"),
    ];
    public const int MaxClassSummons = 10;
    public const int MaxRecentColors = 3;

    public const int MaxPresets = 8;
    public const int MaxPresetNameLength = 30;

    private List<string> _recentColors = [];
    private int _nextSummonNumber = 1;
    private List<SummonPreset> _presets = [new() { Name = "Preset 1" }];
    private int _activePreset;
    private bool _replacing;

    public SummonSettings()
    {
        Summons.CollectionChanged += OnSummonsChanged;
        Replace([]);
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    public ObservableCollection<Summon> Summons { get; } = [];

    /// <summary>The presets, at least one. Set only when loading.</summary>
    public List<SummonPreset> Presets
    {
        get => _presets;
        set
        {
            var cleaned = (value ?? []).Where(p => p is not null).Take(MaxPresets).ToList();
            _presets = cleaned.Count > 0 ? cleaned : [new() { Name = "Preset 1" }];
            LoadCount++;
        }
    }

    /// <summary>Goes up each time other settings are loaded in, e.g. on a character switch. Not saved.</summary>
    [JsonIgnore]
    public int LoadCount { get; private set; }

    /// <summary>True while other settings are part way through loading; undo must not look then. Not saved.</summary>
    [JsonIgnore]
    public bool IsLoading { get; private set; }

    /// <summary>Loads other settings in through <paramref name="fill"/>, then announces them once all are in place.</summary>
    internal void Load(Action fill)
    {
        IsLoading = true;
        try
        {
            fill();
        }
        finally
        {
            IsLoading = false;
        }
        Raise(nameof(Summons));
    }

    /// <summary>A separate copy of the presets and summons as they are now.</summary>
    internal (List<SummonPreset> Presets, int Active, List<Summon> Summons) Snapshot() =>
        (Copy(_presets), ActivePreset, Summons.Select(s => s.Copy()).ToList());

    /// <summary>Puts a <see cref="Snapshot"/> back. Summon numbers are not reused.</summary>
    internal void RestoreFrom((List<SummonPreset> Presets, int Active, List<Summon> Summons) then)
    {
        _presets = Copy(then.Presets);
        _activePreset = then.Active;
        SharedSummons = [.. then.Summons.Where(x => x.Universal)];
        Replace(then.Summons);
    }

    private static List<SummonPreset> Copy(List<SummonPreset> presets) =>
        presets.Select(p => new SummonPreset { Name = p.Name, Summons = p.Summons.Select(s => s.Copy()).ToList() }).ToList();

    /// <summary>Which preset <see cref="Summons"/> belongs to. Set only when loading.</summary>
    public int ActivePreset
    {
        get => Math.Clamp(_activePreset, 0, _presets.Count - 1);
        set => _activePreset = value;
    }

    /// <summary>The chosen preset's name; an empty one is ignored.</summary>
    public string PresetName
    {
        get => _presets[ActivePreset].Name;
        set
        {
            var name = (value ?? "").Trim();
            name = name[..Math.Min(name.Length, MaxPresetNameLength)];
            if (name.Length > 0 && name != PresetName)
            {
                _presets[ActivePreset].Name = name;
                Raise(nameof(Presets));
            }
        }
    }

    /// <summary>Puts the chosen preset's summons away and brings out those of the one at <paramref name="index"/>.</summary>
    public void SelectPreset(int index)
    {
        if (index < 0 || index >= _presets.Count || index == ActivePreset)
        {
            return;
        }
        _presets[ActivePreset].Summons = [.. Summons];
        Show(index, _presets[index].Summons);
    }

    /// <summary>Adds a preset that starts as a copy of the chosen one, and chooses it. False when there is no room.</summary>
    public bool AddPreset()
    {
        if (_presets.Count >= MaxPresets)
        {
            return false;
        }
        _presets[ActivePreset].Summons = [.. Summons];
        var number = 1;
        while (_presets.Any(p => p.Name == $"Preset {number}"))
        {
            number++;
        }
        _presets.Add(new SummonPreset { Name = $"Preset {number}" });
        Show(_presets.Count - 1, _presets[ActivePreset].Summons); // Replace copies them
        return true;
    }

    /// <summary>Back to the built-in rows, switched off, with no class summons; other presets keep theirs.</summary>
    public void ClearPreset() => Replace([]);

    /// <summary>Removes the chosen preset and chooses the one before it. False for the last one.</summary>
    public bool RemovePreset()
    {
        if (_presets.Count < 2)
        {
            return false;
        }
        var removed = ActivePreset;
        _presets.RemoveAt(removed);
        var next = Math.Max(0, removed - 1);
        Show(next, _presets[next].Summons);
        return true;
    }

    // Everything is in place before Replace announces the change, so what gets saved is consistent.
    private void Show(int index, List<Summon> summons)
    {
        _activePreset = index;
        var list = summons.ToList();
        _presets[index].Summons = [];
        Replace(list);
    }

    /// <summary>For the next class summon's icon id. Shared by all characters and never reused.</summary>
    public int NextSummonNumber
    {
        get => _nextSummonNumber;
        set => _nextSummonNumber = Math.Max(1, value);
    }

    public List<string> RecentColors
    {
        get => _recentColors;
        set
        {
            var cleaned = (value ?? [])
                .Select(c => AlertColor.TryParse(c, out var parsed) ? parsed.ToHex() : null)
                .OfType<string>()
                .Distinct()
                .Take(MaxRecentColors)
                .ToList();
            if (!cleaned.SequenceEqual(_recentColors))
            {
                _recentColors = cleaned;
                Raise(nameof(RecentColors));
            }
        }
    }

    public int ClassSummons => Summons.Count(s => s.IsClassSummon);

    public void RememberColor(string color)
    {
        if (AlertColor.TryParse(color, out var parsed))
        {
            RecentColors = [parsed.ToHex(), .. _recentColors];
        }
    }

    public Summon? Find(string id) => Summons.FirstOrDefault(s => s.Id == id);

    /// <summary>Adds a class summon, or null when there is no room.</summary>
    public Summon? AddClassSummon(string? name = null)
    {
        if (ClassSummons >= MaxClassSummons)
        {
            return null;
        }
        var number = NextSummonNumber++;
        var summon = new Summon { Id = $"{IconPrefix}{number}", Name = name ?? $"Summon {number}", Enabled = true };
        Summons.Add(summon);
        return summon;
    }

    /// <summary>The built-in rows stay.</summary>
    public bool RemoveSummon(Summon summon)
    {
        if (summon is not { IsClassSummon: true } || !Summons.Contains(summon))
        {
            return false;
        }
        _shared.RemoveAll(s => s.Id == summon.Id); // deleted for every character
        return Summons.Remove(summon);
    }

    private readonly List<Summon> _shared = [];

    /// <summary>The summons every character has. Kept beside what all characters share; set only when loading, before the presets.</summary>
    [JsonIgnore]
    public List<Summon> SharedSummons
    {
        get => [.. _shared.Select(s => s.Copy())];
        set
        {
            _shared.Clear();
            _shared.AddRange((value ?? []).Where(s => s is { Id: not null, IsClassSummon: true }).Select(s => s.Copy()));
        }
    }

    // What a character's saved list shows: the universal ones as they are for everyone, with this character's slot. One that
    // says it is universal and no longer is was deleted or taken off elsewhere.
    private List<Summon> WithShared(List<Summon> list) =>
    [
        .. list.Where(s => !s.IsClassSummon),
        .. list.Where(s => s.IsClassSummon && (!s.Universal || _shared.Exists(u => u.Id == s.Id))).Select(own =>
        {
            if (_shared.Find(u => u.Id == own.Id) is not { } shared)
            {
                return own;
            }
            var merged = shared.Copy();
            merged.Slot = own.Slot;
            return merged;
        }),
        .. _shared.Where(u => !list.Exists(s => s.Id == u.Id)).Select(u => u.Copy()),
    ];

    private void Share(Summon summon)
    {
        if (!summon.IsClassSummon)
        {
            return;
        }
        var at = _shared.FindIndex(s => s.Id == summon.Id);
        if (!summon.Universal)
        {
            if (at >= 0)
            {
                _shared.RemoveAt(at);
            }
        }
        else if (at >= 0)
        {
            _shared[at] = summon.Copy();
        }
        else
        {
            _shared.Add(summon.Copy());
        }
    }

    /// <summary>Puts <paramref name="saved"/> in place, with the built-in rows first whether saved or not.</summary>
    public void Replace(IEnumerable<Summon> saved)
    {
        var list = saved.Where(s => s is { Id: not null } && s.Id.StartsWith(IconPrefix, StringComparison.Ordinal))
            .DistinctBy(s => s.Id)
            .ToList();
        list = WithShared(list);
        _replacing = true;
        try
        {
            foreach (var summon in Summons)
            {
                summon.PropertyChanged -= OnSummonChanged;
            }
            Summons.Clear();
            foreach (var (id, name) in BuiltInNames)
            {
                Summons.Add(BuiltIn(list, id, name));
            }
            foreach (var summon in list.Where(s => s.IsClassSummon).Take(MaxClassSummons))
            {
                Summons.Add(summon.Copy());
                if (int.TryParse(summon.Id.AsSpan(IconPrefix.Length), out var number) && number >= NextSummonNumber)
                {
                    NextSummonNumber = number + 1;
                }
            }
        }
        finally
        {
            _replacing = false;
        }
        Raise(nameof(Summons));
    }

    private static Summon BuiltIn(List<Summon> saved, string id, string name)
    {
        var summon = saved.FirstOrDefault(s => s.Id == id)?.Copy() ?? new Summon { Id = id };
        summon.Name = name;
        return summon;
    }

    private void OnSummonsChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        foreach (var summon in e.OldItems?.OfType<Summon>() ?? [])
        {
            summon.PropertyChanged -= OnSummonChanged;
        }
        foreach (var summon in e.NewItems?.OfType<Summon>() ?? [])
        {
            summon.PropertyChanged -= OnSummonChanged;
            summon.PropertyChanged += OnSummonChanged;
        }
        if (!_replacing)
        {
            Raise(nameof(Summons));
        }
    }

    private void OnSummonChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (!_replacing && sender is Summon changed)
        {
            Share(changed);
        }
        if (!_replacing && !Summon.IsShownOnly(e.PropertyName))
        {
            Raise(nameof(Summons));
        }
    }

    private void Raise(string name) => ChangesTogether.Then(this, name, () => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name)));
}

/// <summary>What all characters share (the module's own settings section).</summary>
public sealed class SummonSharedSettings
{
    public int NextSummonNumber { get; set; } = 1;

    public List<string> RecentColors { get; set; } = [];

    public List<Summon> Universal { get; set; } = [];
}

/// <summary>One character's summons: the chosen preset's, and the other presets.</summary>
public sealed class SummonCharacterSettings
{
    public List<Summon> Summons { get; set; } = [];

    public List<SummonPreset> Presets { get; set; } = [];

    public int ActivePreset { get; set; }
}
