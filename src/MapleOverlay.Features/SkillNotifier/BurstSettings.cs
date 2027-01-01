using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Text.Json.Serialization;
using MapleOverlay.Core;
using MapleOverlay.Core.Alerts;
using MapleOverlay.Features.Common;

namespace MapleOverlay.Features.SkillNotifier;

/// <summary>What ends a burst.</summary>
public enum BurstLength
{
    /// <summary>Its buff icon going from the buff bar.</summary>
    WhileShown,

    /// <summary><see cref="BurstSettings.Seconds"/> after it started.</summary>
    Timer,
}

/// <summary>How the app tells a burst has started.</summary>
public enum BurstSource
{
    /// <summary>By the burst's buff icon in the buff bar.</summary>
    BuffIcon,

    /// <summary>When the burst's own button is used (the Burst or Mini burst entry's slot goes on cooldown).</summary>
    Slot,
}

/// <summary>One of the two burst windows (burst and mini burst) a screen border can be limited to.</summary>
public sealed class BurstSettings : INotifyPropertyChanged
{
    public const int MinSeconds = 5;
    public const int MaxSeconds = 60;
    public const int DefaultSeconds = 30;
    public const int DefaultMiniSeconds = 15;

    private BurstLength _lasts = BurstLength.Timer;
    private int _seconds = DefaultSeconds;
    private BurstSource _source = BurstSource.Slot;

    public event PropertyChangedEventHandler? PropertyChanged;

    /// <summary>What ends it, whatever started it.</summary>
    [JsonPropertyName("ends")]
    [JsonConverter(typeof(LenientEnumConverter<BurstLength>))]
    public BurstLength Lasts
    {
        get => _lasts;
        set => Set(ref _lasts, Enum.IsDefined(value) ? value : BurstLength.WhileShown);
    }

    /// <summary>
    /// What starts it: the burst's own button being used (default) or its buff icon. The button is the Burst or Mini burst
    /// entry's slot, which has to be picked; its alerts may be off.
    /// </summary>
    [JsonPropertyName("startsWith")]
    [JsonConverter(typeof(LenientEnumConverter<BurstSource>))]
    public BurstSource Source
    {
        get => _source;
        set => Set(ref _source, Enum.IsDefined(value) ? value : BurstSource.BuffIcon);
    }

    /// <summary>
    /// How long a <see cref="BurstLength.Timer"/> burst lasts; also how long one started by its button goes on when its icon,
    /// which should end it, is never seen.
    /// </summary>
    public int Seconds
    {
        get => _seconds;
        set => Set(ref _seconds, Math.Clamp(value, MinSeconds, MaxSeconds));
    }

    /// <summary>Whether its buff icon has to be calibrated.</summary>
    [JsonIgnore]
    public bool UsesIcon => Source == BurstSource.BuffIcon || Lasts == BurstLength.WhileShown;

    /// <summary>Whether <see cref="Seconds"/> counts for anything.</summary>
    [JsonIgnore]
    public bool UsesSeconds => Source == BurstSource.Slot || Lasts == BurstLength.Timer;

    /// <summary>Older files: what told the burst. With the button it always lasted a set time. Null once read.</summary>
    [JsonPropertyName("source")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    [JsonConverter(typeof(LenientEnumConverter<BurstSource>))]
    public BurstSource? OlderSource { get; set; }

    /// <summary>Older files: how long a burst told by its icon lasted. Null once read.</summary>
    [JsonPropertyName("lasts")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    [JsonConverter(typeof(LenientEnumConverter<BurstLength>))]
    public BurstLength? OlderLasts { get; set; }

    /// <summary>
    /// Takes over what an older file said, if this came from one: a setup that worked goes on as it was. One told by an icon
    /// that was never calibrated never worked, so it gets today's defaults.
    /// </summary>
    /// <returns>Whether there was anything to take over.</returns>
    internal bool TakeOlder(Func<bool> iconCalibrated, int defaultSeconds)
    {
        if (OlderSource is null && OlderLasts is null)
        {
            return false;
        }
        var (source, lasts) = (OlderSource ?? BurstSource.BuffIcon, OlderLasts ?? BurstLength.WhileShown);
        (OlderSource, OlderLasts) = (null, null);
        if (source == BurstSource.Slot)
        {
            (Source, Lasts) = (source, BurstLength.Timer);
        }
        else if (iconCalibrated())
        {
            (Source, Lasts) = (source, lasts);
        }
        else
        {
            (Source, Lasts, Seconds) = (BurstSource.Slot, BurstLength.Timer, defaultSeconds);
        }
        return true;
    }

    internal void CopyFrom(BurstSettings? other)
    {
        if (other is not null)
        {
            (OlderSource, OlderLasts) = (other.OlderSource, other.OlderLasts);
            (Lasts, Seconds, Source) = (other.Lasts, other.Seconds, other.Source);
        }
    }

    /// <summary>The calibration icon id of the picture shown for the Burst or Mini burst entry: each character has its own.</summary>
    public static string PictureId(ICharacterData? character, bool mini) => IconId(character, mini) + "-picture";

    /// <summary>The calibration icon id of the burst buff: each character has its own.</summary>
    public static string IconId(ICharacterData? character, bool mini) => IconIdFor(character?.Id, mini);

    /// <inheritdoc cref="IconId(ICharacterData?, bool)"/>
    public static string IconIdFor(string? characterId, bool mini)
    {
        var name = mini ? BurstCooldowns.MiniBurstBuff : BurstCooldowns.BurstBuff;
        var id = new string((characterId ?? "").Where(c => char.IsAsciiLetterOrDigit(c) || c == '-').ToArray());
        return id.Length == 0 ? name : $"{name}-{id}";
    }

    private void Set<T>(ref T field, T value, [CallerMemberName] string? name = null)
    {
        if (!EqualityComparer<T>.Default.Equals(field, value))
        {
            field = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
        }
    }
}
