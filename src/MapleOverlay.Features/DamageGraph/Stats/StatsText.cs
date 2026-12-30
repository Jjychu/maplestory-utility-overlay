using System.Globalization;
using MapleOverlay.Features.DamageGraph.Graph;

namespace MapleOverlay.Features.DamageGraph.Stats;

/// <summary>The numbers and sentences of the stats panel, as they are written.</summary>
internal static class StatsText
{
    public const string Unknown = "–";

    /// <summary>With less than this read, the page says what its numbers are of.</summary>
    private const double NearlyAll = 0.95;

    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    public static string Kind(SavedFight fight) => fight.Title ?? (fight.Kind == FightKind.Boss ? "Boss fight" : "Run without a boss");

    public static string Date(SavedFight fight) => fight.StartedUtc.ToLocalTime().ToString("ddd d MMM yyyy, HH:mm", Inv);

    public static string Between(Span time) => $"{GraphText.Time(time.From)} to {GraphText.Time(time.To)}";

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

    /// <summary>What the numbers are of if a good part of the damage wasn't read; else null.</summary>
    public static string? Unread(double share, bool section = false) => share switch
    {
        <= 0 => $"The damage wasn't read {In(section)}.",
        < NearlyAll => string.Create(Inv, $"Damage read for {Math.Floor((share * 100) + 1e-6):0}% of the {(section ? "section" : "fight")}. The numbers are of the part that was read."),
        _ => null,
    };

    public static string In(bool section) => section ? "in this section" : "in this fight";

    /// <summary>"Burst 2", "Mini 1", "Normal 3".</summary>
    public static string Name(FightPart part, IReadOnlyList<BurstStats> bursts) => Name(part.Kind, part.Number, bursts);

    /// <summary>The same, with "(Origin)" after a burst that Origin was used for.</summary>
    /// <param name="bursts">Those of the whole fight.</param>
    public static string Name(BurstKind? kind, int number, IReadOnlyList<BurstStats> bursts) =>
        GraphText.WithOrigin(Name(kind, number), bursts.Any(b => b.Kind == kind && b.Number == number && b.WithOrigin == true));

    public static string Name(BurstSet set) => set switch { BurstSet.Origin => "Origin bursts", BurstSet.Normal => "Normal bursts", _ => "All bursts" };

    public static string Name(BurstKind? kind, int number) =>
        $"{kind switch { null => "Normal", BurstKind.MiniBurst => "Mini", BurstKind.Unknown => "Burst or mini", _ => "Burst" }} {number}";

    /// <param name="only">There is no other of its kind: nothing to be best of.</param>
    /// <param name="full">In words; else as short as it goes.</param>
    public static string AgainstBest(double? below, bool only, bool full = true) => below switch
    {
        null => Unknown,
        _ when only => "",
        <= 0 => "Best",
        { } b => full ? $"{Share(b)} below best" : b < 0.005 ? "−<1%" : $"−{Share(b)}",
    };

    /// <summary>"Burst 2" for a time wholly in it, "Burst 2, 8 s" for one partly in bursts.</summary>
    public static string InBurst(BuffTime time, IReadOnlyList<BurstStats> bursts) => time.Burst is not { } burst ? Unknown
        : Name(burst.Kind, burst.Number, bursts) + (time.InBurst >= time.Seconds - 0.5 ? "" : $", {GraphText.Seconds(time.InBurst)}");

    public static string Count(int? count) => count is { } c ? $"{c}" : Unknown;

    /// <summary>Why the uses off cooldown and from skips aren't all uses; null where they are.</summary>
    public static string? Unsplit(SkillStats skill) => (skill.Uses - skill.OffCooldown - skill.FromSkips) switch
    {
        null => "This skill wasn't seen coming ready.",
        1 => "For 1 more use it wasn't seen how the skill came ready.",
        > 1 and var more => $"For {more} more uses it wasn't seen how the skill came ready.",
        _ => null,
    };
}
