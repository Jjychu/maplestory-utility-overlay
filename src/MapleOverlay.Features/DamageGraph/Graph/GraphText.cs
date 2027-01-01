using System.Globalization;

namespace MapleOverlay.Features.DamageGraph.Graph;

/// <summary>The numbers and names of the graph window, as they are written.</summary>
internal static class GraphText
{
    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    /// <summary>1:05, with tenths of a second on request.</summary>
    public static string Time(double seconds, bool tenths = false)
    {
        var tenthsInAll = (long)Math.Round(Math.Max(0, seconds) * 10);
        if (!tenths)
        {
            var whole = (long)Math.Round(Math.Max(0, seconds));
            return string.Create(Inv, $"{whole / 60}:{whole % 60:00}");
        }
        return string.Create(Inv, $"{tenthsInAll / 600}:{tenthsInAll / 10 % 60:00}.{tenthsInAll % 10}");
    }

    public static string Damage(double damage) => SavedFight.Short((long)Math.Round(damage));

    /// <summary>Three digits at most, for a scale: 1.25T, 85.4T, 374T, 1,120T.</summary>
    public static string OnScale(double damage)
    {
        if (damage <= 0)
        {
            return "0";
        }
        var unit = Math.Pow(10, Math.Floor(Math.Log10(damage)) - 2);
        return Damage(Math.Round(damage / unit) * unit);
    }

    public static string Rate(double perSecond) => Damage(perSecond) + "/s";

    public static string Dps(DpsWay way, bool perPhase = false) =>
        way.Last is { } last ? string.Create(Inv, $"last {last:0.#} s") : perPhase ? "whole phase" : "whole fight";

    /// <summary>The same on a button: "Last 5 s", "Whole Fight".</summary>
    public static string DpsChoice(DpsWay way, bool perPhase = false) =>
        way.Last is { } last ? string.Create(Inv, $"Last {last:0.#} s") : perPhase ? "Whole Phase" : "Whole Fight";

    /// <summary>"15 s".</summary>
    public static string Seconds(double seconds) => string.Create(Inv, $"{seconds:0} s");

    public static string Percent(double percent) => string.Create(Inv, $"{percent:0.0}%");

    public static string Name(BurstKind? kind) => kind switch
    {
        BurstKind.Burst => "Burst",
        BurstKind.MiniBurst => "Mini Burst",
        _ => "Burst or Mini Burst",
    };

    /// <summary>The bursts with Origin and its marks, as one thing to show or hide.</summary>
    public const string Origin = "Origin";

    /// <summary>"Burst (Origin)" for one that Origin was used for.</summary>
    public static string WithOrigin(string name, bool origin) => origin ? name + " (Origin)" : name;

    /// <summary>Said of a burst or buff that wasn't seen to end.</summary>
    public const string EndNotSeen = "end not seen";

    /// <summary>What that means for one that ends at a moment of a fight of some length.</summary>
    public static string WhyNotSeen(double ends, double fightEnds) =>
        ends >= fightEnds ? "The log ended before it was seen disappearing." : "It wasn't seen disappearing, so how long it lasted is an estimate.";

    /// <summary>How far into a burst a moment is: "Burst: 0:12 of 0:30".</summary>
    public static string Into(BurstWindow burst, double seconds, bool origin = false) =>
        $"{WithOrigin(Name(burst.Kind), origin)}: {Time(Math.Floor(seconds - burst.Time.From))} of {Time(burst.Time.Seconds)}";

    /// <summary>The damage done from a burst's start to a moment in it: "Damage since it started: 12.5T".</summary>
    public static string Since(BurstWindow burst, double seconds, ReadCurve total) =>
        "Damage since it started: " + (TableRow.DamageIn(total, burst.Time with { To = seconds }) is { } done ? Of(done, Damage) : "not read");

    /// <summary>A burst's name as short as it stands over the graph: B1, M1, or B2 (O) with Origin in it.</summary>
    /// <param name="number">Which of its kind in the whole fight, as in Stats.</param>
    public static string Short(BurstKind? kind, int number, bool origin = false) => string.Create(Inv,
        $"{kind switch { BurstKind.Burst => "B", BurstKind.MiniBurst => "M", _ => "B/M" }}{number}{(origin ? " (O)" : "")}");

    /// <summary>What can stand over a burst, from the longest to the shortest: with all of it, without the HP, rounded, without the share, and the name alone.</summary>
    public static IReadOnlyList<string> BurstLabels(BurstKind? kind, int number, Amount? damage, Amount? share, bool origin = false, Amount? hpLost = null)
    {
        var name = Short(kind, number, origin);
        if (damage is null)
        {
            return [name];
        }
        // The share is of the damage logged; the boss's HP lost is from everyone, so each says which it is.
        var part = share is { } s ? string.Create(Inv, $", {s.Value * 100:0}% total") : "";
        var (exact, round) = (Signs(Of(damage, Damage)), Signs(Of(damage, OnScale)));
        string[] withHp = hpLost is null ? [] : [$"{name} {Of(damage, Damage)}{part}, {Signs(Of(hpLost, Percent))} HP"];
        // The name is said however little room there is; the colour tells Origin too.
        return [.. withHp, $"{name} {Of(damage, Damage)}{part}", $"{name} {exact}{part}", $"{name} {round}{part}", $"{name} {round}", name, .. origin ? [Short(kind, number)] : Array.Empty<string>()];

        static string Signs(string text) => text.Replace("at least ", "≥", StringComparison.Ordinal).Replace("at most ", "≤", StringComparison.Ordinal);
    }

    /// <summary>A table number; "–" where it isn't known.</summary>
    public static string Of(Amount? amount, Func<double, string> write) => amount is not { } a ? "–" : a.Certainty switch
    {
        Certainty.AtLeast => "at least " + write(a.Value),
        Certainty.AtMost => "at most " + write(a.Value),
        _ => write(a.Value),
    };
}
