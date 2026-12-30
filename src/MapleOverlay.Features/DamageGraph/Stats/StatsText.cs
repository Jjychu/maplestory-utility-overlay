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

    public static string Date(SavedFight fight) => fight.Made.ToLocalTime().ToString("ddd d MMM yyyy, HH:mm", Inv);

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

    /// <param name="of">All of it, of which this is the start: "14 of 33 s", "38 s of 1:01", or "all 11 s" where that is the same.</param>
    public static string Lasted(double seconds, double of)
    {
        var (part, whole) = (Lasted(seconds), Lasted(of));
        return part == whole ? "all " + whole
            : part.EndsWith('s') && whole.EndsWith('s') ? $"{part[..^2]} of {whole}" : $"{part} of {whole}";
    }

    /// <summary>A number of seconds the player set: "14", "14.5".</summary>
    public static string Number(double seconds) => seconds.ToString("0.#", Inv);

    /// <summary>"32 s", from a minute on "1:42".</summary>
    public static string Lasted(double seconds) => Math.Round(seconds) >= 60 ? GraphText.Time(seconds) : GraphText.Seconds(seconds);

    /// <summary>How long a skill waited: "2.2 s".</summary>
    public static string Wait(double? seconds) => seconds is { } s ? string.Create(Inv, $"{s:0.0} s") : Unknown;

    /// <summary>What the numbers are of if a good part of the damage wasn't read; else null.</summary>
    /// <param name="of">"fight", "section" or "selection".</param>
    public static string? Unread(double share, string of = "fight") => share switch
    {
        <= 0 => $"The damage wasn't read in this {of}.",
        < NearlyAll => string.Create(Inv, $"Damage read for {Math.Floor((share * 100) + 1e-6):0}% of the {of}. The numbers are of the part that was read."),
        _ => null,
    };

    /// <summary>"Burst 2", "Mini 1", "Normal 3".</summary>
    public static string Name(FightPart part, IReadOnlyList<BurstStats> bursts) => Name(part.Kind, part.Number, bursts);

    /// <summary>The same, with "(Origin)" after a burst that Origin was used for.</summary>
    /// <param name="bursts">Those of the whole fight.</param>
    public static string Name(BurstKind? kind, int number, IReadOnlyList<BurstStats> bursts) =>
        GraphText.WithOrigin(Name(kind, number), bursts.Any(b => b.Kind == kind && b.Number == number && b.WithOrigin == true));

    public static string Name(BurstKind? kind, int number) =>
        $"{kind switch { null => "Normal", BurstKind.MiniBurst => "Mini", BurstKind.Unknown => "Burst or mini", _ => "Burst" }} {number}";

    /// <param name="only">There is no other of its kind: nothing to be best of.</param>
    public static string AgainstBest(double? below, bool only) => below switch
    {
        null => Unknown,
        _ when only => "",
        <= 0 => "Best",
        { } b => $"{Share(b)} below best",
    };

    public static string Name(PartKinds kind, bool originKnown = true) => kind switch
    {
        PartKinds.Origin => "Origin bursts", PartKinds.Burst => originKnown ? "Normal bursts" : "Bursts", PartKinds.Mini => "Minis", PartKinds.Unsure => "Burst or mini", _ => "Normal",
    };
}
