using MapleOverlay.Core.Alerts;

namespace MapleOverlay.Features.DamageGraph.Graph;

/// <summary>The colour a skill was given when it was first seen.</summary>
/// <param name="Icon">The colour of its icon then, <c>#RRGGBB</c>; null without an icon or with a grey one.</param>
/// <param name="Color">What it was given, <c>#RRGGBB</c>.</param>
/// <param name="Avoided">The colours of the bursts it was kept away from; null for one given before that was done.</param>
public sealed record SkillShade(string? Icon, string Color, string? Avoided = null);

/// <summary>
/// Gives skills the colours of their icons, and one that is too close to another or to a burst's a lighter or darker shade of its
/// own or, if none of those will do, a fixed colour.
/// </summary>
internal static class SkillShades
{
    /// <summary>For skills without a coloured icon: as many as are told apart at a glance, and none like a line or a bar.</summary>
    public static IReadOnlyList<string> Fixed { get; } = ["#E05A8A", "#2BB39A", "#C9A227", "#EF5350", "#7BC043", "#4DB6E8", "#C77DFF", "#B08968"];

    /// <summary>Colours nearer than this are hard to tell apart in thin marks.</summary>
    internal const double Apart = 0.11;

    // Towards white, or towards black below 0. The clear steps come first. None is so light or
    // dark that it is lost on a light or a dark graph.
    private static readonly double[] Steps = [0, 0.55, -0.35, 0.3, -0.2, -0.45];

    /// <summary>The same for the colours of the bursts, which mean something else: a skill keeps well away from them.</summary>
    internal const double ApartFromBursts = 0.14;

    /// <summary>
    /// Gives a colour to each of a character's skills that has none, whose icon has another colour now, or whose colour is too close to a
    /// burst's. The others keep theirs, whatever fight is shown.
    /// </summary>
    /// <param name="shades">Those of the character, by skill id.</param>
    /// <param name="bursts">The colours of the bursts, <c>#RRGGBB</c>.</param>
    /// <returns>True if one was given.</returns>
    public static bool Give(Dictionary<string, SkillShade> shades, IReadOnlyList<string> skillIds, Func<string, AlertColor?> iconColor, IReadOnlyList<string> bursts)
    {
        var (avoided, avoid) = (string.Join(' ', bursts), bursts.Select(Parse).ToList());
        var due = new List<(string Id, string? Icon)>();
        foreach (var id in skillIds.Distinct())
        {
            var icon = iconColor(id) is { } c && !IsGrey(c) ? c.ToHex() : null;
            var had = shades.GetValueOrDefault(id);
            // An icon that is missing now changes nothing. What was given beside these bursts is the best there is.
            if (had is null || (icon is not null && icon != had.Icon) || (had.Avoided != avoided && avoid.Exists(b => Distance(b, Parse(had.Color)) < ApartFromBursts)))
            {
                due.Add((id, icon ?? had?.Icon));
            }
        }
        List<AlertColor> taken = [.. shades.Where(s => !due.Exists(d => d.Id == s.Key)).Select(s => Parse(s.Value.Color))];
        // Those with an icon first: a fixed colour can be any.
        foreach (var (id, icon) in due.OrderBy(s => s.Icon is null))
        {
            var own = icon is null ? [] : Steps.Select(step => Shade(Parse(icon), step));
            var color = Pick([.. own, .. Fixed.Select(Parse)], taken, avoid);
            taken.Add(color);
            shades[id] = new SkillShade(icon, color.ToHex(), avoided);
        }
        return due.Count > 0;
    }

    /// <summary>How different two colours look: 0 for the same, about 1 for black and white (the distance in Oklab).</summary>
    internal static double Distance(AlertColor one, AlertColor other)
    {
        var (a, b) = (Lab(one), Lab(other));
        return Math.Sqrt(Math.Pow(a.L - b.L, 2) + Math.Pow(a.A - b.A, 2) + Math.Pow(a.B - b.B, 2));
    }

    // The first that is far enough from all others, else the one that comes closest to it.
    private static AlertColor Pick(IReadOnlyList<AlertColor> colors, List<AlertColor> taken, List<AlertColor> bursts)
    {
        // 1 or more is far enough.
        double Room(AlertColor color) => taken.Select(t => Distance(color, t) / Apart).Concat(bursts.Select(b => Distance(color, b) / ApartFromBursts)).DefaultIfEmpty(1).Min();
        return colors.Where(c => Room(c) >= 1).Select(c => (AlertColor?)c).FirstOrDefault() ?? colors.MaxBy(Room);
    }

    private static AlertColor Shade(AlertColor color, double step)
    {
        byte Channel(byte c) => (byte)Math.Round(step >= 0 ? c + ((255 - c) * step) : c * (1 + step));
        return new AlertColor(Channel(color.R), Channel(color.G), Channel(color.B));
    }

    private static bool IsGrey(AlertColor color) => color.R == color.G && color.G == color.B;

    private static AlertColor Parse(string hex) => AlertColor.ParseOr(hex, new AlertColor(0xE0, 0x5A, 0x8A)); // the file can be written by hand

    private static (double L, double A, double B) Lab(AlertColor color)
    {
        static double Linear(byte c) => c / 255d is var v && v <= 0.04045 ? v / 12.92 : Math.Pow((v + 0.055) / 1.055, 2.4);
        var (r, g, b) = (Linear(color.R), Linear(color.G), Linear(color.B));
        var l = Math.Cbrt((0.4122214708 * r) + (0.5363325363 * g) + (0.0514459929 * b));
        var m = Math.Cbrt((0.2119034982 * r) + (0.6806995451 * g) + (0.1073969566 * b));
        var s = Math.Cbrt((0.0883024619 * r) + (0.2817188376 * g) + (0.6299787005 * b));
        return ((0.2104542553 * l) + (0.7936177850 * m) - (0.0040720468 * s), (1.9779984951 * l) - (2.4285922050 * m) + (0.4505937099 * s), (0.0259040371 * l) + (0.7827717662 * m) - (0.8086757660 * s));
    }
}
