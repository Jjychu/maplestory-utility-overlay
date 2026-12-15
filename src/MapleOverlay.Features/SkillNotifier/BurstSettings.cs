using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Text.Json.Serialization;
using MapleOverlay.Core;

namespace MapleOverlay.Features.SkillNotifier;

/// <summary>How the app knows a burst is on.</summary>
public enum BurstSource
{
    /// <summary>A buff icon, boxed in the calibration: the burst lasts while it shows.</summary>
    Buff,

    /// <summary>A watched quickslot skill: the burst lasts <see cref="BurstSettings.Seconds"/> from its use.</summary>
    Skill,
}

/// <summary>One of the two burst windows (burst and mini burst) a screen border can be limited to.</summary>
public sealed class BurstSettings : INotifyPropertyChanged
{
    public const int MinSeconds = 5;
    public const int MaxSeconds = 120;
    public const int DefaultSeconds = 30;
    public const int DefaultMiniSeconds = 20;

    private BurstSource _source = BurstSource.Skill;
    private string? _skillId;
    private int _seconds = DefaultSeconds;

    public event PropertyChangedEventHandler? PropertyChanged;

    [JsonConverter(typeof(JsonStringEnumConverter))]
    public BurstSource Source
    {
        get => _source;
        set => Set(ref _source, Enum.IsDefined(value) ? value : BurstSource.Skill);
    }

    /// <summary>The watched skill whose use starts the burst, or null while none is picked.</summary>
    public string? SkillId
    {
        get => _skillId;
        set => Set(ref _skillId, string.IsNullOrWhiteSpace(value) ? null : value);
    }

    /// <summary>How long a burst started by a skill lasts.</summary>
    public int Seconds
    {
        get => _seconds;
        set => Set(ref _seconds, Math.Clamp(value, MinSeconds, MaxSeconds));
    }

    internal void CopyFrom(BurstSettings? other)
    {
        if (other is not null)
        {
            (Source, SkillId, Seconds) = (other.Source, other.SkillId, other.Seconds);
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
