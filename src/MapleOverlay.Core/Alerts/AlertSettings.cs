using System.Text.Json;
using System.Text.Json.Serialization;

namespace MapleOverlay.Core.Alerts;

/// <summary>Where the banner sits inside the game window.</summary>
public enum BannerPlacement
{
    TopLeft,
    TopCenter,
    TopRight,
    MiddleLeft,
    Center,
    MiddleRight,
    BottomLeft,
    BottomCenter,
    BottomRight,

    /// <summary>
    /// Where the player dragged the banner in edit-layout mode (the position is kept in the App's overlay layout).
    /// Without a saved position it behaves like <see cref="AboveCenter"/>. Added after the nine so saved numbers keep their
    /// meaning.
    /// </summary>
    Custom,

    /// <summary>Centred, a little above the middle of the game window: the default.</summary>
    AboveCenter,

    /// <summary>Centred, a little below the middle.</summary>
    BelowCenter,
}

/// <summary>Reads <see cref="BannerPlacement"/> leniently: an unknown value loads as <see cref="BannerPlacement.AboveCenter"/>, the default.</summary>
public sealed class LenientBannerPlacementConverter() : LenientEnumConverter<BannerPlacement>(BannerPlacement.AboveCenter);

/// <summary>
/// One banner source's own settings on the Banners page (Summons, Burst and Mini burst, Boss bind, Damage Graph; the Skill notifier's are the
/// flat <see cref="AlertSettings.BannerPlacement"/>, <see cref="AlertSettings.BannerSeconds"/>,
/// <see cref="AlertSettings.BannerCombine"/> and <see cref="AlertSettings.BannerRepeat"/>). Size and the dragged spot
/// are kept per banner in the overlay layout.
/// </summary>
public sealed class BannerSourceSettings
{
    private double _seconds = 1.5;
    private BannerCombine _combine = BannerCombine.Stacked;

    /// <summary>
    /// A preset spot, or <see cref="BannerPlacement.Custom"/> for the dragged one. Null (nothing picked yet): the dragged spot
    /// if there is one, otherwise the source's own starting spot.
    /// </summary>
    [JsonConverter(typeof(LenientNullablePlacementConverter))]
    public BannerPlacement? Placement { get; set; }

    /// <summary>How long a banner of this source stays, 0.1-5 s.</summary>
    public double Seconds
    {
        get => _seconds;
        set => _seconds = double.IsFinite(value)
            ? Math.Round(Math.Clamp(value, AlertSettings.MinBannerSeconds, AlertSettings.MaxBannerSeconds), 1)
            : _seconds;
    }

    /// <summary>How banners of this source share the spot when several show.</summary>
    [JsonConverter(typeof(LenientBannerCombineConverter))]
    public BannerCombine Combine
    {
        get => _combine;
        set => _combine = Enum.IsDefined(value) ? value : BannerCombine.Stacked;
    }

    private int _opacity = AlertSettings.MaxBannerOpacity;

    /// <summary>How solid the whole banner is, in percent, 20-100.</summary>
    public int Opacity
    {
        get => _opacity;
        set => _opacity = AlertSettings.ClampBannerOpacity(value);
    }

    /// <summary>The banner's colour as <c>#RRGGBB</c>; null for the usual dark one.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Color { get; set; }

    /// <summary>How the banner is drawn; only saved once it isn't the usual one.</summary>
    [JsonConverter(typeof(LenientBannerStyleConverter)), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public BannerStyle Style { get; set; }

    /// <summary>The banner appears at once in its full look, without its entry animation; only saved once it is on.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool SkipEntry { get; set; }

    public BannerSourceSettings Copy() => new() { Placement = Placement, Seconds = Seconds, Combine = Combine, Color = Color, Style = Style, SkipEntry = SkipEntry, Opacity = Opacity };
}

/// <summary>Reads a nullable <see cref="BannerPlacement"/> leniently: anything that isn't a known placement loads as null.</summary>
public sealed class LenientNullablePlacementConverter : JsonConverter<BannerPlacement?>
{
    public override BannerPlacement? Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        switch (reader.TokenType)
        {
            case JsonTokenType.String when Enum.TryParse<BannerPlacement>(reader.GetString(), ignoreCase: true, out var named)
                                           && Enum.IsDefined(named) && !int.TryParse(reader.GetString(), out _):
                return named;
            case JsonTokenType.Number when reader.TryGetInt32(out var number) && Enum.IsDefined((BannerPlacement)number):
                return (BannerPlacement)number;
            case JsonTokenType.StartObject or JsonTokenType.StartArray:
                reader.Skip();
                return null;
            default:
                return null;
        }
    }

    public override void Write(Utf8JsonWriter writer, BannerPlacement? value, JsonSerializerOptions options)
    {
        if (value is { } v)
        {
            writer.WriteStringValue(v.ToString());
        }
        else
        {
            writer.WriteNullValue();
        }
    }
}

/// <summary>
/// The user's alert look and sound, stored in the global settings section <see cref="SectionKey"/>.
/// Numeric values are clamped to their range when set, so a hand-edited file can't break the alerts.
/// </summary>
public sealed class AlertSettings
{
    public const string SectionKey = "alerts";

    private double _bannerSeconds = 1.5;
    private int _flashMilliseconds = DefaultFlashMilliseconds;
    private double _flashIntensity = 0.7;
    private int _glowStopFadeMilliseconds = DefaultGlowStopFadeMilliseconds;
    private int _glowSpeedPercent = DefaultGlowSpeedPercent;
    private double _volume = SoundDefaults.Volume;
    private GlowStyle _glowStyle = GlowStyle.SoftGlow;
    private BannerCombine _bannerCombine = BannerCombine.Stacked;
    private BannerRepeat _bannerRepeat = BannerRepeat.Counter;
    private BannerCombine _burstBannerCombine = BannerCombine.Stacked;

    [JsonConverter(typeof(LenientBannerPlacementConverter))]
    public BannerPlacement BannerPlacement { get; set; } = BannerPlacement.AboveCenter;

    /// <summary>
    /// How banners for different skills share the spot: stacked (default), overlapping a little, or each new one on
    /// top replacing the one before. Unknown values in the file load as <see cref="BannerCombine.Stacked"/>.
    /// </summary>
    [JsonConverter(typeof(LenientBannerCombineConverter))]
    public BannerCombine BannerCombine
    {
        get => _bannerCombine;
        set => _bannerCombine = Enum.IsDefined(value) ? value : BannerCombine.Stacked;
    }

    /// <summary>
    /// What a skill's banner does when the same skill is ready again while it still shows: a sideways-offset copy over
    /// it, a "2x"/"3x" counter (default), or replace it. Unknown values load as <see cref="BannerRepeat.SidewaysOverlap"/>.
    /// </summary>
    [JsonConverter(typeof(LenientBannerRepeatConverter))]
    public BannerRepeat BannerRepeat
    {
        get => _bannerRepeat;
        set => _bannerRepeat = Enum.IsDefined(value) ? value : BannerRepeat.SidewaysOverlap;
    }

    /// <summary>
    /// The same as <see cref="BannerCombine"/> for the Burst and Mini burst banner, which behaves on its own: by default
    /// each new one takes the spot (one banner at a time).
    /// </summary>
    [JsonConverter(typeof(LenientBannerCombineConverter))]
    public BannerCombine BurstBannerCombine
    {
        get => _burstBannerCombine;
        set => _burstBannerCombine = Enum.IsDefined(value) ? value : BannerCombine.OnTop;
    }

    /// <summary>The faintest a banner can be, in percent: it is still seen.</summary>
    public const int MinBannerOpacity = 20;
    public const int MaxBannerOpacity = 100;

    internal static int ClampBannerOpacity(int value) => Math.Clamp(value, MinBannerOpacity, MaxBannerOpacity);

    private int _bannerOpacity = MaxBannerOpacity;

    /// <summary>The skill banner's opacity, like <see cref="BannerSourceSettings.Opacity"/>.</summary>
    public int BannerOpacity
    {
        get => _bannerOpacity;
        set => _bannerOpacity = ClampBannerOpacity(value);
    }

    private BannerCombine _combinedBanners = BannerCombine.Stacked;

    /// <summary>How banners of different sources that the player combined into one spot share it.</summary>
    [JsonConverter(typeof(LenientBannerCombineConverter))]
    public BannerCombine CombinedBanners
    {
        get => _combinedBanners;
        set => _combinedBanners = Enum.IsDefined(value) ? value : BannerCombine.Stacked;
    }

    private BannerSourceSettings? _summonBanner;
    private BannerSourceSettings? _burstBanner;

    /// <summary>
    /// The summon banner's own settings. Until the first load saves them (<see cref="SplitBannerSources"/>) they are
    /// worked out from the values every banner used to share, so nothing is lost.
    /// </summary>
    [JsonIgnore]
    public BannerSourceSettings SummonBanner
    {
        get => _summonBanner ?? new BannerSourceSettings { Seconds = BannerSeconds, Combine = BannerCombine.Stacked };
        set => _summonBanner = value;
    }

    /// <summary>The Burst and Mini burst banner's own settings; its combine starts from <see cref="BurstBannerCombine"/>.</summary>
    [JsonIgnore]
    public BannerSourceSettings BurstBanner
    {
        get => _burstBanner ?? new BannerSourceSettings { Seconds = BannerSeconds, Combine = BurstBannerCombine };
        set => _burstBanner = value;
    }

    private BannerSourceSettings? _bossBindBanner;

    /// <summary>
    /// The Boss bind banner's own settings: 1.5 s, and each new one takes the spot (the countdown replaces itself). Nothing is
    /// saved until the player changes something on its card, so the defaults stay the defaults.
    /// </summary>
    [JsonIgnore]
    public BannerSourceSettings BossBindBanner
    {
        get => _bossBindBanner ?? new BannerSourceSettings { Combine = BannerCombine.OnTop };
        set => _bossBindBanner = value;
    }

    /// <summary>What is saved for the Boss bind banner (null until the player changes it).</summary>
    [JsonPropertyName("bossBindBanner"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public BannerSourceSettings? SavedBossBindBanner
    {
        get => _bossBindBanner;
        set => _bossBindBanner = value;
    }

    private BannerSourceSettings? _fightBanner;

    /// <summary>The settings of the note that a fight is being recorded; like <see cref="BossBindBanner"/>, saved once changed.</summary>
    [JsonIgnore]
    public BannerSourceSettings FightBanner
    {
        get => _fightBanner ?? new BannerSourceSettings { Combine = BannerCombine.OnTop };
        set => _fightBanner = value;
    }

    /// <summary>What is saved for the fight banner (null until the player changes it).</summary>
    [JsonPropertyName("fightBanner"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public BannerSourceSettings? SavedFightBanner
    {
        get => _fightBanner;
        set => _fightBanner = value;
    }

    /// <summary>What is saved for the summon banner (null until split), so saving never writes made-up starting values.</summary>
    [JsonPropertyName("summonBanner"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public BannerSourceSettings? SavedSummonBanner
    {
        get => _summonBanner;
        set => _summonBanner = value;
    }

    /// <summary>What is saved for the Burst and Mini burst banner (null until split).</summary>
    [JsonPropertyName("burstBanner"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public BannerSourceSettings? SavedBurstBanner
    {
        get => _burstBanner;
        set => _burstBanner = value;
    }

    /// <summary>
    /// First load after banners got settings per source: the summon and the Burst and Mini burst banners start from what
    /// they used to share with the skill banner. Returns true if something was filled in (so it should be saved).
    /// </summary>
    public bool SplitBannerSources()
    {
        var changed = false;
        if (_summonBanner is null)
        {
            _summonBanner = SummonBanner;
            changed = true;
        }
        if (_burstBanner is null)
        {
            _burstBanner = BurstBanner;
            changed = true;
        }
        return changed;
    }

    /// <summary>The skill banner's colour, like <see cref="BannerSourceSettings.Color"/>.</summary>
    [JsonPropertyName("bannerColor"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? BannerColor { get; set; }

    /// <summary>The skill banner's style, like <see cref="BannerSourceSettings.Style"/>.</summary>
    [JsonConverter(typeof(LenientBannerStyleConverter)), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public BannerStyle BannerStyle { get; set; }

    /// <summary>The skill banner appears without its entry animation, like <see cref="BannerSourceSettings.SkipEntry"/>.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool BannerSkipEntry { get; set; }

    /// <summary>How long the banner stays, 0.1-5 s.</summary>
    public double BannerSeconds
    {
        get => _bannerSeconds;
        set => _bannerSeconds = double.IsFinite(value)
            ? Math.Round(Math.Clamp(value, MinBannerSeconds, MaxBannerSeconds), 1)
            : _bannerSeconds;
    }

    public const double MinBannerSeconds = 0.1;
    public const double MaxBannerSeconds = 5;

    /// <summary>The glow's max duration is set in steps of this, a tenth of a second (its slider starts at one step; saved shorter lengths still load).</summary>
    public const int GlowDurationStepMilliseconds = 100;
    public const int MinFlashMilliseconds = 100;
    public const int MaxFlashMilliseconds = 30000;
    public const int DefaultFlashMilliseconds = 10000;

    /// <summary>
    /// Total length of the glow alert (<see cref="IFlashService"/>), 100-30000 ms, default 10000: it holds near full
    /// strength and fades out over its last ~450 ms. Saved files keep their value (clamped).
    /// </summary>
    public int FlashMilliseconds
    {
        get => _flashMilliseconds;
        set => _flashMilliseconds = Math.Clamp(value, MinFlashMilliseconds, MaxFlashMilliseconds);
    }

    public const int MinGlowSpeedPercent = 25;
    public const int MaxGlowSpeedPercent = 300;
    public const int DefaultGlowSpeedPercent = 100;

    /// <summary>How fast the moving glow styles go (the brackets, rings, sparks, shine, orbit and pulses), in percent of normal, 25-300; the soft glow does not move.</summary>
    public int GlowSpeedPercent
    {
        get => _glowSpeedPercent;
        set => _glowSpeedPercent = Math.Clamp(value, MinGlowSpeedPercent, MaxGlowSpeedPercent);
    }

    public const int MaxGlowStopFadeMilliseconds = 1000;
    public const int DefaultGlowStopFadeMilliseconds = 200;

    /// <summary>
    /// How long a glow takes to fade when it is stopped early (the skill was used, focus lost, detection paused...),
    /// 0 (at once) to 1000 ms, default 200. Not the glow's normal end fade, and not the banners' fade. Seeing that a
    /// skill was used takes a couple of captured frames on top of this.
    /// </summary>
    public int GlowStopFadeMilliseconds
    {
        get => _glowStopFadeMilliseconds;
        set => _glowStopFadeMilliseconds = Math.Clamp(value, 0, MaxGlowStopFadeMilliseconds);
    }

    /// <summary>
    /// How glows look unless the caller picks a style (e.g. a skill's own choice). Unknown values in the file load
    /// as <see cref="GlowStyle.SoftGlow"/>, the default.
    /// </summary>
    [JsonConverter(typeof(LenientGlowStyleConverter))]
    public GlowStyle GlowStyle
    {
        get => _glowStyle;
        set => _glowStyle = Enum.IsDefined(value) ? value : GlowStyle.SoftGlow;
    }

    /// <summary>Peak opacity of the glow alert, 0.1-1.</summary>
    public double FlashIntensity
    {
        get => _flashIntensity;
        set => _flashIntensity = ClampUnit(value, 0.1, 0.6);
    }

    /// <summary>Sound volume, 0 (silent) to 1.</summary>
    public double Volume
    {
        get => _volume;
        set => _volume = ClampUnit(value, 0, SoundDefaults.Volume);
    }

    /// <summary>A .wav or .mp3 to play instead of the bundled sound. Empty or missing file: the default plays.</summary>
    public string? CustomSoundPath { get; set; }

    private static double ClampUnit(double value, double min, double fallback) =>
        double.IsFinite(value) ? Math.Clamp(value, min, 1) : fallback;
}
