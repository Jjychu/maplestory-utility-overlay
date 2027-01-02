using System.Windows;

namespace MapleOverlay.App.Overlay;

/// <summary>
/// The alignment lines of edit-layout mode: while something is dragged, its edges and its middle are pulled onto the
/// middle of the screen and onto the edges and middles of the other items. Everything is in WPF units on the overlay.
/// With several selected, only the one under the mouse is lined up; the rest just come along.
/// </summary>
internal static class LayoutSnap
{
    /// <summary>How near a line has to be to pull the dragged item onto it.</summary>
    public const double Reach = 6;

    /// <summary>Two lines nearer than this are the same line (positions are saved in whole pixels).</summary>
    private const double Same = 0.75;

    /// <summary>
    /// A line to draw: at <see cref="At"/> on its axis (x for a vertical one), from <see cref="From"/> to
    /// <see cref="To"/> on the other. <see cref="Screen"/>: the middle of the screen, drawn right across.
    /// </summary>
    public readonly record struct Guide(bool Vertical, double At, double From, double To, bool Screen);

    /// <summary>Where the dragged rectangle goes and the lines it then lies on.</summary>
    public sealed record Result(Point TopLeft, IReadOnlyList<Guide> Guides);

    /// <param name="moving">The dragged rectangle where the mouse puts it, already inside <paramref name="area"/>.</param>
    /// <param name="others">The items that stay where they are.</param>
    /// <param name="area">The size of the overlay.</param>
    /// <param name="room">Where the rectangle has to stay (what comes along must stay on screen too); without it, the whole overlay.</param>
    public static Result Snap(Rect moving, IReadOnlyCollection<Rect> others, Size area, Rect? room = null)
    {
        var within = room ?? new Rect(area);
        var x = SnapAxis(moving.X, moving.Width, [.. others.Select(o => (o.X, o.Width))], area.Width, within.Left, within.Right);
        var y = SnapAxis(moving.Y, moving.Height, [.. others.Select(o => (o.Y, o.Height))], area.Height, within.Top, within.Bottom);
        var placed = new Rect(x, y, moving.Width, moving.Height);
        var guides = new List<Guide>();
        // Only the lines something was pulled to or already lies on; both axes use the final spot for their length.
        AddGuides(guides, vertical: true, placed, others, area.Width, area.Height);
        AddGuides(guides, vertical: false, placed, others, area.Height, area.Width);
        return new Result(placed.TopLeft, guides);
    }

    /// <summary>The start that puts the item on the nearest line in reach, or <paramref name="start"/> if there is none.</summary>
    private static double SnapAxis(double start, double size, IReadOnlyList<(double Start, double Size)> others, double area, double min, double max)
    {
        var best = start;
        var distance = Reach;
        foreach (var target in Targets(size, others, area))
        {
            var away = Math.Abs(target - start);
            // Strictly nearer: at the same distance the earlier one, the middle of the screen first, wins.
            if (away < distance && target >= min && target + size <= max)
            {
                (best, distance) = (target, away);
            }
        }
        return best;
    }

    /// <summary>
    /// The size a dragged corner locks onto: the nearest of the others' in reach. Measured where the corner goes, so a
    /// wide item isn't pulled further sideways than a small one.
    /// </summary>
    /// <param name="scale">The scale the mouse asks for, before any limit, so a drag past a size always gets away from it.</param>
    /// <param name="wanted">For each other item, the scale that makes the dragged one its size.</param>
    /// <param name="side">The dragged item's longer side at scale 1.</param>
    /// <param name="max">The largest scale there is room for on screen; the 50-400 % limits always hold.</param>
    /// <returns>The scale, and which of <paramref name="wanted"/> it matches; <paramref name="scale"/> and none when out of reach.</returns>
    public static (double Scale, IReadOnlyList<int> Matches) SnapScale(double scale, IReadOnlyList<double> wanted, double side, double max)
    {
        const double rounding = 1e-6;
        bool Reachable(double w) => Math.Abs(WidgetLayout.ClampScale(w) - w) < rounding && w <= max + rounding;
        var inReach = wanted.Where(w => Reachable(w) && Math.Abs(w - scale) * side < Reach).ToList();
        if (inReach.Count == 0)
        {
            return (scale, []);
        }
        var best = inReach.MinBy(w => Math.Abs(w - scale));
        return (best, [.. Enumerable.Range(0, wanted.Count).Where(i => Reachable(wanted[i]) && Math.Abs(wanted[i] - best) * side < Same)]);
    }

    private static IEnumerable<double> Targets(double size, IReadOnlyList<(double Start, double Size)> others, double area)
    {
        yield return area / 2 - size / 2;
        yield return area / 2;
        yield return area / 2 - size;
        foreach (var o in others)
        {
            yield return o.Start + o.Size / 2 - size / 2;
            yield return o.Start;
            yield return o.Start + o.Size - size;
            yield return o.Start + o.Size;
            yield return o.Start - size;
        }
    }

    private static void AddGuides(List<Guide> guides, bool vertical, Rect placed, IReadOnlyCollection<Rect> others, double area, double length)
    {
        (double Start, double End) Along(Rect r) => vertical ? (r.Left, r.Right) : (r.Top, r.Bottom);
        (double Start, double End) Across(Rect r) => vertical ? (r.Top, r.Bottom) : (r.Left, r.Right);

        var (start, end) = Along(placed);
        var middle = (start + end) / 2;
        if (new[] { start, middle, end }.Any(l => Math.Abs(l - area / 2) < Same))
        {
            guides.Add(new Guide(vertical, area / 2, 0, length, Screen: true));
        }
        var lines = new List<(double At, double From, double To)>();
        foreach (var other in others)
        {
            var (otherStart, otherEnd) = Along(other);
            var (from, to) = Across(other);
            var (ownFrom, ownTo) = Across(placed);
            void Add(double at)
            {
                var line = (At: at, From: Math.Min(from, ownFrom), To: Math.Max(to, ownTo));
                var same = lines.FindIndex(l => Math.Abs(l.At - at) < Same);
                if (same < 0)
                {
                    lines.Add(line);
                }
                else
                {
                    lines[same] = (lines[same].At, Math.Min(lines[same].From, line.From), Math.Max(lines[same].To, line.To));
                }
            }

            if (Math.Abs(middle - (otherStart + otherEnd) / 2) < Same)
            {
                Add(middle);
            }
            foreach (var own in new[] { start, end })
            {
                if (Math.Abs(own - otherStart) < Same || Math.Abs(own - otherEnd) < Same)
                {
                    Add(own);
                }
            }
        }
        // The screen's own line already covers one drawn on top of it.
        guides.AddRange(lines.Where(l => !guides.Any(g => g.Vertical == vertical && Math.Abs(g.At - l.At) < Same))
            .Select(l => new Guide(vertical, l.At, l.From, l.To, Screen: false)));
    }
}
