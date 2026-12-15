using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Text.Json.Serialization;
using MapleOverlay.Core;
using MapleOverlay.Core.Alerts;

namespace MapleOverlay.Features.SkillNotifier;

/// <summary>A choice in the per-skill glow style box.</summary>
public sealed record GlowStyleOption(string Value, string Label);

/// <summary>
/// One quickslot skill the player watches, and how to alert when it comes off cooldown. It is found by its
/// <see cref="Slot"/> on the quickslot bar (skills added before slots existed have a cell boxed in the calibration
/// instead, under their <see cref="Id"/>); the quickslot detector publishes <c>SkillReady</c> with the id.
/// </summary>
public sealed class WatchedSkill : ISoundChoice, IGlowColorChoice, IGlowPreviewChoice
{
    public const string DefaultName = "Skill";

    public const double DefaultBorderIntensity = 0.7;
    public const int DefaultBorderMilliseconds = 1000;
    public const int MinBorderMilliseconds = 200;
    public const int MaxBorderMilliseconds = 10000;

    /// <summary>The screen glow's length is set in steps of this, a tenth of a second.</summary>
    public const int BorderStepMilliseconds = 100;

    private string _id = "";
    private string _name = DefaultName;
    private bool _enabled = true;
    private bool _showBanner = true;
    private bool _playSound = true;
    private string? _soundPath;
    private double _soundVolume = SoundDefaults.Volume;
    private bool _glow = true;
    private string _glowColor = AlertColor.DefaultGlow.ToHex();
    private bool _hasOwnGlow;
    private int _glowMilliseconds = AlertSettings.DefaultFlashMilliseconds;
    private double _glowIntensity = new AlertSettings().FlashIntensity;
    private int _glowStopFadeMilliseconds = AlertSettings.DefaultGlowStopFadeMilliseconds;
    private int _glowUntilUsedSeconds = SkillNotifierSettings.DefaultGlowUntilUsedLimitSeconds;
    private bool _isCalibrated;
    private GlowStyle? _glowStyle;
    private bool _glowUntilUsed;
    private bool _glowOnSkipOnly;
    private bool _borderGlow;
    private bool _borderOnSkipOnly = true;
    private string _borderColor = AlertColor.DefaultGlow.ToHex();
    private double _borderIntensity = DefaultBorderIntensity;
    private int _borderMilliseconds = DefaultBorderMilliseconds;
    private BorderColorChoice? _borderColorChoice;
    private ScreenGlowPattern _borderPattern;
    private ScreenGlowMotion _borderMotion;
    private bool _borderFade = true;
    private bool _borderUntilUsed;
    private bool _borderInBurst;
    private bool _borderInMiniBurst;
    private QuickslotSlot? _slot;
    private SkillIcon? _icon;
    private string _status = "";

    public event PropertyChangedEventHandler? PropertyChanged;

    /// <summary>Stable id, e.g. <c>skill-notifier-1</c>. Set once when the skill is added; never shown.</summary>
    public string Id
    {
        get => _id;
        set => Set(ref _id, value?.Trim() ?? "");
    }

    /// <summary>The player's name for the skill, shown in the settings list and the calibration wizard (the banner shows the skill's icon).</summary>
    public string Name
    {
        get => _name;
        set => Set(ref _name, string.IsNullOrWhiteSpace(value) ? DefaultName : value.Trim());
    }

    /// <summary>Show the banner (with the skill's name) when the skill is ready.</summary>
    /// <summary>Off keeps the skill and its settings, but it isn't watched and nothing alerts.</summary>
    public bool Enabled
    {
        get => _enabled;
        set => Set(ref _enabled, value);
    }

    public bool ShowBanner
    {
        get => _showBanner;
        set => Set(ref _showBanner, value);
    }

    /// <summary>Play this skill's sound when it is ready.</summary>
    public bool PlaySound
    {
        get => _playSound;
        set => Set(ref _playSound, value);
    }

    /// <summary>A .wav or .mp3 for this skill; null plays the built-in sound.</summary>
    public string? SoundPath
    {
        get => _soundPath;
        set => Set(ref _soundPath, string.IsNullOrWhiteSpace(value) ? null : value.Trim());
    }

    /// <summary>This skill's volume, 0 to 1.</summary>
    public double SoundVolume
    {
        get => _soundVolume;
        set => Set(ref _soundVolume, SoundDefaults.Clamp(value));
    }

    /// <summary>Glow around the skill's quickslot cell when it is ready.</summary>
    public bool Glow
    {
        get => _glow;
        set => Set(ref _glow, value);
    }

    /// <summary>
    /// The glow colour as <c>#RRGGBB</c>. Setting text that isn't a colour keeps the old colour (and tells bindings,
    /// so a text box snaps back); valid text is stored in upper-case <c>#RRGGBB</c> form.
    /// </summary>
    public string GlowColor
    {
        get => _glowColor;
        set
        {
            if (AlertColor.TryParse(value, out var color))
            {
                Set(ref _glowColor, color.ToHex());
            }
            else
            {
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(GlowColor)));
            }
        }
    }

    /// <summary>
    /// This skill's glow style; null only until it is copied from the settings for all skills. Unknown values in
    /// the file load as null.
    /// </summary>
    [JsonConverter(typeof(LenientOptionalGlowStyleConverter))]
    public GlowStyle? GlowStyle
    {
        get => _glowStyle;
        set
        {
            if (_glowStyle != value)
            {
                _glowStyle = value is { } s && !Enum.IsDefined(s) ? null : value;
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(GlowStyle)));
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(GlowStyleChoice)));
            }
        }
    }

    /// <summary>
    /// Whether the skill has its own glow style, length, strength, fade and "until used" limit yet. They are copied
    /// from the settings for all skills when the skill is added (or first loaded from an older file), and are the
    /// skill's own from then on.
    /// </summary>
    public bool HasOwnGlow
    {
        get => _hasOwnGlow;
        set => Set(ref _hasOwnGlow, value);
    }

    /// <summary>Own glow length, used while <see cref="HasOwnGlow"/> is on.</summary>
    public int GlowMilliseconds
    {
        get => _glowMilliseconds;
        set => Set(ref _glowMilliseconds, Math.Clamp(value, AlertSettings.MinFlashMilliseconds, AlertSettings.MaxFlashMilliseconds));
    }

    /// <summary>Own glow strength, 0.1-1.</summary>
    public double GlowIntensity
    {
        get => _glowIntensity;
        set => Set(ref _glowIntensity, double.IsFinite(value) ? Math.Clamp(value, 0.1, 1) : _glowIntensity);
    }

    /// <summary>Own fade when the glow is stopped early.</summary>
    public int GlowStopFadeMilliseconds
    {
        get => _glowStopFadeMilliseconds;
        set => Set(ref _glowStopFadeMilliseconds, Math.Clamp(value, 0, AlertSettings.MaxGlowStopFadeMilliseconds));
    }

    /// <summary>Own "glow until used" limit.</summary>
    public int GlowUntilUsedSeconds
    {
        get => _glowUntilUsedSeconds;
        set => Set(ref _glowUntilUsedSeconds, Math.Clamp(
            value, SkillNotifierSettings.MinGlowUntilUsedLimitSeconds, SkillNotifierSettings.MaxGlowUntilUsedLimitSeconds));
    }

    /// <summary>Flash the edges of the whole game screen, with or without the cell <see cref="Glow"/>.</summary>
    public bool BorderGlow
    {
        get => _borderGlow;
        set => Set(ref _borderGlow, value);
    }

    /// <summary>True (default): the screen border shows only on a cooldown skip. False: every time the skill is ready.</summary>
    public bool BorderOnSkipOnly
    {
        get => _borderOnSkipOnly;
        set => Set(ref _borderOnSkipOnly, value);
    }

    /// <summary>The screen border's colour as <c>#RRGGBB</c>; text that isn't a colour keeps the old one.</summary>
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

    public double BorderIntensity
    {
        get => _borderIntensity;
        set => Set(ref _borderIntensity, double.IsFinite(value) ? Math.Clamp(value, 0.1, 1) : _borderIntensity);
    }

    public int BorderMilliseconds
    {
        get => _borderMilliseconds;
        set => Set(ref _borderMilliseconds, Math.Clamp(value, MinBorderMilliseconds, MaxBorderMilliseconds));
    }

    /// <summary>Where the screen glow's colour sits.</summary>
    [JsonConverter(typeof(LenientEnumConverter<ScreenGlowPattern>))]
    public ScreenGlowPattern BorderPattern
    {
        get => _borderPattern;
        set => Set(ref _borderPattern, Enum.IsDefined(value) ? value : ScreenGlowPattern.Edges);
    }

    /// <summary>How the screen glow's strength moves: fading out once, pulsing or beating.</summary>
    [JsonConverter(typeof(LenientEnumConverter<ScreenGlowMotion>))]
    public ScreenGlowMotion BorderMotion
    {
        get => _borderMotion;
        set => Set(ref _borderMotion, Enum.IsDefined(value) ? value : ScreenGlowMotion.Steady);
    }

    /// <summary>
    /// The screen glow stays until the skill is used, at most <see cref="SkillNotifierSettings.GlowUntilUsedLimitSeconds"/>
    /// (instead of lasting <see cref="BorderMilliseconds"/>).
    /// </summary>
    public bool BorderUntilUsed
    {
        get => _borderUntilUsed;
        set => Set(ref _borderUntilUsed, value);
    }

    /// <summary>The screen glow fades away at the end; off, it is gone at once.</summary>
    public bool BorderFade
    {
        get => _borderFade;
        set => Set(ref _borderFade, value);
    }

    /// <summary>Limit the screen border to the burst. With neither this nor mini burst, it shows any time.</summary>
    public bool BorderInBurst
    {
        get => _borderInBurst;
        set => Set(ref _borderInBurst, value);
    }

    /// <summary>Limit the screen border to the mini burst (with <see cref="BorderInBurst"/>: either of the two).</summary>
    public bool BorderInMiniBurst
    {
        get => _borderInMiniBurst;
        set => Set(ref _borderInMiniBurst, value);
    }

    /// <summary><see cref="BorderColor"/> as the colour controls take it.</summary>
    [JsonIgnore]
    public IGlowColorChoice BorderColorOptions => _borderColorChoice ??= new BorderColorChoice(this);

    private sealed class BorderColorChoice : IGlowColorChoice
    {
        private readonly WatchedSkill _skill;

        public BorderColorChoice(WatchedSkill skill)
        {
            _skill = skill;
            skill.PropertyChanged += (_, e) =>
            {
                if (e.PropertyName == nameof(BorderColor))
                {
                    PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(IGlowColorChoice.GlowColor)));
                }
            };
        }

        public event PropertyChangedEventHandler? PropertyChanged;

        public string GlowColor
        {
            get => _skill.BorderColor;
            set => _skill.BorderColor = value;
        }
    }

    /// <summary>A separate copy with the same saved values.</summary>
    internal WatchedSkill Clone()
    {
        var copy = new WatchedSkill { Id = Id };
        copy.Restore(this);
        return copy;
    }

    /// <summary>Takes every saved value of <paramref name="from"/> except the id.</summary>
    internal void Restore(WatchedSkill from)
    {
        Name = from.Name;
        Enabled = from.Enabled;
        ShowBanner = from.ShowBanner;
        PlaySound = from.PlaySound;
        SoundPath = from.SoundPath;
        SoundVolume = from.SoundVolume;
        Glow = from.Glow;
        GlowColor = from.GlowColor;
        GlowStyle = from.GlowStyle;
        HasOwnGlow = from.HasOwnGlow;
        GlowMilliseconds = from.GlowMilliseconds;
        GlowIntensity = from.GlowIntensity;
        GlowStopFadeMilliseconds = from.GlowStopFadeMilliseconds;
        GlowUntilUsedSeconds = from.GlowUntilUsedSeconds;
        GlowUntilUsed = from.GlowUntilUsed;
        GlowOnSkipOnly = from.GlowOnSkipOnly;
        BorderGlow = from.BorderGlow;
        BorderOnSkipOnly = from.BorderOnSkipOnly;
        BorderColor = from.BorderColor;
        BorderIntensity = from.BorderIntensity;
        BorderMilliseconds = from.BorderMilliseconds;
        BorderPattern = from.BorderPattern;
        BorderMotion = from.BorderMotion;
        BorderFade = from.BorderFade;
        BorderUntilUsed = from.BorderUntilUsed;
        BorderInBurst = from.BorderInBurst;
        BorderInMiniBurst = from.BorderInMiniBurst;
        Slot = from.Slot;
        Icon = from.Icon;
    }

    /// <summary>Copies the glow settings for all skills into this skill.</summary>
    public void UseGlowDefaults(GlowTuning shared, GlowStyle style, int sharedLimitSeconds)
    {
        GlowStyle = style;
        GlowMilliseconds = shared.Milliseconds;
        GlowIntensity = shared.Intensity;
        GlowStopFadeMilliseconds = shared.StopFadeMilliseconds;
        GlowUntilUsedSeconds = sharedLimitSeconds;
        HasOwnGlow = true;
    }

    /// <summary>
    /// False (default): the glow lasts the glow length set for all skills. True: it stays until the skill is used
    /// (the quickslot detector's <c>SkillUsed</c>), then fades out; it also ends when detection pauses, the skill's
    /// calibration changes, and at the latest after <see cref="SkillNotifierSettings.GlowUntilUsedLimitSeconds"/>.
    /// </summary>
    public bool GlowUntilUsed
    {
        get => _glowUntilUsed;
        set => Set(ref _glowUntilUsed, value);
    }

    /// <summary>
    /// True: the glow shows only when the skill skips its cooldown (it flashes ready without having gone dark), not
    /// when it comes off cooldown. The banner and sound play either way. Default false.
    /// </summary>
    public bool GlowOnSkipOnly
    {
        get => _glowOnSkipOnly;
        set => Set(ref _glowOnSkipOnly, value);
    }

    /// <summary>The skill's quickslot slot, or null while none is picked.</summary>
    public QuickslotSlot? Slot
    {
        get => _slot;
        set => Set(ref _slot, value);
    }

    /// <summary>The skill's icon, captured from its slot.</summary>
    public SkillIcon? Icon
    {
        get => _icon;
        set => Set(ref _icon, value);
    }

    /// <summary>One of the two fixed burst entries: alerts when its button's cooldown ends, with no white flash.</summary>
    [JsonIgnore]
    public bool IsReadyCheck => SkillNotifierSettings.IsReadyCheckId(Id);

    /// <summary>One line saying whether the skill can be watched. Set by the module; not saved.</summary>
    [JsonIgnore]
    public string Status
    {
        get => _status;
        set => Set(ref _status, value);
    }

    /// <summary>The style choices the settings page offers.</summary>
    public static IReadOnlyList<GlowStyleOption> GlowStyleOptions { get; } =
        [.. GlowStyles.All.Select(s => new GlowStyleOption(s.Style.ToString(), s.Label))];

    /// <summary>The value the settings page's style box binds to: a style name.</summary>
    [JsonIgnore]
    public string? GlowStyleChoice
    {
        get => GlowStyle?.ToString();
        set => GlowStyle = GlowStyles.TryParse(value);
    }

    /// <summary>The glow colour as a value (the default glow colour if the stored text is unusable).</summary>
    [JsonIgnore]
    public AlertColor Color => AlertColor.ParseOr(_glowColor, AlertColor.DefaultGlow);

    /// <summary>True when the skill's cell is known at the game's current size. Set by the module; not saved.</summary>
    [JsonIgnore]
    public bool IsCalibrated
    {
        get => _isCalibrated;
        set => Set(ref _isCalibrated, value);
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

/// <summary>
/// A named set of watched skills, for a player who switches keybind presets in game. The chosen preset's skills are
/// <see cref="SkillNotifierSettings.Skills"/>, so its own list here stays empty until another one is chosen.
/// </summary>
public sealed class SkillPreset
{
    public string Name { get; set; } = "";

    public List<WatchedSkill> Skills { get; set; } = [];
}

/// <summary>
/// The skill notifier's settings: the watched quickslot skills, saved in the module's <c>skill-notifier</c> section.
/// <see cref="PropertyChanged"/> fires for <see cref="Skills"/> whenever a skill is added, removed or a saved
/// property of one changes, so the module can save.
/// </summary>
public sealed class SkillNotifierSettings : IGlowDefaultsChoice
{
    /// <summary>Prefix of every watched skill's id (also its calibration icon id).</summary>
    public const string IdPrefix = "skill-notifier-";

    /// <summary>At most this many watched skills (a quickslot bar has a few dozen cells; more would just be clutter).</summary>
    public const int MaxSkills = 24;

    /// <summary>Id of the fixed "Burst" entry, which alerts when the burst button's cooldown ends.</summary>
    public const string BurstReadyId = IdPrefix + "burst";

    /// <summary>Id of the fixed "Mini burst" entry.</summary>
    public const string MiniBurstReadyId = IdPrefix + "mini-burst";

    public static bool IsReadyCheckId(string id) => id is BurstReadyId or MiniBurstReadyId;

    /// <summary>A fixed entry as it starts: off, with its alerts at the defaults for a ready alert (no "skips only").</summary>
    public static WatchedSkill NewReadyCheck(string id, string name) => new()
    {
        Id = id,
        Name = name,
        Enabled = false,
        GlowOnSkipOnly = false,
        BorderOnSkipOnly = false,
    };

    /// <summary>Default safety limit of a "glow until used" glow, in seconds.</summary>
    public const int DefaultGlowUntilUsedLimitSeconds = 60;

    /// <summary>Range of the safety limit, in seconds.</summary>
    public const int MinGlowUntilUsedLimitSeconds = 5;

    /// <inheritdoc cref="MinGlowUntilUsedLimitSeconds"/>
    public const int MaxGlowUntilUsedLimitSeconds = 180;

    /// <summary>At most this many presets.</summary>
    public const int MaxPresets = 8;

    public const int MaxPresetNameLength = 30;

    private readonly ObservableCollection<WatchedSkill> _skills = [];
    private List<SkillPreset> _presets = [new() { Name = "Preset 1" }];
    private int _activePreset;
    private int _nextSkillNumber = 1;
    private int _glowUntilUsedLimitSeconds = DefaultGlowUntilUsedLimitSeconds;
    private bool _replacing;
    private List<string> _recentColors = [];
    private string _defaultColor = AlertColor.DefaultGlow.ToHex();
    private bool _defaultOnSkipOnly;
    private bool _defaultUntilUsed;
    private string _screenGlowColor = AlertColor.DefaultGlow.ToHex();
    private bool _screenGlowOnSkipOnly = true;
    private double _screenGlowIntensity = WatchedSkill.DefaultBorderIntensity;
    private int _screenGlowMilliseconds = WatchedSkill.DefaultBorderMilliseconds;
    private ScreenGlowColorChoice? _screenGlowColorChoice;
    private ScreenGlowPattern _screenGlowPattern;
    private ScreenGlowMotion _screenGlowMotion;
    private bool _screenGlowFade = true;
    private bool _screenGlowUntilUsed;

    /// <summary>How many colours picked on the wheel are offered again.</summary>
    public const int MaxRecentColors = 3;

    /// <summary>The glow colour a new skill starts with.</summary>
    public string GlowColor
    {
        get => _defaultColor;
        set => SetDefault(ref _defaultColor, AlertColor.ParseOr(value, AlertColor.DefaultGlow).ToHex(), nameof(GlowColor));
    }

    /// <summary>A new skill's <see cref="WatchedSkill.GlowOnSkipOnly"/>.</summary>
    public bool GlowOnSkipOnly
    {
        get => _defaultOnSkipOnly;
        set => SetDefault(ref _defaultOnSkipOnly, value, nameof(GlowOnSkipOnly));
    }

    /// <summary>A new skill's <see cref="WatchedSkill.GlowUntilUsed"/>.</summary>
    public bool GlowUntilUsed
    {
        get => _defaultUntilUsed;
        set => SetDefault(ref _defaultUntilUsed, value, nameof(GlowUntilUsed));
    }

    /// <summary>The screen glow colour a new skill starts with.</summary>
    public string ScreenGlowColor
    {
        get => _screenGlowColor;
        set => SetDefault(ref _screenGlowColor, AlertColor.ParseOr(value, AlertColor.DefaultGlow).ToHex(), nameof(ScreenGlowColor));
    }

    /// <summary>A new skill's <see cref="WatchedSkill.BorderOnSkipOnly"/>.</summary>
    public bool ScreenGlowOnSkipOnly
    {
        get => _screenGlowOnSkipOnly;
        set => SetDefault(ref _screenGlowOnSkipOnly, value, nameof(ScreenGlowOnSkipOnly));
    }

    /// <summary>A new skill's <see cref="WatchedSkill.BorderIntensity"/>.</summary>
    public double ScreenGlowIntensity
    {
        get => _screenGlowIntensity;
        set => SetDefault(ref _screenGlowIntensity, double.IsFinite(value) ? Math.Clamp(value, 0.1, 1) : _screenGlowIntensity, nameof(ScreenGlowIntensity));
    }

    /// <summary>A new skill's <see cref="WatchedSkill.BorderMilliseconds"/>.</summary>
    public int ScreenGlowMilliseconds
    {
        get => _screenGlowMilliseconds;
        set => SetDefault(ref _screenGlowMilliseconds, Math.Clamp(value, WatchedSkill.MinBorderMilliseconds, WatchedSkill.MaxBorderMilliseconds), nameof(ScreenGlowMilliseconds));
    }

    /// <summary>A new skill's <see cref="WatchedSkill.BorderPattern"/>.</summary>
    [JsonConverter(typeof(LenientEnumConverter<ScreenGlowPattern>))]
    public ScreenGlowPattern ScreenGlowPattern
    {
        get => _screenGlowPattern;
        set => SetDefault(ref _screenGlowPattern, Enum.IsDefined(value) ? value : ScreenGlowPattern.Edges, nameof(ScreenGlowPattern));
    }

    /// <summary>A new skill's <see cref="WatchedSkill.BorderMotion"/>.</summary>
    [JsonConverter(typeof(LenientEnumConverter<ScreenGlowMotion>))]
    public ScreenGlowMotion ScreenGlowMotion
    {
        get => _screenGlowMotion;
        set => SetDefault(ref _screenGlowMotion, Enum.IsDefined(value) ? value : ScreenGlowMotion.Steady, nameof(ScreenGlowMotion));
    }

    /// <summary>A new skill's <see cref="WatchedSkill.BorderUntilUsed"/>.</summary>
    public bool ScreenGlowUntilUsed
    {
        get => _screenGlowUntilUsed;
        set => SetDefault(ref _screenGlowUntilUsed, value, nameof(ScreenGlowUntilUsed));
    }

    /// <summary>A new skill's <see cref="WatchedSkill.BorderFade"/>.</summary>
    public bool ScreenGlowFade
    {
        get => _screenGlowFade;
        set => SetDefault(ref _screenGlowFade, value, nameof(ScreenGlowFade));
    }

    /// <summary><see cref="ScreenGlowColor"/> as the colour controls take it.</summary>
    [JsonIgnore]
    public IGlowColorChoice ScreenGlowColorOptions => _screenGlowColorChoice ??= new ScreenGlowColorChoice(this);

    private sealed class ScreenGlowColorChoice : IGlowColorChoice
    {
        private readonly SkillNotifierSettings _settings;

        public ScreenGlowColorChoice(SkillNotifierSettings settings)
        {
            _settings = settings;
            settings.PropertyChanged += (_, e) =>
            {
                if (e.PropertyName == nameof(ScreenGlowColor))
                {
                    PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(IGlowColorChoice.GlowColor)));
                }
            };
        }

        public event PropertyChangedEventHandler? PropertyChanged;

        public string GlowColor
        {
            get => _settings.ScreenGlowColor;
            set => _settings.ScreenGlowColor = value;
        }
    }

    private void SetDefault<T>(ref T field, T value, string property)
    {
        if (!EqualityComparer<T>.Default.Equals(field, value))
        {
            field = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(property));
        }
    }

    /// <summary>The colours last picked on the colour wheel, newest first; shared by every skill and character.</summary>
    public List<string> RecentColors
    {
        get => _recentColors;
        set
        {
            var cleaned = Recent(value ?? []);
            if (!cleaned.SequenceEqual(_recentColors))
            {
                _recentColors = cleaned;
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(RecentColors)));
            }
        }
    }

    /// <summary>Puts a colour picked on the wheel first among the recent ones.</summary>
    public void RememberColor(string color)
    {
        if (AlertColor.TryParse(color, out var parsed))
        {
            RecentColors = [parsed.ToHex(), .. _recentColors];
        }
    }

    private static List<string> Recent(IEnumerable<string> colors) => colors
        .Select(c => AlertColor.TryParse(c, out var parsed) ? parsed.ToHex() : null)
        .OfType<string>()
        .Distinct()
        .Take(MaxRecentColors)
        .ToList();

    public SkillNotifierSettings()
    {
        _skills.CollectionChanged += OnSkillsChanged;
        BurstReady.PropertyChanged += (_, e) => RaiseReadyCheckChanged(e, nameof(BurstReady));
        MiniBurstReady.PropertyChanged += (_, e) => RaiseReadyCheckChanged(e, nameof(MiniBurstReady));
        Burst.PropertyChanged += (_, _) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Burst)));
        MiniBurst.PropertyChanged += (_, _) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(MiniBurst)));
    }

    /// <summary>Largest gap, in seconds, the mini burst's alert can be set to ignore.</summary>
    public const int MaxMiniBurstGapSeconds = 20;

    public const int DefaultMiniBurstGapSeconds = 10;

    private int _miniBurstGapSeconds = DefaultMiniBurstGapSeconds;

    /// <summary>
    /// The mini burst often comes off cooldown a little before the burst. When the burst's cooldown number then shows
    /// this many seconds or fewer, the mini's alert is ignored and only the burst alerts. 0 never ignores it.
    /// </summary>
    public int MiniBurstGapSeconds
    {
        get => _miniBurstGapSeconds;
        set => SetDefault(ref _miniBurstGapSeconds, Math.Clamp(value, 0, MaxMiniBurstGapSeconds), nameof(MiniBurstGapSeconds));
    }

    private readonly WatchedSkill _burstReady = NewReadyCheck(BurstReadyId, "Burst");
    private readonly WatchedSkill _miniBurstReady = NewReadyCheck(MiniBurstReadyId, "Mini burst");

    /// <summary>
    /// The fixed "Burst" entry: alerts when the burst button's cooldown ends. Not one of <see cref="Skills"/> (it is always
    /// there, can't be removed or renamed, and is the same in every preset). The instance stays the same; setting it takes
    /// the other's values.
    /// </summary>
    public WatchedSkill BurstReady
    {
        get => _burstReady;
        set => Take(_burstReady, value);
    }

    /// <summary>The fixed "Mini burst" entry, as <see cref="BurstReady"/>.</summary>
    public WatchedSkill MiniBurstReady
    {
        get => _miniBurstReady;
        set => Take(_miniBurstReady, value);
    }

    /// <summary>The two fixed entries, burst first.</summary>
    [JsonIgnore]
    public IReadOnlyList<WatchedSkill> ReadyChecks => [_burstReady, _miniBurstReady];

    private static void Take(WatchedSkill mine, WatchedSkill? other)
    {
        if (other is not null && !ReferenceEquals(other, mine))
        {
            mine.Restore(other);
        }
    }

    private void RaiseReadyCheckChanged(PropertyChangedEventArgs e, string name)
    {
        if (e.PropertyName is not (nameof(WatchedSkill.IsCalibrated) or nameof(WatchedSkill.Status)))
        {
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
        }
    }

    private readonly BurstSettings _burst = new();
    private readonly BurstSettings _miniBurst = new() { Seconds = BurstSettings.DefaultMiniSeconds };

    /// <summary>The character's burst. The instance stays the same; setting it takes the other's values.</summary>
    public BurstSettings Burst
    {
        get => _burst;
        set => _burst.CopyFrom(value);
    }

    /// <summary>The character's mini burst, as <see cref="Burst"/>.</summary>
    public BurstSettings MiniBurst
    {
        get => _miniBurst;
        set => _miniBurst.CopyFrom(value);
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    /// <summary>
    /// The watched skills, in the order the player added them. The instance stays the same (the settings view
    /// binds to it); setting the property replaces its content, dropping entries without a usable id and
    /// repeated ids.
    /// </summary>
    public ObservableCollection<WatchedSkill> Skills
    {
        get => _skills;
        set => Replace(value ?? []);
    }

    /// <summary>
    /// The presets, at least one (files from before presets load as one). Set only when loading; use
    /// <see cref="SelectPreset"/>, <see cref="AddPreset"/> and <see cref="RemovePreset"/> to change them.
    /// </summary>
    public List<SkillPreset> Presets
    {
        get => _presets;
        set
        {
            var cleaned = (value ?? []).Where(p => p is not null).Take(MaxPresets).ToList();
            _presets = cleaned.Count > 0 ? cleaned : [new() { Name = "Preset 1" }];
        }
    }

    /// <summary>Which preset <see cref="Skills"/> belongs to. Set only when loading.</summary>
    public int ActivePreset
    {
        get => Math.Clamp(_activePreset, 0, _presets.Count - 1);
        set => _activePreset = value;
    }

    /// <summary>The chosen preset's name; an empty one is ignored.</summary>
    [JsonIgnore]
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
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Presets)));
            }
        }
    }

    /// <summary>Puts the chosen preset's skills away and brings out those of the one at <paramref name="index"/>.</summary>
    public void SelectPreset(int index)
    {
        if (index < 0 || index >= _presets.Count || index == ActivePreset)
        {
            return;
        }
        _presets[ActivePreset].Skills = [.. _skills];
        Show(index, _presets[index].Skills);
    }

    /// <summary>
    /// Adds a preset that starts as a copy of the chosen one, and chooses it: usually only the slots differ.
    /// False when there is no room.
    /// </summary>
    public bool AddPreset()
    {
        if (_presets.Count >= MaxPresets)
        {
            return false;
        }
        var copies = _skills.Select(Copy).ToList();
        _presets[ActivePreset].Skills = [.. _skills];
        var number = 1;
        while (_presets.Any(p => p.Name == $"Preset {number}"))
        {
            number++;
        }
        _presets.Add(new SkillPreset { Name = $"Preset {number}" });
        Show(_presets.Count - 1, copies);
        return true;
    }

    /// <summary>Takes every skill out of the chosen preset; the preset itself and the others stay.</summary>
    public void ClearPreset() => Replace([]);

    /// <summary>Removes the chosen preset and its skills, and chooses the one before it. False for the last one.</summary>
    public bool RemovePreset()
    {
        if (_presets.Count < 2)
        {
            return false;
        }
        var removed = ActivePreset;
        _presets.RemoveAt(removed);
        var next = Math.Max(0, removed - 1);
        Show(next, _presets[next].Skills);
        return true;
    }

    // Everything is in place before Replace announces the change, so what gets saved is consistent.
    private void Show(int index, List<WatchedSkill> skills)
    {
        _activePreset = index;
        _presets[index].Skills = [];
        Replace(skills);
    }

    /// <summary>The number the next added skill's id gets; never reused, so a removed skill's calibration can't be mistaken for a new one.</summary>
    public int NextSkillNumber
    {
        get => _nextSkillNumber;
        set
        {
            var next = Math.Max(1, value);
            if (next != _nextSkillNumber)
            {
                _nextSkillNumber = next;
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(NextSkillNumber)));
            }
        }
    }

    /// <summary>
    /// Safety limit for skills set to glow until used: such a glow fades out after this many seconds even if the
    /// skill's use was never seen. 5-180 (clamped), default 60; files without it load the default.
    /// </summary>
    public int GlowUntilUsedLimitSeconds
    {
        get => _glowUntilUsedLimitSeconds;
        set
        {
            var limit = Math.Clamp(value, MinGlowUntilUsedLimitSeconds, MaxGlowUntilUsedLimitSeconds);
            if (limit != _glowUntilUsedLimitSeconds)
            {
                _glowUntilUsedLimitSeconds = limit;
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(GlowUntilUsedLimitSeconds)));
            }
        }
    }

    /// <summary>Goes up each time <see cref="CopyFrom"/> replaces everything, e.g. on a character switch. Not saved.</summary>
    [JsonIgnore]
    public int LoadCount { get; private set; }

    /// <summary>The watched skill with <paramref name="id"/>, or null.</summary>
    public WatchedSkill? Find(string id) =>
        _skills.FirstOrDefault(s => s.Id == id) ?? ReadyChecks.FirstOrDefault(s => s.Id == id);

    /// <summary>Adds a skill called <paramref name="name"/> with the default alerts. Returns null when the list is full.</summary>
    public WatchedSkill? AddSkill(string? name)
    {
        if (_skills.Count >= MaxSkills)
        {
            return null;
        }
        var number = Math.Max(NextSkillNumber, HighestNumber() + 1);
        var skill = new WatchedSkill
        {
            Id = IdPrefix + number,
            Name = name ?? WatchedSkill.DefaultName,
            GlowColor = GlowColor,
            GlowOnSkipOnly = GlowOnSkipOnly,
            GlowUntilUsed = GlowUntilUsed,
            BorderColor = ScreenGlowColor,
            BorderOnSkipOnly = ScreenGlowOnSkipOnly,
            BorderIntensity = ScreenGlowIntensity,
            BorderMilliseconds = ScreenGlowMilliseconds,
            BorderPattern = ScreenGlowPattern,
            BorderMotion = ScreenGlowMotion,
            BorderFade = ScreenGlowFade,
            BorderUntilUsed = ScreenGlowUntilUsed,
        };
        NextSkillNumber = number + 1;
        _skills.Add(skill);
        return skill;
    }

    /// <summary>Stops watching <paramref name="skill"/>. Returns false if it wasn't watched.</summary>
    public bool RemoveSkill(WatchedSkill skill) => _skills.Remove(skill);

    /// <summary>Copies everything from <paramref name="other"/> (e.g. the saved settings), raising change notifications.</summary>
    public void CopyFrom(SkillNotifierSettings other)
    {
        ArgumentNullException.ThrowIfNull(other);
        IsLoading = true;
        LoadCount++;
        NextSkillNumber = other.NextSkillNumber;
        GlowUntilUsedLimitSeconds = other.GlowUntilUsedLimitSeconds;
        RecentColors = [.. other.RecentColors];
        GlowColor = other.GlowColor;
        GlowOnSkipOnly = other.GlowOnSkipOnly;
        GlowUntilUsed = other.GlowUntilUsed;
        ScreenGlowColor = other.ScreenGlowColor;
        ScreenGlowOnSkipOnly = other.ScreenGlowOnSkipOnly;
        ScreenGlowIntensity = other.ScreenGlowIntensity;
        ScreenGlowMilliseconds = other.ScreenGlowMilliseconds;
        ScreenGlowPattern = other.ScreenGlowPattern;
        ScreenGlowMotion = other.ScreenGlowMotion;
        ScreenGlowFade = other.ScreenGlowFade;
        ScreenGlowUntilUsed = other.ScreenGlowUntilUsed;
        Burst = other.Burst;
        MiniBurst = other.MiniBurst;
        BurstReady = other.BurstReady;
        MiniBurstReady = other.MiniBurstReady;
        MiniBurstGapSeconds = other.MiniBurstGapSeconds;
        Presets = other.Presets.Select(p => new SkillPreset { Name = p.Name, Skills = p.Skills.Select(Copy).ToList() }).ToList();
        ActivePreset = other.ActivePreset;
        Replace(other.Skills.Select(Copy).ToList());
        IsLoading = false;
        RaiseSkillsChanged(); // again, now that everything is in place
    }

    /// <summary>True while <see cref="CopyFrom"/> is part way through; undo must not look then. Not saved.</summary>
    [JsonIgnore]
    public bool IsLoading { get; private set; }

    private static WatchedSkill Copy(WatchedSkill s) => s.Clone();

    private void Replace(IEnumerable<WatchedSkill> skills)
    {
        var seen = new HashSet<string>(StringComparer.Ordinal);
        var cleaned = skills
            .Where(s => s is not null && s.Id.StartsWith(IdPrefix, StringComparison.Ordinal) && s.Id.Length > IdPrefix.Length && seen.Add(s.Id))
            .Take(MaxSkills)
            .ToList();
        _replacing = true;
        try
        {
            foreach (var old in _skills)
            {
                old.PropertyChanged -= OnSkillChanged;
            }
            _skills.Clear();
            foreach (var skill in cleaned)
            {
                _skills.Add(skill);
                skill.PropertyChanged += OnSkillChanged;
            }
        }
        finally
        {
            _replacing = false;
        }
        NextSkillNumber = Math.Max(NextSkillNumber, HighestNumber() + 1);
        RaiseSkillsChanged();
    }

    private int HighestNumber() =>
        _skills.Select(s => int.TryParse(s.Id.AsSpan(IdPrefix.Length), out var n) ? n : 0).DefaultIfEmpty(0).Max();

    private void OnSkillsChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        if (_replacing)
        {
            return;
        }
        foreach (var item in e.OldItems?.OfType<WatchedSkill>() ?? [])
        {
            item.PropertyChanged -= OnSkillChanged;
        }
        foreach (var item in e.NewItems?.OfType<WatchedSkill>() ?? [])
        {
            item.PropertyChanged += OnSkillChanged;
        }
        RaiseSkillsChanged();
    }

    private void OnSkillChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is not (nameof(WatchedSkill.IsCalibrated) or nameof(WatchedSkill.Status)))
        {
            RaiseSkillsChanged();
        }
    }

    private void RaiseSkillsChanged() => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Skills)));
}

/// <summary>What the module section keeps when skills are per character: the values every character shares.</summary>
public sealed class SkillNotifierSharedSettings
{
    public int NextSkillNumber { get; set; } = 1;

    public int GlowUntilUsedLimitSeconds { get; set; } = SkillNotifierSettings.DefaultGlowUntilUsedLimitSeconds;

    public List<string> RecentColors { get; set; } = [];

    public string GlowColor { get; set; } = AlertColor.DefaultGlow.ToHex();

    public bool GlowOnSkipOnly { get; set; }

    public bool GlowUntilUsed { get; set; }

    public string ScreenGlowColor { get; set; } = AlertColor.DefaultGlow.ToHex();

    public bool ScreenGlowOnSkipOnly { get; set; } = true;

    public double ScreenGlowIntensity { get; set; } = WatchedSkill.DefaultBorderIntensity;

    public int ScreenGlowMilliseconds { get; set; } = WatchedSkill.DefaultBorderMilliseconds;

    [JsonConverter(typeof(LenientEnumConverter<ScreenGlowPattern>))]
    public ScreenGlowPattern ScreenGlowPattern { get; set; }

    [JsonConverter(typeof(LenientEnumConverter<ScreenGlowMotion>))]
    public ScreenGlowMotion ScreenGlowMotion { get; set; }

    public bool ScreenGlowUntilUsed { get; set; }

    public bool ScreenGlowFade { get; set; } = true;
}

/// <summary>One character's watched skills: the chosen preset's, and the other presets.</summary>
public sealed class SkillNotifierCharacterSettings
{
    public List<WatchedSkill> Skills { get; set; } = [];

    public List<SkillPreset> Presets { get; set; } = [];

    public int ActivePreset { get; set; }

    public BurstSettings Burst { get; set; } = new();

    public BurstSettings MiniBurst { get; set; } = new() { Seconds = BurstSettings.DefaultMiniSeconds };

    public int MiniBurstGapSeconds { get; set; } = SkillNotifierSettings.DefaultMiniBurstGapSeconds;

    public WatchedSkill BurstReady { get; set; } = SkillNotifierSettings.NewReadyCheck(SkillNotifierSettings.BurstReadyId, "Burst");

    public WatchedSkill MiniBurstReady { get; set; } =
        SkillNotifierSettings.NewReadyCheck(SkillNotifierSettings.MiniBurstReadyId, "Mini burst");
}
