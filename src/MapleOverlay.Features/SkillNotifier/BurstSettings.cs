using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Text.Json.Serialization;
using MapleOverlay.Core;
using MapleOverlay.Core.Alerts;
using MapleOverlay.Features.Common;

namespace MapleOverlay.Features.SkillNotifier;

/// <summary>How long a burst lasts, told by its buff icon.</summary>
public enum BurstLength
{
    /// <summary>While the buff shows.</summary>
    WhileShown,

    /// <summary><see cref="BurstSettings.Seconds"/> from when the buff is first seen.</summary>
    Timer,
}

/// <summary>How the app tells a burst has started.</summary>
public enum BurstSource
{
    /// <summary>By the burst's buff icon in the buff bar.</summary>
    BuffIcon,

    /// <summary>When the burst's own button is used (the Burst or Mini burst entry's slot goes on cooldown), for a set time.</summary>
    Slot,
}

/// <summary>One of the two burst windows (burst and mini burst) a screen border can be limited to.</summary>
public sealed class BurstSettings : INotifyPropertyChanged
{
    public const int MinSeconds = 5;
    public const int MaxSeconds = 60;
    public const int DefaultSeconds = 30;
    public const int DefaultMiniSeconds = 20;

    private BurstLength _lasts = BurstLength.WhileShown;
    private int _seconds = DefaultSeconds;
    private BurstSource _source = BurstSource.BuffIcon;

    public event PropertyChangedEventHandler? PropertyChanged;

    [JsonConverter(typeof(LenientEnumConverter<BurstLength>))]
    public BurstLength Lasts
    {
        get => _lasts;
        set => Set(ref _lasts, Enum.IsDefined(value) ? value : BurstLength.WhileShown);
    }

    /// <summary>
    /// Told by the buff icon (default) or by the burst's own button being used: then it lasts <see cref="Seconds"/> from
    /// the use. The button is the Burst or Mini burst entry's slot, which has to be picked and on.
    /// </summary>
    [JsonConverter(typeof(LenientEnumConverter<BurstSource>))]
    public BurstSource Source
    {
        get => _source;
        set => Set(ref _source, Enum.IsDefined(value) ? value : BurstSource.BuffIcon);
    }

    /// <summary>How long a <see cref="BurstLength.Timer"/> or <see cref="BurstSource.Slot"/> burst lasts.</summary>
    public int Seconds
    {
        get => _seconds;
        set => Set(ref _seconds, Math.Clamp(value, MinSeconds, MaxSeconds));
    }

    internal void CopyFrom(BurstSettings? other)
    {
        if (other is not null)
        {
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
