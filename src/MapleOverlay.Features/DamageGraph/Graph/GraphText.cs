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

    public static string Dps(DpsWay way) => way.Last is { } last ? string.Create(Inv, $"last {last:0.#} s") : "whole fight";

    public static string Percent(double percent) => string.Create(Inv, $"{percent:0.0}%");

    public static string Name(BurstKind? kind) => kind switch
    {
        BurstKind.Burst => "Burst",
        BurstKind.MiniBurst => "Mini burst",
        _ => "Burst or mini burst",
    };

    /// <summary>A table number; "–" where it isn't known.</summary>
    public static string Of(Amount? amount, Func<double, string> write) => amount is not { } a ? "–" : a.Certainty switch
    {
        Certainty.AtLeast => "at least " + write(a.Value),
        Certainty.AtMost => "at most " + write(a.Value),
        _ => write(a.Value),
    };
}
