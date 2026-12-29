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
    public static string Read(double share)
    {
        if (share <= 0)
        {
            return "The damage wasn't read in this fight.";
        }
        var read = string.Create(Inv, $"Damage read for {Math.Floor((share * 100) + 1e-6):0}% of the fight."); // never 100% with something missing
        return share < NearlyAll ? read + " The numbers are of the part that was read." : read;
    }

    public static string? Times(double? burst, double? normal) =>
        burst is { } b && normal is > 0 and var n ? string.Create(Inv, $"{b / n:0.0}× your normal") : null;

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

    public static string Missed(int? missed) => missed switch
    {
        null => Unknown,
        0 => "none",
        { } m => $"about {m}",
    };

    public static string Name(Figure figure) => figure switch
    {
        Figure.ActiveDps => "Active DPS",
        Figure.Damage => "Total damage",
        Figure.Best30 => "Best 30 seconds",
        Figure.AverageBurst => "Average burst",
        _ => "Damage in burst",
    };

    public static string Write(Figure figure, double? value) => value is not { } v ? Unknown : figure switch
    {
        Figure.ActiveDps => GraphText.Rate(v),
        Figure.BurstShare => Share(v),
        _ => GraphText.Damage(v),
    };

    /// <summary>
    /// How far this fight is above (1) or below (-1) another: "+8%", or "+3 points" for a share, as a percentage of a
    /// percentage misleads. Null without the other.
    /// </summary>
    public static (string Text, int Sign)? Change(Figure figure, double now, double? before)
    {
        if (before is not { } b || (figure != Figure.BurstShare && b <= 0))
        {
            return null;
        }
        var change = (int)Math.Round((figure == Figure.BurstShare ? now - b : (now - b) / b) * 100);
        var unit = figure != Figure.BurstShare ? "%" : Math.Abs(change) == 1 ? " point" : " points";
        return change == 0 ? ("same", 0) : ($"{(change > 0 ? "+" : "−")}{Math.Abs(change)}{unit}", Math.Sign(change));
    }

    /// <summary>Why there is nothing to compare, or beside how many others the fight is.</summary>
    public static string About(Comparison? comparison, FightKind kind)
    {
        var (one, more) = kind == FightKind.Boss ? ("fight of this boss", "fights of this boss") : ("run", "runs");
        return comparison switch
        {
            null => "Reading your other fights…",
            { NeedsBoss: true } => "Name the boss above to compare this fight with your others of it.",
            { Others: 0 } => $"No other {one} on this character yet.",
            { Figures.Count: 0 } => "There is nothing to compare: the damage wasn't read.",
            { Others: 1 } => $"Beside 1 other {one} on this character.",
            _ => $"Beside {comparison.Others} other {more} on this character.",
        };
    }
}
