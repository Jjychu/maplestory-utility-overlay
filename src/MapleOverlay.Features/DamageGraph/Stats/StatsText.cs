using System.Globalization;
using MapleOverlay.Features.DamageGraph.Graph;

namespace MapleOverlay.Features.DamageGraph.Stats;

/// <summary>The numbers and sentences of the statistics window, as they are written.</summary>
internal static class StatsText
{
    public const string Unknown = "–";

    /// <summary>With less than this read, the page says what its numbers are of.</summary>
    private const double NearlyAll = 0.95;

    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    public static string Kind(SavedFight fight) => fight.Title ?? (fight.Kind == FightKind.Boss ? "Boss fight" : "Run without a boss");

    public static string Date(SavedFight fight) => fight.StartedUtc.ToLocalTime().ToString("ddd d MMM yyyy, HH:mm", Inv);

    public static string Between(Span time) => $"{GraphText.Time(time.From)} – {GraphText.Time(time.To)}";

    public static string Seconds(double seconds) => string.Create(Inv, $"{seconds:0.#} s");

    /// <summary>A part of 0 to 1 as whole percent; a little is never written as none.</summary>
    public static string Share(double part) => part is > 0 and < 0.005 ? "<1%" : string.Create(Inv, $"{part * 100:0}%");

    /// <summary>"≥ 12T" for "at least 12T": there isn't room for the words everywhere.</summary>
    public static string Short(Amount? amount, Func<double, string> write) =>
        GraphText.Of(amount, write).Replace("at least ", "≥ ", StringComparison.Ordinal).Replace("at most ", "≤ ", StringComparison.Ordinal);

    /// <summary>What such a sign means; null where the number is exact.</summary>
    public static string? WhyInexact(Amount? amount) => amount?.Certainty switch
    {
        Certainty.AtLeast => "At least this much: a part wasn't read.",
        Certainty.AtMost => "At most this much: a part wasn't read.",
        _ => null,
    };

    public static string Rate(double? perSecond) => perSecond is { } r ? GraphText.Rate(r) : Unknown;

    public static string Damage(double? damage) => damage is { } d ? GraphText.Damage(d) : Unknown;

    /// <summary>"Damage read for 94% of the fight.", and what that means if it is little.</summary>
    public static string Read(double share, bool section = false)
    {
        if (share <= 0)
        {
            return $"The damage wasn't read {In(section)}.";
        }
        var read = string.Create(Inv, $"Damage read for {Math.Floor((share * 100) + 1e-6):0}% of the {(section ? "section" : "fight")}."); // never 100% with something missing
        return share < NearlyAll ? read + " The numbers are of the part that was read." : read;
    }

    public static string? Times(double? burst, double? normal) =>
        burst is { } b && normal is > 0 and var n ? string.Create(Inv, $"{b / n:0.0}× your normal") : null;

    public static string In(bool section) => section ? "in this section" : "in this fight";

    public static string Name(FightPart part) => $"{(part.Kind is { } kind ? GraphText.Name(kind) : "Normal")} {part.Number}";

    public static string Name(BurstStats burst) => $"{GraphText.Name(burst.Kind)} {burst.Number}";

    /// <param name="only">There is no other of its kind: nothing to be best of.</param>
    public static string AgainstBest(double? below, bool only) => below switch
    {
        null => Unknown,
        _ when only => "",
        <= 0 => "Best",
        < 0.005 => "Just below your best",
        { } b => $"{Share(b)} below your best",
    };

    public static string InBurst(DamageStretch stretch) =>
        string.Create(Inv, $"{Math.Min(stretch.InBurst, stretch.Time.Seconds):0} of {stretch.Time.Seconds:0} s");

    public static string Count(int? count) => count is { } c ? $"{c}" : Unknown;

    /// <summary>Why the uses off cooldown and from skips aren't all uses; null where they are.</summary>
    public static string? Unsplit(SkillStats skill) => (skill.Uses - skill.OffCooldown - skill.FromSkips) switch
    {
        null => "This skill wasn't seen coming ready.",
        1 => "For 1 more use it wasn't seen how the skill came ready.",
        > 1 and var more => $"For {more} more uses it wasn't seen how the skill came ready.",
        _ => null,
    };

    public static string Missed(int? missed) => missed switch
    {
        null => Unknown,
        0 => "none",
        { } m => $"about {m}",
    };
}
