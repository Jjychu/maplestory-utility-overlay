namespace MapleOverlay.Features.Common;

/// <summary>
/// How to tell which of the two burst buttons was used. Using one darkens the other's slot too: the burst's slot goes on
/// a short cooldown when the mini burst is used, and the mini burst's goes on its own when the burst is used. The number
/// on the burst's slot tells them apart.
/// </summary>
internal static class BurstCooldowns
{
    /// <summary>The burst button's skill id. It is in saved settings and fights: never change it.</summary>
    public const string BurstId = "skill-notifier-burst";

    /// <summary>The mini burst button's skill id. It is in saved settings and fights: never change it.</summary>
    public const string MiniBurstId = "skill-notifier-mini-burst";

    /// <summary>The burst's buff icon: a dash and the character's id follow. It is in saved fights: never change it.</summary>
    public const string BurstBuff = "skill-notifier-burst";

    /// <summary>The same for the mini burst's. That buff also shows during a burst.</summary>
    public const string MiniBurstBuff = "skill-notifier-miniburst";

    public static bool IsBurstBuff(string? id) => IsBuff(id, BurstBuff) || IsBuff(id, MiniBurstBuff);

    /// <param name="buff"><see cref="BurstBuff"/> or <see cref="MiniBurstBuff"/>; the character's id follows, unless there was none.</param>
    public static bool IsBuff(string? id, string buff) => id is not null && (id == buff || id.StartsWith(buff + "-", StringComparison.Ordinal));

    /// <summary>The numbers that are the burst's own use: 2 min, less what cooldown reduction takes off (about 25%).</summary>
    public static readonly (TimeSpan From, TimeSpan To) Burst = (TimeSpan.FromSeconds(90), TimeSpan.FromSeconds(120));

    /// <summary>The numbers that are the mini burst's own use: 1 min, less the same.</summary>
    public static readonly (TimeSpan From, TimeSpan To) MiniBurst = (TimeSpan.FromSeconds(45), TimeSpan.FromSeconds(60));

    /// <summary>A slot's number is read this soon after it went dark, or not at all.</summary>
    public static readonly TimeSpan NumberWait = TimeSpan.FromSeconds(2);

    /// <summary>Two slots that go dark within this of each other went dark from one use.</summary>
    public static readonly TimeSpan PairWithin = TimeSpan.FromMilliseconds(1500);
}
