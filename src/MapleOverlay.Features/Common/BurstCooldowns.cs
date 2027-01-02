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

    /// <summary>How far a cooldown worked out from a later number can be off: the use is seen a moment late and the number is whole.</summary>
    public static readonly TimeSpan Slack = TimeSpan.FromSeconds(1.2);

    /// <summary>
    /// Whether whole minutes on the burst's slot (<see cref="Core.Events.CooldownMinutesRead"/>) can only be the burst's own
    /// cooldown. A mini burst of a full minute shows "1" too, but only for its first second.
    /// </summary>
    /// <param name="since">The time since the use.</param>
    public static bool OnlyBurst(int minutes, TimeSpan since) => since + TimeSpan.FromMinutes(minutes) >= MiniBurst.To + Slack;

    /// <summary>
    /// Whose cooldown it is, by a number read on the burst's slot at any time in it; null when it fits neither (a use in
    /// between wasn't seen, say).
    /// </summary>
    public static string? IdByLaterNumber(TimeSpan remaining, TimeSpan since)
    {
        var whole = since + remaining;
        return whole >= Burst.From - Slack && whole <= Burst.To + Slack ? BurstId : whole <= MiniBurst.To + Slack ? MiniBurstId : null;
    }

    /// <summary>A slot's number is read this soon after it went dark, or not at all.</summary>
    public static readonly TimeSpan NumberWait = TimeSpan.FromSeconds(2);

    /// <summary>
    /// As the burst is used, its slot can show the mini burst's cooldown for a moment before its own (seen in game: 54, and 110
    /// a tenth of a second later). A number that isn't the burst's is believed once it has stood this long.
    /// </summary>
    public static readonly TimeSpan MiniShownFirst = TimeSpan.FromMilliseconds(500);

    /// <summary>The number on the burst's slot goes up as the burst is pressed after a mini burst: the two must be read this close together.</summary>
    public static readonly TimeSpan RestartSeenWithin = TimeSpan.FromSeconds(4);

    /// <summary>Two slots that go dark within this of each other went dark from one use.</summary>
    public static readonly TimeSpan PairWithin = TimeSpan.FromMilliseconds(1500);

    /// <summary>
    /// A burst seen used this soon after either burst button was pressed again: the first press came a moment too early and
    /// used the mini burst. Seen up to 2.3 s apart in saved fights. The later one counts.
    /// </summary>
    public static readonly TimeSpan PressedAgainWithin = TimeSpan.FromSeconds(4);
}
