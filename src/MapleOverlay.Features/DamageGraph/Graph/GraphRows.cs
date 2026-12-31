using System.Text.Json.Serialization;

namespace MapleOverlay.Features.DamageGraph.Graph;

/// <summary>Where a row of the graph lies.</summary>
[JsonConverter(typeof(JsonStringEnumConverter<RowPlace>))]
public enum RowPlace
{
    Below,
    Above,

    /// <summary>On top of the chart, at <see cref="GraphRow.At"/>.</summary>
    Over,
}

/// <summary>One row of the graph: the uses of some skills, or the bars of some buffs, never both.</summary>
public sealed class GraphRow
{
    /// <summary>What is in it, as <see cref="GraphKeys"/> writes it. Also what the fight shown doesn't have.</summary>
    public List<string> Items { get; set; } = [];

    public RowPlace Place { get; set; }

    /// <summary>For a row over the chart: where its top is, from 0 (the chart's top) to 1.</summary>
    public double At { get; set; }

    public double Height { get; set; } = GraphRows.DefaultHeight;

    /// <summary>Skill uses as dots instead of lines.</summary>
    public bool Dots { get; set; }

    /// <summary>Buffs that share the row lie under each other, not on one line.</summary>
    public bool Stacked { get; set; }

    /// <summary>Folded to a thin line with only its name, until the eye beside it is pressed again.</summary>
    public bool Hidden { get; set; }

    internal bool IsSkills => Items.Count > 0 && GraphKeys.IsSkill(Items[0]);
}

/// <summary>Where something dragged would go: into another row, or to a place of its own.</summary>
/// <param name="Before">The row it goes in front of; null for after the last.</param>
internal sealed record RowDrop(RowPlace Place, GraphRow? Before = null, double At = 0, GraphRow? Into = null);

/// <summary>The rows of a character's graph and how the player changes them. Holds nothing of the drawing.</summary>
internal sealed class GraphRows
{
    public const double DefaultHeight = 18, MinHeight = 12, MaxHeight = 80;

    /// <summary>What each buff in a stacked row needs, so its bar can still be seen.</summary>
    private const double LaneHeight = 9;

    private readonly List<GraphRow> _rows;

    /// <summary>The saved rows (which are left as they are) and a place for whatever has none yet.</summary>
    /// <param name="skills">The keys of the skills in the fight.</param>
    /// <param name="bars">The keys of the bind and the buffs in the fight.</param>
    public GraphRows(IEnumerable<GraphRow>? saved, IEnumerable<string> skills, IEnumerable<string> bars)
    {
        var known = new HashSet<string>(StringComparer.Ordinal);
        _rows = [];
        foreach (var row in saved ?? [])
        {
            // Settings can be edited by hand: each thing once, and skills and bars apart.
            var items = (row?.Items ?? []).Where(i => i is not null).ToList();
            items = [.. items.Where(i => GraphKeys.IsSkill(i) == GraphKeys.IsSkill(items[0]) && known.Add(i))];
            if (items.Count > 0)
            {
                _rows.Add(new GraphRow { Items = items, Place = row!.Place, At = Within(row.At, 0, 1), Height = Within(row.Height, MinHeight, MaxHeight), Dots = row.Dots, Stacked = row.Stacked, Hidden = row.Hidden });
            }
        }
        var free = skills.Where(known.Add).ToList();
        if (free.Count > 0)
        {
            if (_rows.Find(r => r.IsSkills) is { } first)
            {
                first.Items.AddRange(free);
            }
            else
            {
                _rows.Insert(0, new GraphRow { Items = free });
            }
        }
        _rows.AddRange(bars.Where(known.Add).Select(b => new GraphRow { Items = [b] }));
    }

    public IReadOnlyList<GraphRow> All => _rows;

    /// <summary>Moves a whole row, or one thing out of it.</summary>
    /// <param name="item">Null for the whole row.</param>
    public void Move(GraphRow row, string? item, RowDrop to)
    {
        if (to.Into == row || (to.Into is { } other && other.IsSkills != row.IsSkills))
        {
            return;
        }
        var moving = row;
        if (item is not null && row.Items.Count > 1)
        {
            row.Items.Remove(item);
            moving = new GraphRow { Items = [item], Dots = row.Dots };
        }
        if (to.Into is { } into)
        {
            into.Items.AddRange(moving.Items);
            if (into.Stacked)
            {
                Stack(into, true);
            }
            _rows.Remove(moving);
            return;
        }
        (moving.Place, moving.At) = (to.Place, Within(to.At, 0, 1));
        if (to.Before != moving)
        {
            _rows.Remove(moving);
            var at = to.Before is null ? -1 : _rows.IndexOf(to.Before);
            _rows.Insert(at < 0 ? _rows.Count : at, moving);
        }
    }

    /// <summary>Gives each thing in a row a row of its own, one under the other where the shared one was.</summary>
    public void Split(GraphRow row)
    {
        var at = _rows.IndexOf(row);
        if (at < 0 || row.Items.Count < 2)
        {
            return;
        }
        _rows.RemoveAt(at);
        _rows.InsertRange(at, row.Items.Select((item, i) => new GraphRow
        {
            Items = [item], Place = row.Place, Dots = row.Dots, At = Within(row.At + (i * 0.05), 0, 1),
        }));
    }

    /// <summary>Puts the buffs of a row under each other, with the height they need, or on one line.</summary>
    public static void Stack(GraphRow row, bool stacked)
    {
        row.Stacked = stacked;
        if (stacked)
        {
            row.Height = Math.Max(row.Height, Math.Min(row.Items.Count * LaneHeight, MaxHeight));
        }
    }

    public static void Resize(GraphRow row, double height) => row.Height = Within(height, MinHeight, MaxHeight);

    private static double Within(double value, double min, double max) => double.IsNaN(value) ? min : Math.Clamp(value, min, max);
}

/// <summary>Uses of one skill close together, drawn as one bigger dot.</summary>
internal readonly record struct UseGroup(double Seconds, int Count)
{
    /// <param name="uses">The times of one skill's uses, in order.</param>
    /// <param name="within">Uses at most this many seconds after a group's first are in it.</param>
    public static IReadOnlyList<UseGroup> Find(IEnumerable<double> uses, double within)
    {
        var groups = new List<List<double>>();
        foreach (var use in uses)
        {
            if (groups.Count > 0 && use - groups[^1][0] <= within)
            {
                groups[^1].Add(use);
            }
            else
            {
                groups.Add([use]);
            }
        }
        return [.. groups.Select(g => new UseGroup(g.Average(), g.Count))];
    }

    /// <summary>The radius of a dot for one use.</summary>
    public static double Single(double rowHeight) => Math.Clamp(rowHeight * 0.25, 3.5, 9);

    /// <summary>The dot's radius in a row: twice a single use's at most, and never out of the row.</summary>
    public double Radius(double rowHeight)
    {
        return Math.Min(Single(rowHeight) * Math.Min(2, 1 + ((Count - 1) * 0.5)), Math.Max(3, (rowHeight / 2) - 0.5));
    }
}
