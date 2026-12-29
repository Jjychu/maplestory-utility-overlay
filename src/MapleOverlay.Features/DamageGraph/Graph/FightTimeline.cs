using MapleOverlay.Features.Common;

namespace MapleOverlay.Features.DamageGraph.Graph;

/// <summary>Which of the two burst buttons a window comes from.</summary>
internal enum BurstKind
{
    Burst,
    MiniBurst,

    /// <summary>Both buttons were marked for one use: it was one of the two, which one wasn't read.</summary>
    Unknown,
}

/// <summary>The time a burst lasted.</summary>
internal readonly record struct BurstWindow(BurstKind Kind, Span Time);

/// <summary>The burst windows of a fight, from the uses of the two burst buttons.</summary>
internal static class BurstWindows
{
    public const double BurstSeconds = 30;
    public const double MiniBurstSeconds = 20;

    public static bool IsBurstButton(string? id) => id is BurstCooldowns.BurstId or BurstCooldowns.MiniBurstId;

    /// <summary>
    /// Each window runs from the use, until the next one or the fight's end at most, so no damage counts twice. One of
    /// unknown kind gets the mini burst's length, which it lasted either way.
    /// </summary>
    public static IReadOnlyList<BurstWindow> Find(SavedFight fight)
    {
        var uses = new List<(double At, BurstKind Kind)>();
        foreach (var mark in fight.Marks.Where(m => m.Type == FightMarkTypes.SkillUsed && IsBurstButton(m.Id)).OrderBy(m => m.Seconds))
        {
            var kind = mark.Id == BurstCooldowns.BurstId ? BurstKind.Burst : BurstKind.MiniBurst;
            if (uses.Count > 0 && mark.Seconds - uses[^1].At <= BurstCooldowns.PairWithin.TotalSeconds)
            {
                if (uses[^1].Kind != kind)
                {
                    uses[^1] = uses[^1] with { Kind = BurstKind.Unknown };
                }
                continue;
            }
            uses.Add((mark.Seconds, kind));
        }
        var windows = new List<BurstWindow>();
        for (var i = 0; i < uses.Count; i++)
        {
            var (at, kind) = uses[i];
            var end = Math.Min(at + (kind == BurstKind.Burst ? BurstSeconds : MiniBurstSeconds), i + 1 < uses.Count ? uses[i + 1].At : fight.Seconds);
            end = Math.Min(end, fight.Seconds);
            if (end > at)
            {
                windows.Add(new BurstWindow(kind, new Span(at, end)));
            }
        }
        return windows;
    }
}

/// <summary>One row under the graph: when a buff, a summon or the bind (<see cref="Id"/> null) was up.</summary>
internal sealed record BarRow(string? Id, IReadOnlyList<Span> Bars)
{
    /// <summary>The bind first, then the others in the order they were first up.</summary>
    public static IReadOnlyList<BarRow> Find(SavedFight fight)
    {
        var bars = new Dictionary<string, List<Span>>(StringComparer.Ordinal);
        var since = new Dictionary<string, double>(StringComparer.Ordinal);
        const string Bind = ""; // no icon has an empty id
        foreach (var mark in fight.Marks.OrderBy(m => m.Seconds))
        {
            var id = mark.Type is FightMarkTypes.BindAppeared or FightMarkTypes.BindEnded ? Bind : mark.Id;
            if (id is null)
            {
                continue;
            }
            if (mark.Type is FightMarkTypes.BuffAppeared or FightMarkTypes.BindAppeared)
            {
                since.TryAdd(id, mark.Seconds);
            }
            else if (mark.Type is FightMarkTypes.BuffDisappeared or FightMarkTypes.BindEnded)
            {
                if (since.Remove(id, out var from))
                {
                    Add(id, from, mark.Seconds);
                }
                else if (!bars.ContainsKey(id))
                {
                    Add(id, 0, mark.Seconds); // it was up when the fight began
                }
            }
        }
        foreach (var (id, from) in since)
        {
            Add(id, from, fight.Seconds);
        }
        return [.. bars.OrderBy(b => b.Key != Bind).ThenBy(b => b.Value.Min(s => s.From)).ThenBy(b => b.Key, StringComparer.Ordinal)
            .Select(b => new BarRow(b.Key == Bind ? null : b.Key, b.Value))];

        void Add(string id, double from, double to)
        {
            if (!bars.TryGetValue(id, out var row))
            {
                bars[id] = row = [];
            }
            row.Add(new Span(from, to));
        }
    }
}

/// <summary>One use of a skill. The burst buttons are not in here: their windows show them.</summary>
internal readonly record struct SkillUse(double Seconds, string Id)
{
    public static IReadOnlyList<SkillUse> Find(SavedFight fight) =>
        [.. fight.Marks.Where(m => m is { Type: FightMarkTypes.SkillUsed, Id: not null } && !BurstWindows.IsBurstButton(m.Id))
            .OrderBy(m => m.Seconds).Select(m => new SkillUse(m.Seconds, m.Id!))];
}

/// <summary>The times in which no damage was done, as far as it was read: a gap is never one.</summary>
internal static class StillTimes
{
    public const double MinSeconds = 3;

    public static IReadOnlyList<Span> Find(ReadCurve total)
    {
        var found = new List<Span>();
        foreach (var run in total.Runs)
        {
            var from = 0;
            for (var i = 1; i <= run.Count; i++)
            {
                if (i < run.Count && run[i].Value <= run[from].Value)
                {
                    continue;
                }
                if (run[i - 1].Seconds - run[from].Seconds >= MinSeconds)
                {
                    found.Add(new Span(run[from].Seconds, run[i - 1].Seconds));
                }
                from = i;
            }
        }
        return found;
    }
}
