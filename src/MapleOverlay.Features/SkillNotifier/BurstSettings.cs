using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Text.Json.Serialization;
using MapleOverlay.Core;

namespace MapleOverlay.Features.SkillNotifier;

/// <summary>How long a burst lasts, told by its buff icon.</summary>
public enum BurstLength
{
    /// <summary>While the buff shows.</summary>
    WhileShown,

    /// <summary><see cref="BurstSettings.Seconds"/> from when the buff is first seen.</summary>
    Timer,
}

/// <summary>One of the two burst windows (burst and mini burst) a screen border can be limited to.</summary>
public sealed class BurstSettings : INotifyPropertyChanged
{
    public const int MinSeconds = 5;
    public const int MaxSeconds = 120;
    public const int DefaultSeconds = 30;
    public const int DefaultMiniSeconds = 20;

    private BurstLength _lasts = BurstLength.WhileShown;
    private int _seconds = DefaultSeconds;

    public event PropertyChangedEventHandler? PropertyChanged;

    [JsonConverter(typeof(JsonStringEnumConverter))]
    public BurstLength Lasts
    {
        get => _lasts;
        set => Set(ref _lasts, Enum.IsDefined(value) ? value : BurstLength.WhileShown);
    }

    /// <summary>How long a <see cref="BurstLength.Timer"/> burst lasts.</summary>
    public int Seconds
    {
        get => _seconds;
        set => Set(ref _seconds, Math.Clamp(value, MinSeconds, MaxSeconds));
    }

    internal void CopyFrom(BurstSettings? other)
    {
        if (other is not null)
        {
            (Lasts, Seconds) = (other.Lasts, other.Seconds);
        }
    }

    /// <summary>The calibration icon id of the burst buff: each character has its own.</summary>
    public static string IconId(ICharacterData? character, bool mini)
    {
        var name = mini ? "skill-notifier-miniburst" : "skill-notifier-burst";
        var id = new string((character?.Id ?? "").Where(c => char.IsAsciiLetterOrDigit(c) || c == '-').ToArray());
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
