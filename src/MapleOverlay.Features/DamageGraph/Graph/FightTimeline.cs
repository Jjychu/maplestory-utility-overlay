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

/// <summary>The burst windows of a fight, from the uses of the two burst buttons and the bursts' buff icons.</summary>
internal static class BurstWindows
{
    public const double BurstSeconds = 30;
    public const double MiniBurstSeconds = 20;

    public static bool IsBurstButton(string? id) => id is BurstCooldowns.BurstId or BurstCooldowns.MiniBurstId;

    /// <summary>A burst's buff icon is read this soon after its use.</summary>
    private const double BuffWithin = 4;

    /// <summary>
    /// A burst button that is ready again this soon wasn't used: its cooldown is far longer. Until 2026-12-29 something
    /// bright behind a button could look like its cooldown.
    /// </summary>
    private const double ReadyAgain = 10;

    /// <summary>The fight without uses of the burst buttons that weren't any, nor the ready that followed each.</summary>
    public static SavedFight WithoutFalseUses(SavedFight fight)
    {
        var gone = new HashSet<FightMark>();
        foreach (var button in fight.Marks.Where(m => IsBurstButton(m.Id) && m.Type is FightMarkTypes.SkillUsed or FightMarkTypes.SkillReady).GroupBy(m => m.Id))
        {
            FightMark? used = null;
            foreach (var mark in button.OrderBy(m => m.Seconds))
            {
                if (mark.Type == FightMarkTypes.SkillReady && used is { } use && mark.Seconds - use.Seconds < ReadyAgain)
                {
                    gone.Add(use);
                    gone.Add(mark);
                }
                used = mark.Type == FightMarkTypes.SkillUsed ? mark : null;
            }
        }
        return gone.Count == 0 ? fight : fight with { Marks = [.. fight.Marks.Where(m => !gone.Contains(m))] };
    }

    /// <summary>
    /// Each window runs from the use for the burst's length, until the next one or the fight's end at most, so no damage
    /// counts twice. The buff icons tell which burst it was where the buttons don't, and make a window where no use was
    /// read. A burst wins: a mini burst that overlaps one isn't a window.
    /// </summary>
    /// <param name="buffs">Every bar of the fight, also those of the bursts' buffs.</param>
    /// <param name="rules">What the player says a burst is. One that starts with something else than its button is found from that alone.</param>
    public static IReadOnlyList<BurstWindow> Find(SavedFight fight, IReadOnlyList<BarRow> buffs, BurstRules rules)
    {
        List<Span> Up(string buff) => [.. buffs.Where(b => BurstCooldowns.IsBuff(b.Id, buff)).SelectMany(b => b.Bars)];
        var (burstUp, miniUp) = (Up(BurstCooldowns.BurstBuff), Up(BurstCooldowns.MiniBurstBuff));
        static bool Came(List<Span> up, double use) => up.Exists(b => b.From >= use - 1 && b.From <= use + BuffWithin);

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
        // The mini burst's buff alone only tells if the burst's is known to be read, as it was at another time in this fight.
        var windows = uses.Select(u => new BurstWindow(
            Came(burstUp, u.At) ? BurstKind.Burst
                : u.Kind == BurstKind.Unknown && burstUp.Count > 0 && Came(miniUp, u.At) && u.At + BuffWithin <= fight.Seconds ? BurstKind.MiniBurst : u.Kind,
            new Span(u.At, u.At))).Select(w => w with { Time = From(w.Time.From, w.Kind, buffs, rules).Time }).ToList();
        AddUnseen(burstUp, BurstKind.Burst);
        AddUnseen(miniUp, BurstKind.MiniBurst);

        // Only now: the buttons tell a mini burst from a burst even if just one of them counts.
        List<BurstWindow> own = [.. new[] { BurstKind.Burst, BurstKind.MiniBurst }.Where(k => rules.Of(k).Start is not null).SelectMany(k => FromStart(fight, buffs, k, rules))];
        windows.RemoveAll(w => w.Kind != BurstKind.Unknown ? rules.Of(w.Kind).Start is not null
            : (rules.Burst.Start is not null && rules.MiniBurst.Start is not null) || own.Exists(o => o.Time.Overlap(w.Time) > 0));
        windows.AddRange(own);

        var bursts = windows.Where(w => w.Kind == BurstKind.Burst).ToList();
        windows = [.. windows.Where(w => w.Kind == BurstKind.Burst || !bursts.Exists(b => b.Time.Overlap(w.Time) > 0)).OrderBy(w => w.Time.From)];
        for (var i = 0; i < windows.Count; i++)
        {
            var end = Math.Min(windows[i].Time.To, i + 1 < windows.Count ? windows[i + 1].Time.From : fight.Seconds);
            windows[i] = windows[i] with { Time = windows[i].Time with { To = Math.Min(end, fight.Seconds) } };
        }
        return [.. windows.Where(w => w.Time.To > w.Time.From)];

        void AddUnseen(List<Span> up, BurstKind kind)
        {
            foreach (var buff in up)
            {
                if (!windows.Exists(w => w.Time.Overlap(buff) > 0 && (w.Kind == kind || w.Kind != BurstKind.MiniBurst)))
                {
                    windows.Add(new BurstWindow(kind, rules.Of(kind).End is null ? buff with { To = Math.Min(buff.To, buff.From + rules.Length(kind)) } : From(buff.From, kind, buffs, rules).Time));
                }
            }
        }
    }

    /// <summary>
    /// A burst that starts at a moment. The icon that ends it must be up then or come up within the burst's length in
    /// seconds; else that length counts. One that goes at once is left from before.
    /// </summary>
    private static (Span Time, bool ByIcon) From(double at, BurstKind kind, IReadOnlyList<BarRow> buffs, BurstRules rules)
    {
        var length = rules.Length(kind);
        if (kind != BurstKind.Unknown && rules.Of(kind).End is { } end && buffs.FirstOrDefault(b => b.Id == GraphKeys.IdOf(end)) is { } icon)
        {
            foreach (var up in icon.Bars.OrderBy(b => b.From))
            {
                if (up.From <= at + length && (up.From >= at || up.To - at >= BurstRule.Shortest))
                {
                    return (new Span(at, up.To), true);
                }
            }
        }
        return (new Span(at, at + length), false);
    }

    /// <summary>The burst lasted as long as the rules say, as far as nothing cut it short: until its icon went, or its seconds.</summary>
    internal static double FullLength(double at, BurstKind kind, IReadOnlyList<BarRow> buffs, BurstRules rules) => From(at, kind, buffs, rules).Time.Seconds;

    // From each use of a skill, or each time a buff came up, that isn't in the window before.
    private static List<BurstWindow> FromStart(SavedFight fight, IReadOnlyList<BarRow> buffs, BurstKind kind, BurstRules rules)
    {
        var (rule, length) = (rules.Of(kind), rules.Length(kind));
        var id = GraphKeys.IdOf(rule.Start!);
        var starts = GraphKeys.IsSkill(rule.Start!)
            ? fight.Marks.Where(m => m.Type == FightMarkTypes.SkillUsed && m.Id == id).OrderBy(m => m.Seconds).Select(m => From(m.Seconds, kind, buffs, rules).Time)
            : (buffs.FirstOrDefault(b => b.Id == id)?.Bars ?? []).Select(b => rule.End is not null ? From(b.From, kind, buffs, rules).Time
                : b.From <= 0 ? b with { To = Math.Min(b.To, length) } // up when the fight began: nobody knows since when
                : b with { To = b.From + length });
        var found = new List<BurstWindow>();
        foreach (var time in starts)
        {
            if (found.Count == 0 || time.From >= found[^1].Time.To)
            {
                found.Add(new BurstWindow(kind, time));
            }
        }
        return found;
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

    /// <param name="transitions">Between phases there is nothing to hit: not counted.</param>
    public static IReadOnlyList<Span> Find(ReadCurve total, IReadOnlyList<Span> transitions)
    {
        IEnumerable<Span> left = Find(total);
        foreach (var gone in transitions)
        {
            left = left.SelectMany(s => s.Overlap(gone) > 0 ? new[] { new Span(s.From, gone.From), new Span(gone.To, s.To) } : [s]);
        }
        return [.. left.Where(s => s.Seconds >= MinSeconds)];
    }

    private static List<Span> Find(ReadCurve total)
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
