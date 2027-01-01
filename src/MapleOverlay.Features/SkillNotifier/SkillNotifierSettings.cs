using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Text.Json.Serialization;
using MapleOverlay.Core;
using MapleOverlay.Core.Alerts;
using MapleOverlay.Features.Common;

namespace MapleOverlay.Features.SkillNotifier;

/// <summary>A choice in the per-skill glow style box.</summary>
public sealed record GlowStyleOption(string Value, string Label);

/// <summary>What the ready glow does when the early warning's glow is still showing: nothing (the early one goes on), replace it, or show over it.</summary>
public enum ReadyWithEarly
{
    /// <summary>The early glow goes on through the ready alert and the ready glow is not shown.</summary>
    Skip,

    /// <summary>The ready glow replaces the early one.</summary>
    Replace,

    /// <summary>The ready glow shows over the early one, which goes on: both are on screen.</summary>
    Overlap,
}

/// <summary>Reads <see cref="ReadyWithEarly"/> leniently: an unknown value loads as <see cref="WatchedSkill.DefaultWithEarly"/>, not the enum's first value.</summary>
internal sealed class ReadyWithEarlyConverter() : LenientEnumConverter<ReadyWithEarly>(WatchedSkill.DefaultWithEarly);

/// <summary>
/// One quickslot skill the player watches, and how to alert when it comes off cooldown. It is found by its
/// <see cref="Slot"/> on the quickslot bar (skills added before slots existed have a cell boxed in the calibration
/// instead, under their <see cref="Id"/>); the quickslot detector publishes <c>SkillReady</c> with the id.
/// </summary>
public sealed class WatchedSkill : ISoundChoice, IGlowColorChoice, IGlowPreviewChoice, IIconSource, System.Text.Json.Serialization.IJsonOnDeserialized
{
    public const string DefaultName = "Skill";

    /// <summary>What a burst or mini burst glow and screen glow start as when the ready alert meets a still-showing early warning: the ready one takes over. Set explicitly, not by enum order; a saved value (even "skip") is kept as it is.</summary>
    public const ReadyWithEarly DefaultWithEarly = ReadyWithEarly.Replace;

    public const double DefaultBorderIntensity = 0.7;
    public const int DefaultBorderMilliseconds = 1000;
    public const int DefaultBorderFadeMilliseconds = 500;
    public const int MaxBorderFadeMilliseconds = ScreenGlowLimits.MaxFadeMilliseconds;
    public const int DefaultBorderRampMilliseconds = 3000;
    public const int MinBorderRampMilliseconds = 200;
    public const int MaxBorderRampMilliseconds = 10000;

    /// <summary>The speed of the repeating screen glow motions, in percent of their normal speed.</summary>
    public const int DefaultBorderMotionSpeed = 100;
    public const int MinBorderMotionSpeed = 25;
    public const int MaxBorderMotionSpeed = 300;
    public const int MinBorderMilliseconds = 200;
    public const int MaxBorderMilliseconds = 30000;

    /// <summary>The longest early warning that can be set, in seconds.</summary>
    public const int MaxLeadSeconds = 30;

    /// <summary>The screen glow that stays until the skill is used ends at the latest after this many seconds (own setting, 1 s steps).</summary>

    /// <summary>The screen glow's length is set in steps of this, half a second (the slider starts at one step; saved shorter lengths still load).</summary>
    public const int BorderStepMilliseconds = 500;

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
    private int _glowSpeedPercent = AlertSettings.DefaultGlowSpeedPercent;
    private bool _isCalibrated;
    private GlowStyle? _glowStyle;
    private bool _legacyGlowUntilUsed;
    private int _legacyGlowUntilUsedSeconds;
    private bool _glowOnSkipOnly;
    private bool _resetsMidCooldown;
    private bool _borderGlow;
    private bool _borderOnSkipOnly = true;
    private string _borderColor = AlertColor.DefaultGlow.ToHex();
    private double _borderIntensity = DefaultBorderIntensity;
    private int _borderMilliseconds = DefaultBorderMilliseconds;
    private BorderColorChoice? _borderColorChoice;
    private ScreenGlowPattern _borderPattern;
    private ScreenGlowMotion _borderMotion;
    private int _borderFadeMilliseconds = DefaultBorderFadeMilliseconds;
    private int _borderRampMilliseconds = DefaultBorderRampMilliseconds;
    private int _borderBarPercent = ScreenGlowLimits.DefaultBarPercent;
    private bool _borderRepeat;
    private int _borderCorners = (int)ScreenCorners.All;
    private int _borderSizePercent = ScreenGlowLimits.DefaultSizePercent;
    private int _borderSides = (int)ScreenSides.All;
    private int _borderMotionSpeed = DefaultBorderMotionSpeed;
    private int _borderCycles;
    private ScreenGlowAfter _borderAfter;
    private bool _legacyBorderUntilUsed;
    private int _legacyBorderUntilUsedSeconds;
    private List<int> _bannerLeads = [];
    private int _countdownSeconds;
    private bool _tickSound;
    private string? _tickSoundPath;
    private double _tickSoundVolume = SoundDefaults.Volume;
    private TickSoundChoice? _tickSoundChoice;
    private List<int> _soundLeads = [];
    private string? _warnSoundPath;
    private double _warnSoundVolume = SoundDefaults.Volume;
    private WarnSoundChoice? _warnSoundChoice;
    private int _glowLeadSeconds;
    private double _borderLeadSeconds;
    private ReadyWithEarly _glowWithEarly = DefaultWithEarly;
    private bool _borderInBurst;
    private bool _borderInMiniBurst;
    private QuickslotSlot? _slot;
    private string? _alternativeOf;
    private SkillIcon? _icon;
    private SkillIcon? _displayIcon;
    private bool _usesCalibratedPicture;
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

    /// <summary>The most times the banner of Burst or Mini burst can warn at before it is ready.</summary>
    public const int MaxBannerLeads = 4;

    /// <summary>
    /// Burst and mini burst only: the banner also shows when this many seconds are left (1 to <see cref="MaxLeadSeconds"/>),
    /// up to <see cref="MaxBannerLeads"/> times, biggest first; empty: only when it is ready. Each warns once per cooldown.
    /// </summary>
    public List<int> BannerLeads
    {
        get => [.. _bannerLeads];
        set
        {
            var next = NormalizedLeads(value);
            if (!next.SequenceEqual(_bannerLeads))
            {
                _bannerLeads = next;
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(BannerLeads)));
            }
        }
    }

    private static List<int> NormalizedLeads(IEnumerable<int>? times) =>
        [.. (times ?? []).Select(t => Math.Clamp(t, 1, MaxLeadSeconds)).Distinct().OrderDescending().Take(MaxBannerLeads)];

    /// <summary>Settings saved before there were several: one time, kept as the first.</summary>
    [JsonPropertyName("BannerLeadSeconds")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public int LegacyBannerLeadSeconds
    {
        get => 0;
        set
        {
            if (value > 0)
            {
                BannerLeads = [.. _bannerLeads, value];
            }
        }
    }

    /// <summary>
    /// Burst and mini burst only: for this many seconds before it is ready the banner counts down, a second at a time
    /// ("Burst ready in 3s"), with the countdown sound if that is on (0: no countdown).
    /// </summary>
    public int CountdownSeconds
    {
        get => _countdownSeconds;
        set => Set(ref _countdownSeconds, Math.Clamp(value, 0, MaxLeadSeconds));
    }

    /// <summary>Burst and mini burst only: a sound at each second of the countdown.</summary>
    public bool TickSound
    {
        get => _tickSound;
        set => Set(ref _tickSound, value);
    }

    /// <summary>A .wav or .mp3 for the countdown's ticks; null plays the built-in sound.</summary>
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
        private readonly WatchedSkill _skill;

        public TickSoundChoice(WatchedSkill skill)
        {
            _skill = skill;
            skill.PropertyChanged += (_, e) =>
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

        public bool On
        {
            get => _skill.TickSound;
            set => _skill.TickSound = value;
        }

        public string? SoundPath
        {
            get => _skill.TickSoundPath;
            set => _skill.TickSoundPath = value;
        }

        public double SoundVolume
        {
            get => _skill.TickSoundVolume;
            set => _skill.TickSoundVolume = value;
        }
    }

    /// <summary>
    /// Burst and mini burst only: the sound also plays when this many seconds are left (1 to <see cref="MaxLeadSeconds"/>),
    /// up to <see cref="MaxBannerLeads"/> times, biggest first, with the early warning sound; empty: only when it is ready.
    /// </summary>
    public List<int> SoundLeads
    {
        get => [.. _soundLeads];
        set
        {
            var next = NormalizedLeads(value);
            if (!next.SequenceEqual(_soundLeads))
            {
                _soundLeads = next;
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(SoundLeads)));
            }
        }
    }

    /// <summary>Settings saved before there were several: one time, kept as the first.</summary>
    [JsonPropertyName("SoundLeadSeconds")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public int LegacySoundLeadSeconds
    {
        get => 0;
        set
        {
            if (value > 0)
            {
                SoundLeads = [.. _soundLeads, value];
            }
        }
    }

    private List<int> _silentLeads = [];
    private bool _readyBannerOff;
    private bool _readySoundOff;

    /// <summary>Early times with both their banner and their sound switched off: kept so they can be switched on again.</summary>
    public List<int> SilentLeads
    {
        get => [.. _silentLeads];
        set
        {
            var next = NormalizedLeads(value);
            if (!next.SequenceEqual(_silentLeads))
            {
                _silentLeads = next;
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(SilentLeads)));
            }
        }
    }

    /// <summary>Burst and mini burst only: no banner at the moment it is ready.</summary>
    public bool ReadyBannerOff
    {
        get => _readyBannerOff;
        set
        {
            if (_readyBannerOff != value)
            {
                _readyBannerOff = value;
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(ReadyBannerOff)));
            }
        }
    }

    /// <summary>Burst and mini burst only: no sound at the moment it is ready.</summary>
    public bool ReadySoundOff
    {
        get => _readySoundOff;
        set
        {
            if (_readySoundOff != value)
            {
                _readySoundOff = value;
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(ReadySoundOff)));
            }
        }
    }

    /// <summary>A .wav or .mp3 for the early warnings (not the ready sound); null plays the built-in sound.</summary>
    public string? WarnSoundPath
    {
        get => _warnSoundPath;
        set => Set(ref _warnSoundPath, string.IsNullOrWhiteSpace(value) ? null : value.Trim());
    }

    /// <summary>The early warning sound's volume, 0 to 1.</summary>
    public double WarnSoundVolume
    {
        get => _warnSoundVolume;
        set => Set(ref _warnSoundVolume, SoundDefaults.Clamp(value));
    }

    /// <summary>The early warning sound as a choice the sound options can edit.</summary>
    [JsonIgnore]
    public ISoundChoice WarnSoundOptions => _warnSoundChoice ??= new WarnSoundChoice(this);

    private sealed class WarnSoundChoice : ISoundChoice
    {
        private readonly WatchedSkill _skill;

        public WarnSoundChoice(WatchedSkill skill)
        {
            _skill = skill;
            skill.PropertyChanged += (_, e) =>
            {
                if (e.PropertyName == nameof(WarnSoundPath))
                {
                    PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(ISoundChoice.SoundPath)));
                }
                else if (e.PropertyName == nameof(WarnSoundVolume))
                {
                    PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(ISoundChoice.SoundVolume)));
                }
            };
        }

        public event PropertyChangedEventHandler? PropertyChanged;

        public string? SoundPath
        {
            get => _skill.WarnSoundPath;
            set => _skill.WarnSoundPath = value;
        }

        public double SoundVolume
        {
            get => _skill.WarnSoundVolume;
            set => _skill.WarnSoundVolume = value;
        }
    }

    /// <summary>Burst and mini burst only: also glow this many seconds before it is ready (0: not before).</summary>
    public int GlowLeadSeconds
    {
        get => _glowLeadSeconds;
        set => Set(ref _glowLeadSeconds, Math.Clamp(value, 0, MaxLeadSeconds));
    }

    /// <summary>Burst and mini burst only: the screen glow starts this many seconds before it is ready (0: when it is ready).</summary>
    public double BorderLeadSeconds
    {
        get => _borderLeadSeconds;
        set => Set(ref _borderLeadSeconds, Math.Clamp(Math.Round(value, 1), 0, MaxLeadSeconds));
    }

    /// <summary>What the ready glow does if the early warning's glow is still showing when the skill becomes ready.</summary>
    [JsonConverter(typeof(ReadyWithEarlyConverter))]
    public ReadyWithEarly GlowWithEarly
    {
        get => _glowWithEarly;
        set => Set(ref _glowWithEarly, Enum.IsDefined(value) ? value : DefaultWithEarly);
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

    /// <summary>Own speed for the moving glow styles, in percent of normal.</summary>
    public int GlowSpeedPercent
    {
        get => _glowSpeedPercent;
        set => Set(ref _glowSpeedPercent, Math.Clamp(value, AlertSettings.MinGlowSpeedPercent, AlertSettings.MaxGlowSpeedPercent));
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
        set
        {
            Set(ref _borderMotion, Enum.IsDefined(value) ? value : ScreenGlowMotion.Steady);
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(BorderMotionRepeats)));
        }
    }

    /// <summary>The motion repeats, so its speed means something (shows the speed slider).</summary>
    [JsonIgnore]
    public bool BorderMotionRepeats => ScreenGlowMotions.Repeats(_borderMotion);

    // Older files had "Set time" / "Until used" with an "At most" limit. Both are one "Max duration" now (BorderMilliseconds):
    // read here, folded into it once the skill is loaded, never written again.
    public bool BorderUntilUsed
    {
        set => _legacyBorderUntilUsed = value;
    }

    public int BorderUntilUsedSeconds
    {
        set => _legacyBorderUntilUsedSeconds = value;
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

    private bool _savedWithEarlyScreenGlow;

    /// <summary>
    /// Older files had a separate early screen glow and this choice about it. Seeing it (it is never written now) has the
    /// early glow turned into layers that start early, once.
    /// </summary>
    public System.Text.Json.JsonElement BorderWithEarly
    {
        set => _savedWithEarlyScreenGlow = true;
    }

    // An early look of the other kind becomes the second layer, starting as early as it did. Of the same kind it can't
    // be a second layer, so the ready look itself starts early.
    private void KeepEarlyScreenGlow()
    {
        if (_savedWithEarlyScreenGlow && BorderLeadSeconds > 0 && _earlyLook is { } early && !BorderSecond.Enabled
            && ScreenGlowLimits.IsFrame(early.BorderPattern) != ScreenGlowLimits.IsFrame(BorderPattern))
        {
            BorderSecond.GlowColor = early.BorderColor;
            BorderSecond.Pattern = early.BorderPattern;
            BorderSecond.Motion = early.BorderMotion;
            BorderSecond.Intensity = early.BorderIntensity;
            BorderSecond.Milliseconds = early.BorderMilliseconds;
            BorderSecond.FadeMilliseconds = early.BorderFadeMilliseconds;
            BorderSecond.MotionSpeed = early.BorderMotionSpeed;
            BorderSecond.Cycles = early.BorderCycles;
            BorderSecond.After = early.BorderAfter;
            BorderSecond.RampMilliseconds = early.BorderRampMilliseconds;
            BorderSecond.BarPercent = early.BorderBarPercent;
            BorderSecond.Repeat = early.BorderRepeat;
            BorderSecond.Corners = early.BorderCorners;
            BorderSecond.SizePercent = early.BorderSizePercent;
            BorderSecond.Sides = early.BorderSides;
            BorderSecond.LeadSeconds = BorderLeadSeconds;
            BorderSecond.Enabled = true;
            BorderLeadSeconds = 0;
        }
        _savedWithEarlyScreenGlow = false;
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

    void System.Text.Json.Serialization.IJsonOnDeserialized.OnDeserialized()
    {
        KeepEarlyScreenGlow();
        if (_legacyBorderUntilUsed && _legacyBorderUntilUsedSeconds > 0)
        {
            BorderMilliseconds = _legacyBorderUntilUsedSeconds * 1000;
        }
        if (_legacyGlowUntilUsed && _legacyGlowUntilUsedSeconds > 0)
        {
            GlowMilliseconds = _legacyGlowUntilUsedSeconds * 1000;
        }
        _legacyGlowUntilUsed = false;
        _legacyGlowUntilUsedSeconds = 0;
        _legacyBorderUntilUsed = false;
        _legacyBorderUntilUsedSeconds = 0;
    }

    /// <summary>How long the screen glow takes to fade out when its time is up or the skill is used; 0: gone at once.</summary>
    /// <summary>How long the "Ramp up" motion takes to reach full strength, then it holds.</summary>
    public int BorderRampMilliseconds
    {
        get => _borderRampMilliseconds;
        set => Set(ref _borderRampMilliseconds, Math.Clamp(value, MinBorderRampMilliseconds, MaxBorderRampMilliseconds));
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

    /// <summary>Which corners a corner pattern is drawn in, as <see cref="ScreenCorners"/>.</summary>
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

    /// <summary>How fast the repeating motions (pulse, heartbeat, swell and snap, wander) go, in percent of normal.</summary>
    public int BorderMotionSpeed
    {
        get => _borderMotionSpeed;
        set => Set(ref _borderMotionSpeed, Math.Clamp(value, MinBorderMotionSpeed, MaxBorderMotionSpeed));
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

    private IScreenGlowChoice? _borderGlowChoice;

    /// <summary>The screen glow as the shared screen glow options take it.</summary>
    [JsonIgnore]
    public IScreenGlowChoice BorderGlowOptions => _borderGlowChoice ??= new BorderGlowChoice(this);

    private sealed class BorderGlowChoice : IScreenGlowChoice
    {
        private readonly WatchedSkill _skill;

        public BorderGlowChoice(WatchedSkill skill)
        {
            _skill = skill;
            skill.PropertyChanged += (_, e) =>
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
                    nameof(BorderFadeInMilliseconds) => nameof(FadeInMilliseconds),
                    nameof(BorderPatternSpeed) => nameof(PatternSpeed),
                    nameof(BorderLeadSeconds) => nameof(LeadSeconds),
                    _ => null,
                };
                if (name is not null)
                {
                    PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
                }
            };
        }

        public event PropertyChangedEventHandler? PropertyChanged;

        public string GlowColor { get => _skill.BorderColor; set => _skill.BorderColor = value; }

        public ScreenGlowPattern Pattern { get => _skill.BorderPattern; set => _skill.BorderPattern = value; }

        public ScreenGlowMotion Motion { get => _skill.BorderMotion; set => _skill.BorderMotion = value; }

        public double Intensity { get => _skill.BorderIntensity; set => _skill.BorderIntensity = value; }

        public int Milliseconds { get => _skill.BorderMilliseconds; set => _skill.BorderMilliseconds = value; }

        public int FadeMilliseconds { get => _skill.BorderFadeMilliseconds; set => _skill.BorderFadeMilliseconds = value; }

        public int MotionSpeed { get => _skill.BorderMotionSpeed; set => _skill.BorderMotionSpeed = value; }

        public int Cycles { get => _skill.BorderCycles; set => _skill.BorderCycles = value; }
        public ScreenGlowAfter After { get => _skill.BorderAfter; set => _skill.BorderAfter = value; }

        public int RampMilliseconds { get => _skill.BorderRampMilliseconds; set => _skill.BorderRampMilliseconds = value; }
        public int BarPercent { get => _skill.BorderBarPercent; set => _skill.BorderBarPercent = value; }
        public bool Repeat { get => _skill.BorderRepeat; set => _skill.BorderRepeat = value; }

        public int Corners { get => _skill.BorderCorners; set => _skill.BorderCorners = value; }
        public int SizePercent { get => _skill.BorderSizePercent; set => _skill.BorderSizePercent = value; }
        public int Sides { get => _skill.BorderSides; set => _skill.BorderSides = value; }

        public ScreenGlowOptions? Second => _skill.BorderSecond;

        public bool HasLead => _skill.IsReadyCheck;

        public double LeadSeconds { get => _skill.BorderLeadSeconds; set => _skill.BorderLeadSeconds = value; }

        public int PatternSpeed { get => _skill.BorderPatternSpeed; set => _skill.BorderPatternSpeed = value; }

        public int FadeInMilliseconds { get => _skill.BorderFadeInMilliseconds; set => _skill.BorderFadeInMilliseconds = value; }
    }

    /// <summary>A separate copy with the same saved values.</summary>
    private WatchedSkill? _earlyLook;
    private bool _isEarlyLook;

    /// <summary>
    /// Burst and Mini burst only: the look of the early warning's glow and screen glow (its own style, colour, strength,
    /// length and fade), apart from the ready alert's. It starts as a copy of the ready look. Null for other skills and
    /// for the look itself.
    /// </summary>
    public WatchedSkill? EarlyLook
    {
        get
        {
            if (_isEarlyLook || !IsReadyCheck)
            {
                return null;
            }
            if (_earlyLook is null)
            {
                var look = new WatchedSkill { Id = Id };
                look._isEarlyLook = true;
                look.Restore(this);
                Adopt(look);
            }
            return _earlyLook;
        }
        set
        {
            if (!_isEarlyLook && value is not null)
            {
                value._isEarlyLook = true;
                Adopt(value);
            }
        }
    }

    private void Adopt(WatchedSkill look)
    {
        _earlyLook = look;
        look.PropertyChanged += (_, _) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(EarlyLook)));
    }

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
        BannerLeads = from.BannerLeads;
        CountdownSeconds = from.CountdownSeconds;
        TickSound = from.TickSound;
        TickSoundPath = from.TickSoundPath;
        TickSoundVolume = from.TickSoundVolume;
        SoundLeads = from.SoundLeads;
        SilentLeads = from.SilentLeads;
        ReadyBannerOff = from.ReadyBannerOff;
        ReadySoundOff = from.ReadySoundOff;
        WarnSoundPath = from.WarnSoundPath;
        WarnSoundVolume = from.WarnSoundVolume;
        GlowLeadSeconds = from.GlowLeadSeconds;
        BorderLeadSeconds = from.BorderLeadSeconds;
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
        GlowSpeedPercent = from.GlowSpeedPercent;
        GlowOnSkipOnly = from.GlowOnSkipOnly;
        ResetsMidCooldown = from.ResetsMidCooldown;
        BorderGlow = from.BorderGlow;
        BorderOnSkipOnly = from.BorderOnSkipOnly;
        BorderColor = from.BorderColor;
        BorderIntensity = from.BorderIntensity;
        BorderMilliseconds = from.BorderMilliseconds;
        BorderPattern = from.BorderPattern;
        BorderMotion = from.BorderMotion;
        BorderFadeMilliseconds = from.BorderFadeMilliseconds;
        BorderFadeInMilliseconds = from.BorderFadeInMilliseconds;
        BorderPatternSpeed = from.BorderPatternSpeed;
        BorderRampMilliseconds = from.BorderRampMilliseconds;
        BorderBarPercent = from.BorderBarPercent;
        BorderRepeat = from.BorderRepeat;
        BorderCorners = from.BorderCorners;
        BorderSizePercent = from.BorderSizePercent;
        BorderSides = from.BorderSides;
        BorderSecond.CopyFrom(from.BorderSecond);
        BorderMotionSpeed = from.BorderMotionSpeed;
        BorderCycles = from.BorderCycles;
        BorderAfter = from.BorderAfter;
        BorderInBurst = from.BorderInBurst;
        BorderInMiniBurst = from.BorderInMiniBurst;
        Slot = from.Slot;
        AlternativeOf = from.AlternativeOf;
        Icon = from.Icon;
        DisplayIcon = from.DisplayIcon;
        UsesCalibratedPicture = from.UsesCalibratedPicture;
        GlowWithEarly = from.GlowWithEarly;
        if (!_isEarlyLook && from._earlyLook is { } early)
        {
            EarlyLook?.Restore(early);
        }
    }

    /// <summary>The values of the options on one alert tab ("Banner", "Sound", "Glow" or "Border"), as one text to compare.</summary>
    internal string TabSignature(string tab) => tab switch
    {
        "Alerts" => TabSignature("Banner") + "|" + TabSignature("Sound"),
        "Banner" => string.Join("|", string.Join(",", BannerLeads), CountdownSeconds, string.Join(",", SilentLeads), ReadyBannerOff),
        "Sound" => string.Join("|", SoundPath, SoundVolume, string.Join(",", SoundLeads), WarnSoundPath, WarnSoundVolume,
            TickSound, TickSoundPath, TickSoundVolume, ReadySoundOff),
        "Glow" => string.Join("|", GlowColor, GlowStyle, HasOwnGlow, GlowMilliseconds, GlowIntensity,
            GlowStopFadeMilliseconds, GlowSpeedPercent, GlowOnSkipOnly, ResetsMidCooldown, GlowLeadSeconds, GlowWithEarly,
            _earlyLook?.TabSignature("Glow")),
        _ => string.Join("|", BorderOnSkipOnly, ResetsMidCooldown, BorderColor, BorderIntensity, BorderMilliseconds, BorderPattern,
            BorderMotion, BorderFadeMilliseconds, BorderRampMilliseconds, BorderMotionSpeed, BorderCycles, BorderAfter, BorderBarPercent, BorderRepeat, BorderCorners, BorderSizePercent, BorderSides, BorderSecond.Signature(), BorderFadeInMilliseconds, BorderPatternSpeed, BorderInBurst, BorderInMiniBurst,
            BorderLeadSeconds),
    };

    /// <summary>Takes the options of one alert tab from <paramref name="from"/> (the on/off box stays as it is).</summary>
    internal void RestoreTab(string tab, WatchedSkill from)
    {
        switch (tab)
        {
            case "Alerts":
                RestoreTab("Banner", from);
                RestoreTab("Sound", from);
                break;
            case "Banner":
                BannerLeads = from.BannerLeads;
                SilentLeads = from.SilentLeads;
                ReadyBannerOff = from.ReadyBannerOff;
                CountdownSeconds = from.CountdownSeconds;
                break;
            case "Sound":
                SoundPath = from.SoundPath;
                SoundVolume = from.SoundVolume;
                SoundLeads = from.SoundLeads;
                ReadySoundOff = from.ReadySoundOff;
                WarnSoundPath = from.WarnSoundPath;
                WarnSoundVolume = from.WarnSoundVolume;
                TickSound = from.TickSound;
                TickSoundPath = from.TickSoundPath;
                TickSoundVolume = from.TickSoundVolume;
                break;
            case "Glow":
                GlowColor = from.GlowColor;
                GlowStyle = from.GlowStyle;
                HasOwnGlow = from.HasOwnGlow;
                GlowMilliseconds = from.GlowMilliseconds;
                GlowIntensity = from.GlowIntensity;
                GlowStopFadeMilliseconds = from.GlowStopFadeMilliseconds;
                GlowSpeedPercent = from.GlowSpeedPercent;
                GlowOnSkipOnly = from.GlowOnSkipOnly;
                ResetsMidCooldown = from.ResetsMidCooldown; // shown on both the Glow and Screen glow tabs
                GlowLeadSeconds = from.GlowLeadSeconds;
                GlowWithEarly = from.GlowWithEarly;
                if (!_isEarlyLook && from._earlyLook is { } earlyGlow)
                {
                    EarlyLook?.RestoreTab("Glow", earlyGlow);
                }
                break;
            default:
                BorderOnSkipOnly = from.BorderOnSkipOnly;
                ResetsMidCooldown = from.ResetsMidCooldown;
                BorderColor = from.BorderColor;
                BorderIntensity = from.BorderIntensity;
                BorderMilliseconds = from.BorderMilliseconds;
                BorderPattern = from.BorderPattern;
                BorderMotion = from.BorderMotion;
                BorderFadeMilliseconds = from.BorderFadeMilliseconds;
                BorderFadeInMilliseconds = from.BorderFadeInMilliseconds;
                BorderPatternSpeed = from.BorderPatternSpeed;
                BorderRampMilliseconds = from.BorderRampMilliseconds;
                BorderBarPercent = from.BorderBarPercent;
                BorderRepeat = from.BorderRepeat;
                BorderCorners = from.BorderCorners;
                BorderSizePercent = from.BorderSizePercent;
                BorderSides = from.BorderSides;
                BorderSecond.CopyFrom(from.BorderSecond);
                BorderMotionSpeed = from.BorderMotionSpeed;
                BorderCycles = from.BorderCycles;
                BorderAfter = from.BorderAfter;
                BorderInBurst = from.BorderInBurst;
                BorderInMiniBurst = from.BorderInMiniBurst;
                BorderLeadSeconds = from.BorderLeadSeconds;
                break;
        }
    }

    /// <summary>Copies the glow settings for all skills into this skill.</summary>
    public void UseGlowDefaults(GlowTuning shared, GlowStyle style)
    {
        GlowStyle = style;
        GlowMilliseconds = shared.Milliseconds;
        GlowIntensity = shared.Intensity;
        GlowStopFadeMilliseconds = shared.StopFadeMilliseconds;
        GlowSpeedPercent = shared.SpeedPercent;
        HasOwnGlow = true;
    }

    // Older files had "Set time" / "Until used" with an "At most" limit for the glow. Both are one "Max duration" now
    // (GlowMilliseconds): read here, folded into it once the skill is loaded, never written again.
    public bool GlowUntilUsed
    {
        set => _legacyGlowUntilUsed = value;
    }

    public int GlowUntilUsedSeconds
    {
        set => _legacyGlowUntilUsedSeconds = value;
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

    /// <summary>
    /// The skill's cooldown can reset some time after it is used (not only right away): its cooldown number is read, so
    /// such a reset counts as a skip for "Skips only". Off by default, as reading the number costs a little CPU.
    /// </summary>
    public bool ResetsMidCooldown
    {
        get => _resetsMidCooldown;
        set => Set(ref _resetsMidCooldown, value);
    }

    /// <summary>The skill's quickslot slot, or null while none is picked.</summary>
    public QuickslotSlot? Slot
    {
        get => _slot;
        set => Set(ref _slot, value);
    }

    /// <summary>
    /// Set on a skill that is the alternative look of another one on the same slot (an icon the skill changes to): the id
    /// of that main skill. Each of the two is a whole skill with its own picture and alerts; the slot is shared (the
    /// alternative follows the main one's). When the slot becomes ready, the one whose picture the cell matches alerts.
    /// Null for every other skill. Never set on the burst entries.
    /// </summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? AlternativeOf
    {
        get => _alternativeOf;
        set
        {
            Set(ref _alternativeOf, string.IsNullOrEmpty(value) ? null : value);
            Changed(nameof(IsAlternative));
        }
    }

    /// <summary>The skill is the alternative look of another one.</summary>
    [JsonIgnore]
    public bool IsAlternative => _alternativeOf is not null;

    /// <summary>The skill's icon, captured from its slot.</summary>
    public SkillIcon? Icon
    {
        get => _icon;
        set
        {
            Set(ref _icon, value);
            Changed(nameof(ShownIcon));
        }
    }

    /// <summary>
    /// A picture the player chose to show instead of <see cref="Icon"/> beside the skill's settings and in its banner.
    /// The icon from the slot stays what the watching and the quickslot grid use. Only the Burst and Mini burst set it.
    /// </summary>
    public SkillIcon? DisplayIcon
    {
        get => _displayIcon;
        set
        {
            Set(ref _displayIcon, value);
            Changed(nameof(ShownIcon));
            Changed(nameof(HasDisplayIcon));
        }
    }

    /// <summary>The picture to show: the chosen one, else the one from the slot.</summary>
    [JsonIgnore]
    public SkillIcon? ShownIcon => _displayIcon ?? _icon;

    TemplateImageData? IIconSource.IconImage => ShownIcon?.ToImage();

    [JsonIgnore]
    public bool HasDisplayIcon => _displayIcon is not null;

    /// <summary>
    /// The Burst or Mini burst shows a picture boxed in calibration (from a recording of the game) instead of the slot's
    /// picture. The module copies it into <see cref="DisplayIcon"/> once calibration has it.
    /// </summary>
    public bool UsesCalibratedPicture
    {
        get => _usesCalibratedPicture;
        set => Set(ref _usesCalibratedPicture, value);
    }

    private void Changed(string name) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));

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

    /// <summary>The watched skills alert only during boss fights.</summary>
    public bool SkillsOnlyInBossFights { get; set; }

    /// <summary>Burst and mini burst alert only during boss fights.</summary>
    public bool BurstOnlyInBossFights { get; set; }

    /// <summary>The watched skills' screen glows show only during boss fights; their other alerts don't wait.</summary>
    public bool ScreenGlowOnlyInBossFights { get; set; }
}

/// <summary>
/// The skill notifier's settings: the watched quickslot skills, saved in the module's <c>skill-notifier</c> section.
/// <see cref="PropertyChanged"/> fires for <see cref="Skills"/> whenever a skill is added, removed or a saved
/// property of one changes, so the module can save.
/// </summary>
public sealed class SkillNotifierSettings : IGlowDefaultsChoice
{
    private IScreenGlowChoice? _screenGlowDefaultChoice;

    /// <summary>The screen glow as the shared screen glow options take it.</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public IScreenGlowChoice ScreenGlowDefaultOptions => _screenGlowDefaultChoice ??= new ScreenGlowDefaultChoice(this);

    private sealed class ScreenGlowDefaultChoice : IScreenGlowChoice
    {
        private readonly SkillNotifierSettings _settings;

        public ScreenGlowDefaultChoice(SkillNotifierSettings settings)
        {
            _settings = settings;
            settings.PropertyChanged += (_, e) =>
            {
                var name = e.PropertyName switch
                {
                    nameof(ScreenGlowColor) => nameof(GlowColor),
                    nameof(ScreenGlowPattern) => nameof(Pattern),
                    nameof(ScreenGlowMotion) => nameof(Motion),
                    nameof(ScreenGlowIntensity) => nameof(Intensity),
                    nameof(ScreenGlowMilliseconds) => nameof(Milliseconds),
                    nameof(ScreenGlowFadeMilliseconds) => nameof(FadeMilliseconds),
                    nameof(ScreenGlowMotionSpeed) => nameof(MotionSpeed),
                    nameof(SkillNotifierSettings.ScreenGlowCycles) => nameof(Cycles),
                    nameof(SkillNotifierSettings.ScreenGlowAfter) => nameof(After),
                    nameof(ScreenGlowRampMilliseconds) => nameof(RampMilliseconds),
                    nameof(ScreenGlowBarPercent) => nameof(BarPercent),
                    nameof(ScreenGlowRepeat) => nameof(Repeat),
                    nameof(ScreenGlowCorners) => nameof(Corners),
                    nameof(ScreenGlowSizePercent) => nameof(SizePercent),
                    nameof(ScreenGlowSides) => nameof(Sides),
                    nameof(ScreenGlowFadeInMilliseconds) => nameof(FadeInMilliseconds),
                    nameof(ScreenGlowPatternSpeed) => nameof(PatternSpeed),
                    _ => null,
                };
                if (name is not null)
                {
                    PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
                }
            };
        }

        public event PropertyChangedEventHandler? PropertyChanged;

        public string GlowColor { get => _settings.ScreenGlowColor; set => _settings.ScreenGlowColor = value; }

        public ScreenGlowPattern Pattern { get => _settings.ScreenGlowPattern; set => _settings.ScreenGlowPattern = value; }

        public ScreenGlowMotion Motion { get => _settings.ScreenGlowMotion; set => _settings.ScreenGlowMotion = value; }

        public double Intensity { get => _settings.ScreenGlowIntensity; set => _settings.ScreenGlowIntensity = value; }

        public int Milliseconds { get => _settings.ScreenGlowMilliseconds; set => _settings.ScreenGlowMilliseconds = value; }

        public int FadeMilliseconds { get => _settings.ScreenGlowFadeMilliseconds; set => _settings.ScreenGlowFadeMilliseconds = value; }

        public int MotionSpeed { get => _settings.ScreenGlowMotionSpeed; set => _settings.ScreenGlowMotionSpeed = value; }

        public int Cycles { get => _settings.ScreenGlowCycles; set => _settings.ScreenGlowCycles = value; }
        public ScreenGlowAfter After { get => _settings.ScreenGlowAfter; set => _settings.ScreenGlowAfter = value; }

        public int RampMilliseconds { get => _settings.ScreenGlowRampMilliseconds; set => _settings.ScreenGlowRampMilliseconds = value; }
        public int BarPercent { get => _settings.ScreenGlowBarPercent; set => _settings.ScreenGlowBarPercent = value; }
        public bool Repeat { get => _settings.ScreenGlowRepeat; set => _settings.ScreenGlowRepeat = value; }

        public int Corners { get => _settings.ScreenGlowCorners; set => _settings.ScreenGlowCorners = value; }
        public int SizePercent { get => _settings.ScreenGlowSizePercent; set => _settings.ScreenGlowSizePercent = value; }
        public int Sides { get => _settings.ScreenGlowSides; set => _settings.ScreenGlowSides = value; }

        public ScreenGlowOptions? Second => _settings.ScreenGlowSecond;

        public int PatternSpeed { get => _settings.ScreenGlowPatternSpeed; set => _settings.ScreenGlowPatternSpeed = value; }

        public int FadeInMilliseconds { get => _settings.ScreenGlowFadeInMilliseconds; set => _settings.ScreenGlowFadeInMilliseconds = value; }
    }

    /// <summary>Prefix of every watched skill's id (also its calibration icon id).</summary>
    public const string IdPrefix = "skill-notifier-";

    /// <summary>At most this many watched skills (a quickslot bar has a few dozen cells; more would just be clutter).</summary>
    public const int MaxSkills = 24;

    /// <summary>Id of the fixed "Burst" entry, which alerts when the burst button's cooldown ends.</summary>
    public const string BurstReadyId = BurstCooldowns.BurstId;

    /// <summary>Id of the fixed "Mini burst" entry.</summary>
    public const string MiniBurstReadyId = BurstCooldowns.MiniBurstId;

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

    /// <summary>At most this many presets.</summary>
    public const int MaxPresets = 8;

    public const int MaxPresetNameLength = 30;

    private readonly ObservableCollection<WatchedSkill> _skills = [];
    private List<SkillPreset> _presets = [new() { Name = "Preset 1" }];
    private int _activePreset;
    private int _nextSkillNumber = 1;
    private bool _replacing;
    private List<string> _recentColors = [];
    private string _defaultColor = AlertColor.DefaultGlow.ToHex();
    private bool _defaultOnSkipOnly;
    private string _screenGlowColor = AlertColor.DefaultGlow.ToHex();
    private bool _screenGlowOnSkipOnly = true;
    private double _screenGlowIntensity = WatchedSkill.DefaultBorderIntensity;
    private int _screenGlowMilliseconds = WatchedSkill.DefaultBorderMilliseconds;
    private ScreenGlowColorChoice? _screenGlowColorChoice;
    private ScreenGlowPattern _screenGlowPattern;
    private ScreenGlowMotion _screenGlowMotion;
    private int _screenGlowMotionSpeed = WatchedSkill.DefaultBorderMotionSpeed;
    private int _screenGlowCycles;
    private ScreenGlowAfter _screenGlowAfter;
    private int _screenGlowRampMilliseconds = WatchedSkill.DefaultBorderRampMilliseconds;
    private int _screenGlowBarPercent = ScreenGlowLimits.DefaultBarPercent;
    private bool _screenGlowRepeat;
    private int _screenGlowCorners = (int)ScreenCorners.All;
    private int _screenGlowSizePercent = ScreenGlowLimits.DefaultSizePercent;
    private int _screenGlowSides = (int)ScreenSides.All;
    private int _screenGlowFadeMilliseconds = WatchedSkill.DefaultBorderFadeMilliseconds;
    private bool _screenGlowInBurst;
    private bool _screenGlowInMiniBurst;

    /// <summary>How many picked colours are offered again.</summary>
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

    /// <summary>A new skill's <see cref="WatchedSkill.BorderRampMilliseconds"/>: how long the Ramp up motion takes to reach full strength.</summary>
    public int ScreenGlowRampMilliseconds
    {
        get => _screenGlowRampMilliseconds;
        set => SetDefault(ref _screenGlowRampMilliseconds, Math.Clamp(value, WatchedSkill.MinBorderRampMilliseconds, WatchedSkill.MaxBorderRampMilliseconds), nameof(ScreenGlowRampMilliseconds));
    }

    /// <summary>A new skill's <see cref="WatchedSkill.BorderBarPercent"/>.</summary>
    public int ScreenGlowBarPercent
    {
        get => _screenGlowBarPercent;
        set => SetDefault(ref _screenGlowBarPercent, Math.Clamp(value, ScreenGlowLimits.MinBarPercent, ScreenGlowLimits.MaxBarPercent), nameof(ScreenGlowBarPercent));
    }

    /// <summary>A new skill's <see cref="WatchedSkill.BorderCorners"/>.</summary>
    public int ScreenGlowCorners
    {
        get => _screenGlowCorners;
        set => SetDefault(ref _screenGlowCorners, ScreenGlowLimits.ValidCorners(value), nameof(ScreenGlowCorners));
    }

    public int ScreenGlowSizePercent
    {
        get => _screenGlowSizePercent;
        set => SetDefault(ref _screenGlowSizePercent, Math.Clamp(value, ScreenGlowLimits.MinSizePercent, ScreenGlowLimits.MaxSizePercent), nameof(ScreenGlowSizePercent));
    }

    public int ScreenGlowSides
    {
        get => _screenGlowSides;
        set => SetDefault(ref _screenGlowSides, ScreenGlowLimits.ValidSides(value), nameof(ScreenGlowSides));
    }

    /// <summary>A new skill's <see cref="WatchedSkill.BorderRepeat"/>.</summary>
    public bool ScreenGlowRepeat
    {
        get => _screenGlowRepeat;
        set => SetDefault(ref _screenGlowRepeat, value, nameof(ScreenGlowRepeat));
    }

    private int _screenGlowFadeInMilliseconds = ScreenGlowLimits.DefaultFadeInMilliseconds;

    /// <summary>A new skill's <see cref="WatchedSkill.BorderFadeInMilliseconds"/>.</summary>
    public int ScreenGlowFadeInMilliseconds
    {
        get => _screenGlowFadeInMilliseconds;
        set => SetDefault(ref _screenGlowFadeInMilliseconds, Math.Clamp(value, 0, ScreenGlowLimits.MaxFadeInMilliseconds), nameof(ScreenGlowFadeInMilliseconds));
    }

    private int _screenGlowPatternSpeed = ScreenGlowLimits.DefaultPatternSpeed;

    /// <summary>A new skill's <see cref="WatchedSkill.BorderPatternSpeed"/>.</summary>
    public int ScreenGlowPatternSpeed
    {
        get => _screenGlowPatternSpeed;
        set => SetDefault(ref _screenGlowPatternSpeed, Math.Clamp(value, ScreenGlowLimits.MinPatternSpeed, ScreenGlowLimits.MaxPatternSpeed), nameof(ScreenGlowPatternSpeed));
    }

    private ScreenGlowOptions? _screenGlowSecond;

    /// <summary>A new skill's <see cref="WatchedSkill.BorderSecond"/>.</summary>
    public ScreenGlowOptions ScreenGlowSecond
    {
        get
        {
            if (_screenGlowSecond is null)
            {
                ScreenGlowSecond = new ScreenGlowOptions();
            }
            return _screenGlowSecond!;
        }
        set
        {
            _screenGlowSecond = value ?? new ScreenGlowOptions();
            _screenGlowSecond.PropertyChanged += (_, _) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(ScreenGlowSecond)));
        }
    }

    /// <summary>A new skill's <see cref="WatchedSkill.BorderMotionSpeed"/>.</summary>
    public int ScreenGlowMotionSpeed
    {
        get => _screenGlowMotionSpeed;
        set => SetDefault(ref _screenGlowMotionSpeed, Math.Clamp(value, WatchedSkill.MinBorderMotionSpeed, WatchedSkill.MaxBorderMotionSpeed), nameof(ScreenGlowMotionSpeed));
    }

    /// <summary>A new skill's <see cref="WatchedSkill.BorderCycles"/>.</summary>
    public int ScreenGlowCycles
    {
        get => _screenGlowCycles;
        set => SetDefault(ref _screenGlowCycles, Math.Clamp(value, 0, ScreenGlowLimits.MaxCycles), nameof(ScreenGlowCycles));
    }

    /// <summary>A new skill's <see cref="WatchedSkill.BorderAfter"/>.</summary>
    [JsonConverter(typeof(LenientEnumConverter<ScreenGlowAfter>))]
    public ScreenGlowAfter ScreenGlowAfter
    {
        get => _screenGlowAfter;
        set => SetDefault(ref _screenGlowAfter, Enum.IsDefined(value) ? value : ScreenGlowAfter.Steady, nameof(ScreenGlowAfter));
    }

    /// <summary>A new skill's <see cref="WatchedSkill.BorderInBurst"/>: its screen glow only during the burst.</summary>
    public bool ScreenGlowInBurst
    {
        get => _screenGlowInBurst;
        set => SetDefault(ref _screenGlowInBurst, value, nameof(ScreenGlowInBurst));
    }

    /// <summary>A new skill's <see cref="WatchedSkill.BorderInMiniBurst"/>: its screen glow only during the mini burst.</summary>
    public bool ScreenGlowInMiniBurst
    {
        get => _screenGlowInMiniBurst;
        set => SetDefault(ref _screenGlowInMiniBurst, value, nameof(ScreenGlowInMiniBurst));
    }

    /// <summary>A new skill's <see cref="WatchedSkill.BorderFadeMilliseconds"/>.</summary>
    public int ScreenGlowFadeMilliseconds
    {
        get => _screenGlowFadeMilliseconds;
        set => SetDefault(ref _screenGlowFadeMilliseconds, Math.Clamp(value, 0, WatchedSkill.MaxBorderFadeMilliseconds), nameof(ScreenGlowFadeMilliseconds));
    }

    /// <summary>Whether a new skill's screen glow fades; derived from <see cref="ScreenGlowFadeMilliseconds"/> (older files have only this).</summary>
    public bool ScreenGlowFade
    {
        get => _screenGlowFadeMilliseconds > 0;
        set
        {
            if (!value)
            {
                ScreenGlowFadeMilliseconds = 0;
            }
            else if (_screenGlowFadeMilliseconds == 0)
            {
                ScreenGlowFadeMilliseconds = WatchedSkill.DefaultBorderFadeMilliseconds;
            }
        }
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

    /// <summary>The colours last picked in the colour picker, newest first; shared by every skill and character.</summary>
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

    /// <summary>Puts a colour picked in the picker first among the recent ones.</summary>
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
    public const int MaxMiniBurstGapSeconds = 60;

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
    private readonly WatchedSkill _miniBurstReady = NewReadyCheck(MiniBurstReadyId, "Mini Burst");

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
            // The entries can't be renamed: settings saved before a name changed get today's.
            var name = mine.Name;
            mine.Restore(other);
            mine.Name = name;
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

    /// <summary>The chosen preset's watched skills alert only during boss fights (saved with the preset).</summary>
    [JsonIgnore]
    public bool SkillsOnlyInBossFights
    {
        get => _presets[ActivePreset].SkillsOnlyInBossFights;
        set
        {
            if (value != SkillsOnlyInBossFights)
            {
                _presets[ActivePreset].SkillsOnlyInBossFights = value;
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(SkillsOnlyInBossFights)));
                RaiseScreenGlowSwitch();
            }
        }
    }

    /// <summary>The chosen preset's burst and mini burst alert only during boss fights (saved with the preset).</summary>
    [JsonIgnore]
    public bool BurstOnlyInBossFights
    {
        get => _presets[ActivePreset].BurstOnlyInBossFights;
        set
        {
            if (value != BurstOnlyInBossFights)
            {
                _presets[ActivePreset].BurstOnlyInBossFights = value;
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(BurstOnlyInBossFights)));
            }
        }
    }

    /// <summary>
    /// The chosen preset's watched skills' screen glows show only during boss fights (saved with the preset); their
    /// banner, sound and icon glow still go off anywhere. <see cref="SkillsOnlyInBossFights"/> covers this too.
    /// </summary>
    [JsonIgnore]
    public bool ScreenGlowOnlyInBossFights
    {
        get => _presets[ActivePreset].ScreenGlowOnlyInBossFights;
        set
        {
            if (value != ScreenGlowOnlyInBossFights)
            {
                _presets[ActivePreset].ScreenGlowOnlyInBossFights = value;
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(ScreenGlowOnlyInBossFights)));
                RaiseScreenGlowSwitch();
            }
        }
    }

    /// <summary>The watched skills' screen glows wait for a boss fight: by their own switch or by the skills' one.</summary>
    [JsonIgnore]
    public bool ScreenGlowWaitsForBossFights => SkillsOnlyInBossFights || ScreenGlowOnlyInBossFights;

    /// <summary>
    /// The page's "Screen glow" box: shown ticked while the skills' switch is on (which covers screen glows too) and
    /// then not changeable; otherwise it is <see cref="ScreenGlowOnlyInBossFights"/>.
    /// </summary>
    [JsonIgnore]
    public bool ScreenGlowSwitch
    {
        get => ScreenGlowWaitsForBossFights;
        set
        {
            if (!SkillsOnlyInBossFights)
            {
                ScreenGlowOnlyInBossFights = value;
            }
        }
    }

    /// <summary>The "Screen glow" box can be changed: the skills' switch, which covers it, is off.</summary>
    [JsonIgnore]
    public bool ScreenGlowSwitchFree => !SkillsOnlyInBossFights;

    private void RaiseScreenGlowSwitch()
    {
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(ScreenGlowWaitsForBossFights)));
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(ScreenGlowSwitch)));
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(ScreenGlowSwitchFree)));
    }

    private void RaiseBossFightChoices()
    {
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(SkillsOnlyInBossFights)));
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(BurstOnlyInBossFights)));
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(ScreenGlowOnlyInBossFights)));
        RaiseScreenGlowSwitch();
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
        _presets.Add(new SkillPreset
        {
            Name = $"Preset {number}",
            SkillsOnlyInBossFights = SkillsOnlyInBossFights,
            BurstOnlyInBossFights = BurstOnlyInBossFights,
            ScreenGlowOnlyInBossFights = ScreenGlowOnlyInBossFights,
        });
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
        RaiseBossFightChoices();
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

    /// <summary>Goes up each time <see cref="CopyFrom"/> replaces everything, e.g. on a character switch. Not saved.</summary>
    [JsonIgnore]
    public int LoadCount { get; private set; }

    /// <summary>The watched skill with <paramref name="id"/>, or null.</summary>
    public WatchedSkill? Find(string id) =>
        _skills.FirstOrDefault(s => s.Id == id) ?? ReadyChecks.FirstOrDefault(s => s.Id == id);

    /// <summary>
    /// Adds a skill called <paramref name="name"/>. With <paramref name="startOff"/> (what "+ Add skill" and "+ Alt skill" use) its
    /// banner, sound, glow and screen glow all start off, so the player turns on what they want; the other options (sounds,
    /// colours, style, lengths, times) come from the defaults either way. Returns null when the list is full.
    /// </summary>
    public WatchedSkill? AddSkill(string? name, bool startOff = false)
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
            BorderColor = ScreenGlowColor,
            BorderOnSkipOnly = ScreenGlowOnSkipOnly,
            BorderIntensity = ScreenGlowIntensity,
            BorderMilliseconds = ScreenGlowMilliseconds,
            BorderPattern = ScreenGlowPattern,
            BorderMotion = ScreenGlowMotion,
            BorderMotionSpeed = ScreenGlowMotionSpeed,
            BorderCycles = ScreenGlowCycles,
            BorderAfter = ScreenGlowAfter,
            BorderRampMilliseconds = ScreenGlowRampMilliseconds,
            BorderBarPercent = ScreenGlowBarPercent,
            BorderRepeat = ScreenGlowRepeat,
            BorderCorners = ScreenGlowCorners,
            BorderSizePercent = ScreenGlowSizePercent,
            BorderSides = ScreenGlowSides,
            BorderSecond = ScreenGlowSecond.Clone(),
            BorderFadeMilliseconds = ScreenGlowFadeMilliseconds,
            BorderFadeInMilliseconds = ScreenGlowFadeInMilliseconds,
            BorderPatternSpeed = ScreenGlowPatternSpeed,
            BorderInBurst = ScreenGlowInBurst,
            BorderInMiniBurst = ScreenGlowInMiniBurst,
        };
        if (startOff)
        {
            skill.ShowBanner = false;
            skill.PlaySound = false;
            skill.Glow = false;
            skill.BorderGlow = false;
        }
        NextSkillNumber = number + 1;
        _skills.Add(skill);
        return skill;
    }

    /// <summary>The sound options of <paramref name="skill"/> back to their starting values (the on/off switch stays).</summary>
    public void ResetSound(WatchedSkill skill)
    {
        skill.SoundPath = null;
        skill.SoundVolume = SoundDefaults.Volume;
        skill.SoundLeads = [];
        skill.ReadySoundOff = false;
        skill.WarnSoundPath = null;
        skill.WarnSoundVolume = SoundDefaults.Volume;
        skill.TickSound = false;
        skill.TickSoundPath = null;
        skill.TickSoundVolume = SoundDefaults.Volume;
    }

    /// <summary>The banner options of <paramref name="skill"/> (the early warning times and countdown) back to none.</summary>
    public void ResetBanner(WatchedSkill skill)
    {
        skill.BannerLeads = [];
        skill.SilentLeads = [];
        skill.ReadyBannerOff = false;
        skill.CountdownSeconds = 0;
    }

    /// <summary>The screen glow options of <paramref name="skill"/> back to the defaults for all skills (the switch stays).</summary>
    public void ResetScreenGlow(WatchedSkill skill)
    {
        // The Burst and Mini burst don't follow the skills' screen glow defaults: they go back to the built-in look.
        var own = skill.IsReadyCheck ? new SkillNotifierSettings() : this;
        skill.BorderColor = own.ScreenGlowColor;
        skill.BorderOnSkipOnly = own.ScreenGlowOnSkipOnly;
        skill.BorderIntensity = own.ScreenGlowIntensity;
        skill.BorderMilliseconds = own.ScreenGlowMilliseconds;
        skill.BorderPattern = own.ScreenGlowPattern;
        skill.BorderMotion = own.ScreenGlowMotion;
        skill.BorderMotionSpeed = own.ScreenGlowMotionSpeed;
        skill.BorderCycles = own.ScreenGlowCycles;
        skill.BorderAfter = own.ScreenGlowAfter;
        skill.BorderRampMilliseconds = own.ScreenGlowRampMilliseconds;
        skill.BorderBarPercent = own.ScreenGlowBarPercent;
        skill.BorderRepeat = own.ScreenGlowRepeat;
        skill.BorderCorners = own.ScreenGlowCorners;
        skill.BorderSizePercent = own.ScreenGlowSizePercent;
        skill.BorderSides = own.ScreenGlowSides;
        skill.BorderSecond.CopyFrom(own.ScreenGlowSecond);
        skill.BorderFadeMilliseconds = own.ScreenGlowFadeMilliseconds;
        skill.BorderFadeInMilliseconds = own.ScreenGlowFadeInMilliseconds;
        skill.BorderPatternSpeed = own.ScreenGlowPatternSpeed;
        skill.BorderInBurst = own.ScreenGlowInBurst;
        skill.BorderInMiniBurst = own.ScreenGlowInMiniBurst;
        skill.BorderLeadSeconds = 0;
    }

    /// <summary>Most skills one slot holds: the skill and one alternative look of it.</summary>
    public const int MaxLooksPerSlot = 2;

    /// <summary>The main skill <paramref name="skill"/> is the alternative look of, or null if it isn't one.</summary>
    public WatchedSkill? MainOf(WatchedSkill skill) =>
        skill.AlternativeOf is { } id ? _skills.FirstOrDefault(s => s.Id == id && s != skill && !s.IsAlternative) : null;

    /// <summary>The alternative look of <paramref name="skill"/>, or null.</summary>
    public WatchedSkill? AlternativeLookOf(WatchedSkill skill) =>
        skill.IsAlternative ? null : _skills.FirstOrDefault(s => s.AlternativeOf == skill.Id && s != skill);

    /// <summary>The other skill on the same slot as <paramref name="skill"/> (its main skill, or its alternative look), or null.</summary>
    public WatchedSkill? SiblingOf(WatchedSkill skill) => MainOf(skill) ?? AlternativeLookOf(skill);

    /// <summary>
    /// The skill on <paramref name="slot"/> that can take an alternative look (a main skill with none yet), other than
    /// <paramref name="except"/> (which may be its alternative look already, that stays on it); null if the slot is empty or
    /// full, or holds a burst entry.
    /// </summary>
    public WatchedSkill? OpenToAlternative(QuickslotSlot slot, WatchedSkill? except = null)
    {
        if (ReadyChecks.Any(r => r != except && r.Slot == slot))
        {
            return null;
        }
        var here = _skills.Where(s => s != except && s.Slot == slot).ToList();
        return here is [{ IsAlternative: false } main] && (AlternativeLookOf(main) is null || AlternativeLookOf(main) == except) ? main : null;
    }

    /// <summary>
    /// Stops watching <paramref name="skill"/>. Returns false if it wasn't watched. An alternative look of it becomes a
    /// skill of its own on the slot (the slot keeps alerting).
    /// </summary>
    public bool RemoveSkill(WatchedSkill skill)
    {
        var alternative = AlternativeLookOf(skill);
        if (!_skills.Remove(skill))
        {
            return false;
        }
        if (alternative is not null)
        {
            alternative.AlternativeOf = null;
        }
        return true;
    }

    /// <summary>Copies everything from <paramref name="other"/> (e.g. the saved settings), raising change notifications.</summary>
    public void CopyFrom(SkillNotifierSettings other)
    {
        ArgumentNullException.ThrowIfNull(other);
        IsLoading = true;
        LoadCount++;
        NextSkillNumber = other.NextSkillNumber;
        RecentColors = [.. other.RecentColors];
        GlowColor = other.GlowColor;
        GlowOnSkipOnly = other.GlowOnSkipOnly;
        ScreenGlowColor = other.ScreenGlowColor;
        ScreenGlowOnSkipOnly = other.ScreenGlowOnSkipOnly;
        ScreenGlowIntensity = other.ScreenGlowIntensity;
        ScreenGlowMilliseconds = other.ScreenGlowMilliseconds;
        ScreenGlowPattern = other.ScreenGlowPattern;
        ScreenGlowMotion = other.ScreenGlowMotion;
        ScreenGlowMotionSpeed = other.ScreenGlowMotionSpeed;
        ScreenGlowCycles = other.ScreenGlowCycles;
        ScreenGlowAfter = other.ScreenGlowAfter;
        ScreenGlowRampMilliseconds = other.ScreenGlowRampMilliseconds;
        ScreenGlowBarPercent = other.ScreenGlowBarPercent;
        ScreenGlowRepeat = other.ScreenGlowRepeat;
        ScreenGlowCorners = other.ScreenGlowCorners;
        ScreenGlowSizePercent = other.ScreenGlowSizePercent;
        ScreenGlowSides = other.ScreenGlowSides;
        ScreenGlowSecond.CopyFrom(other.ScreenGlowSecond);
        ScreenGlowFadeMilliseconds = other.ScreenGlowFadeMilliseconds;
        ScreenGlowFadeInMilliseconds = other.ScreenGlowFadeInMilliseconds;
        ScreenGlowPatternSpeed = other.ScreenGlowPatternSpeed;
        ScreenGlowInBurst = other.ScreenGlowInBurst;
        ScreenGlowInMiniBurst = other.ScreenGlowInMiniBurst;
        Burst = other.Burst;
        MiniBurst = other.MiniBurst;
        BurstReady = other.BurstReady;
        MiniBurstReady = other.MiniBurstReady;
        MiniBurstGapSeconds = other.MiniBurstGapSeconds;
        Presets = other.Presets.Select(p => new SkillPreset
        {
            Name = p.Name,
            Skills = p.Skills.Select(Copy).ToList(),
            SkillsOnlyInBossFights = p.SkillsOnlyInBossFights,
            BurstOnlyInBossFights = p.BurstOnlyInBossFights,
            ScreenGlowOnlyInBossFights = p.ScreenGlowOnlyInBossFights,
        }).ToList();
        ActivePreset = other.ActivePreset;
        Replace(other.Skills.Select(Copy).ToList());
        IsLoading = false;
        RaiseSkillsChanged(); // again, now that everything is in place
        RaiseBossFightChoices();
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
        // An alternative look needs a main skill that is none itself and has no other; else it stands on its own.
        var taken = new HashSet<string>(StringComparer.Ordinal);
        foreach (var look in cleaned.Where(s => s.AlternativeOf is not null))
        {
            var main = cleaned.FirstOrDefault(s => s.Id == look.AlternativeOf);
            if (main is null || main == look || main.AlternativeOf is not null || IsReadyCheckId(main.Id) || !taken.Add(main.Id))
            {
                look.AlternativeOf = null;
            }
            else
            {
                look.Slot = main.Slot;
            }
        }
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
        if (e.PropertyName == nameof(WatchedSkill.Slot) && sender is WatchedSkill { IsAlternative: false } main
            && AlternativeLookOf(main) is { } look && look.Slot != main.Slot)
        {
            look.Slot = main.Slot; // the alternative look is on its main skill's slot
        }
        if (e.PropertyName is not (nameof(WatchedSkill.IsCalibrated) or nameof(WatchedSkill.Status)))
        {
            RaiseSkillsChanged();
        }
    }

    private void RaiseSkillsChanged() => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Skills)));
}

/// <summary>What the module section keeps when skills are per character: the values every character shares.</summary>
public sealed class SkillNotifierSharedSettings : System.Text.Json.Serialization.IJsonOnDeserialized
{
    public int NextSkillNumber { get; set; } = 1;

    public List<string> RecentColors { get; set; } = [];

    public string GlowColor { get; set; } = AlertColor.DefaultGlow.ToHex();

    public bool GlowOnSkipOnly { get; set; }

    public string ScreenGlowColor { get; set; } = AlertColor.DefaultGlow.ToHex();

    public bool ScreenGlowOnSkipOnly { get; set; } = true;

    public double ScreenGlowIntensity { get; set; } = WatchedSkill.DefaultBorderIntensity;

    public int ScreenGlowMilliseconds { get; set; } = WatchedSkill.DefaultBorderMilliseconds;

    [JsonConverter(typeof(LenientEnumConverter<ScreenGlowPattern>))]
    public ScreenGlowPattern ScreenGlowPattern { get; set; }

    [JsonConverter(typeof(LenientEnumConverter<ScreenGlowMotion>))]
    public ScreenGlowMotion ScreenGlowMotion { get; set; }

    public int ScreenGlowMotionSpeed { get; set; } = WatchedSkill.DefaultBorderMotionSpeed;

    public int ScreenGlowCycles { get; set; }

    [JsonConverter(typeof(LenientEnumConverter<ScreenGlowAfter>))]
    public ScreenGlowAfter ScreenGlowAfter { get; set; }

    public int ScreenGlowRampMilliseconds { get; set; } = WatchedSkill.DefaultBorderRampMilliseconds;

    public int ScreenGlowBarPercent { get; set; } = ScreenGlowLimits.DefaultBarPercent;

    public bool ScreenGlowRepeat { get; set; }
    public int ScreenGlowCorners { get; set; } = (int)ScreenCorners.All;
    public int ScreenGlowSizePercent { get; set; } = ScreenGlowLimits.DefaultSizePercent;
    public int ScreenGlowSides { get; set; } = (int)ScreenSides.All;

    public ScreenGlowOptions ScreenGlowSecond { get; set; } = new();

    public int ScreenGlowFadeInMilliseconds { get; set; } = ScreenGlowLimits.DefaultFadeInMilliseconds;

    public int ScreenGlowPatternSpeed { get; set; } = ScreenGlowLimits.DefaultPatternSpeed;

    // Older files had "Set time" / "Until used" with an "At most" limit; one "Max duration" now (ScreenGlowMilliseconds).
    public bool ScreenGlowUntilUsed { get; set; }

    public bool ScreenGlowInBurst { get; set; }

    public bool ScreenGlowInMiniBurst { get; set; }

    public int ScreenGlowUntilUsedSeconds { get; set; }

    void System.Text.Json.Serialization.IJsonOnDeserialized.OnDeserialized()
    {
        if (ScreenGlowUntilUsed && ScreenGlowUntilUsedSeconds > 0)
        {
            ScreenGlowMilliseconds = Math.Min(ScreenGlowUntilUsedSeconds * 1000, WatchedSkill.MaxBorderMilliseconds);
        }
        ScreenGlowUntilUsed = false;
        ScreenGlowUntilUsedSeconds = 0;
    }

    public int ScreenGlowFadeMilliseconds { get; set; } = WatchedSkill.DefaultBorderFadeMilliseconds;

    /// <summary>Older files: fade on or off.</summary>
    public bool ScreenGlowFade
    {
        get => ScreenGlowFadeMilliseconds > 0;
        set
        {
            if (!value)
            {
                ScreenGlowFadeMilliseconds = 0;
            }
        }
    }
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
        SkillNotifierSettings.NewReadyCheck(SkillNotifierSettings.MiniBurstReadyId, "Mini Burst");
}
