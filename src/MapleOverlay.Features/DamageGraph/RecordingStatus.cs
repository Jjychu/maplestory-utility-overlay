using System.Globalization;
using MapleOverlay.Core;

namespace MapleOverlay.Features.DamageGraph;

/// <summary>What <see cref="FightRecorder"/> is recording at a moment.</summary>
/// <param name="Elapsed">Since the fight started.</param>
/// <param name="BossHp">The boss's HP %; null while it isn't being read.</param>
/// <param name="DamageUnread">How long Battle Analysis has not been read, counted from the fight's start at most.</param>
public sealed record FightProgress(FightKind Kind, TimeSpan Elapsed, double? BossHp, TimeSpan DamageUnread);

/// <summary>The quick menu's line about recording.</summary>
internal static class RecordingStatus
{
    /// <summary>Battle Analysis not read for this long in a boss fight is more than a short gap.</summary>
    public static readonly TimeSpan UnreadFor = TimeSpan.FromSeconds(10);

    private const string Dot = "  ·  ";

    public static FeatureStatus Describe(bool detectionOn, FightProgress? now, SavedFight? last, bool saveFailed)
    {
        if (!detectionOn)
        {
            return new("Not recording:", "detection is off");
        }
        if (now is not null)
        {
            if (now.Kind == FightKind.Boss && now.DamageUnread >= UnreadFor)
            {
                // Both numbers are read at the same sizes of the game. With the HP read, only the panel is missing, and
                // opening it helps; with neither, it is a cutscene or a size whose numbers can't be read.
                return now.BossHp is not null
                    ? new("Recording", Length(now.Elapsed) + Dot + "open Battle Analysis for the damage", FeatureStatusKind.Active)
                    : new("Recording", Length(now.Elapsed) + Dot + "can't read the damage right now", FeatureStatusKind.Active);
            }
            var hp = now.BossHp is { } percent ? string.Create(CultureInfo.InvariantCulture, $"{Dot}boss at {percent:0.0}%") : "";
            return new("Recording", Length(now.Elapsed) + hp, FeatureStatusKind.Active);
        }
        if (saveFailed)
        {
            return new("The last fight couldn't be saved", Kind: FeatureStatusKind.Warning);
        }
        return last is null
            ? new("No fight saved yet")
            : new("Last fight", Length(TimeSpan.FromSeconds(Math.Round(last.Seconds))) + Dot
                + (last.Damage.Count > 0 ? SavedFight.Short(last.Damage[^1].Damage) : "no damage read"));
    }

    private static string Length(TimeSpan time) =>
        string.Create(CultureInfo.InvariantCulture, $"{(int)time.TotalMinutes}:{time.Seconds:00}");
}
