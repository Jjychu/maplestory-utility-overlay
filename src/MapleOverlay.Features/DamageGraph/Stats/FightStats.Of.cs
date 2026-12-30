using MapleOverlay.Features.DamageGraph.Graph;

namespace MapleOverlay.Features.DamageGraph.Stats;

/// <summary>Works the numbers out from a fight's readings.</summary>
internal sealed partial record FightStats
{
    /// <summary>A stretch that is shorter than it should be by no more than this isn't cut short.</summary>
    private const double Tolerance = 0.05;

    /// <summary>The use of Origin may be read this much before that of a burst made right after it.</summary>
    private const double ReadBefore = 0.5;

    /// <summary>Outside of bursts less than this is no part of its own, unless a skill was used in it.</summary>
    private const double ShortestPart = 1;

    /// <summary>All of the fight, whatever phases the graph leaves out.</summary>
    /// <param name="section">Only this much of it.</param>
    public static FightStats Of(FightGraph graph, StatChoices choices, Span? section = null)
    {
        ArgumentNullException.ThrowIfNull(graph);
        ArgumentNullException.ThrowIfNull(choices);
        var within = section ?? new Span(0, graph.Fight.Seconds);
        var (length, total, transitions) = (within.Seconds, graph.Total, Inside(graph.Hp.Transitions, [within]));
        IReadOnlyList<Span> bound = graph.Bars.FirstOrDefault(b => b.Id is null)?.Bars ?? [];
        var rows = section is null ? graph.Rows
            : TableRow.OfSection(within, total, graph.Hp, [.. graph.Bursts.Where(b => b.Time.Overlap(within) > 0).Select(b => b with { Time = Clip(b.Time, within) })], bound);
        var whole = rows[^1];
        var active = Inside(Without(total.Runs.Select(r => new Span(r[0].Seconds, r[^1].Seconds)), [.. graph.Hp.Transitions, .. graph.NoDamage]), [within]);
        var lengthOfPhases = length - transitions.Sum(t => t.Seconds);

        var bursts = BurstsOf(graph, choices, within, rows);
        var inBursts = rows.Where(r => r.Kind == RowKind.Burst).Select(r => r.Damage).ToList();
        var (skills, skips) = SkillsOf(graph, within);

        return new FightStats
        {
            Length = length,
            Section = section,
            Parts = PartsOf(graph, within, whole.Damage, skips),
            ReadShare = total.IsEmpty || length <= 0 ? 0 : Math.Clamp(1 - (whole.NotRead / length), 0, 1),
            Damage = whole.Damage,
            ActiveDps = Rate(total, active),
            ActiveSeconds = active.Sum(a => a.Seconds),
            InBursts = inBursts.Count > 0 ? TableRow.ShareOf(Sum(inBursts), whole.Damage) : total.IsEmpty ? null : new Amount(0, Certainty.Exact),
            Bursts = bursts,
            Groups = GroupsOf(bursts),
            Skills = skills,
            HasReadyTimes = graph.Fight.Marks.Any(m => m.Type == FightMarkTypes.SkillReady),
            Buffs = [.. BuffsOf(graph, choices).Select(b =>
            {
                var time = Merge(Inside(b.Times, [within]));
                var up = Without(time, transitions).Sum(s => s.Seconds);
                var damage = Sum(time.Select(s => TableRow.DamageIn(total, s)));
                return new BuffStats(b.Id, up, lengthOfPhases > 0 ? up / lengthOfPhases : 0) { Damage = damage, DamageShare = TableRow.ShareOf(damage, whole.Damage) };
            })],
        };
    }

    // The bind, Ring of Restraint and the buffs of the fight, with the times each was up.
    private static IEnumerable<(string? Id, IEnumerable<Span> Times)> BuffsOf(FightGraph graph, StatChoices choices)
    {
        if (graph.Bars.FirstOrDefault(b => b.Id is null) is { } bind)
        {
            yield return (null, bind.Bars);
        }
        var ror = RorTimes(graph, choices).ToList();
        if (ror.Count > 0)
        {
            yield return (choices.Ror, ror);
        }
        foreach (var buff in graph.Bars.Where(b => b.Id is not null && b.Id != choices.Ror))
        {
            yield return (buff.Id, buff.Bars);
        }
    }

    /// <summary>The bursts and the times between them. They are counted over the whole fight, so that they are called the same in a section.</summary>
    public static IReadOnlyList<(BurstKind? Kind, int Number, Span Time)> PartsOf(FightGraph graph)
    {
        var (parts, numbers, at) = (new List<(BurstKind?, int, Span)>(), new Dictionary<int, int>(), 0d);
        foreach (var burst in graph.Bursts.OrderBy(b => b.Time.From))
        {
            Between(burst.Time.From);
            Add(burst.Kind, burst.Time);
            at = Math.Max(at, burst.Time.To);
        }
        Between(graph.Fight.Seconds);
        return parts;

        void Between(double to)
        {
            if (to - at >= ShortestPart || (to > at && graph.Uses.Any(u => u.Seconds >= at && u.Seconds < to)))
            {
                Add(null, new Span(at, to));
            }
        }

        void Add(BurstKind? kind, Span time)
        {
            var key = kind is { } k ? (int)k : -1;
            parts.Add((kind, numbers[key] = numbers.GetValueOrDefault(key) + 1, time));
        }
    }

    private static List<FightPart> PartsOf(FightGraph graph, Span within, Amount? whole, HashSet<SkillUse> skips)
    {
        var parts = PartsOf(graph);
        var uses = graph.Uses.Where(u => within.Contains(u.Seconds)).ToLookup(u => parts.LastOrDefault(p => p.Time.From <= u.Seconds)); // one at an edge is of the later part
        return [.. parts.Where(p => p.Time.Overlap(within) > 0).Select(p =>
        {
            var time = Clip(p.Time, within);
            var damage = TableRow.DamageIn(graph.Total, time);
            return new FightPart(p.Kind, p.Number, time, [.. uses[p].GroupBy(u => u.Id).Select(g => new PartUse(g.Key, g.Count(), g.Count(skips.Contains)))])
            {
                Damage = damage, Share = TableRow.ShareOf(damage, whole),
            };
        })];
    }

    private static Span Clip(Span time, Span to) => new(Math.Max(time.From, to.From), Math.Min(time.To, to.To));

    /// <summary>All parts together: at least that much if one of them isn't known. Null if none is.</summary>
    private static Amount? Sum(IEnumerable<Amount?> parts)
    {
        var list = parts.ToList();
        return list.Exists(p => p is not null)
            ? new Amount(list.Sum(p => p?.Value ?? 0), list.TrueForAll(p => p is { Certainty: Certainty.Exact }) ? Certainty.Exact : Certainty.AtLeast)
            : null;
    }

    private static List<BurstStats> BurstsOf(FightGraph graph, StatChoices choices, Span within, IReadOnlyList<TableRow> table)
    {
        var windows = graph.Bursts;
        var rows = new Queue<TableRow>(table.Where(r => r.Kind == RowKind.Burst)); // one for each window in the section, in the same order
        var origins = choices.Origin is { } origin
            ? graph.Fight.Marks.Where(m => m.Type == FightMarkTypes.SkillUsed && m.Id == origin).Select(m => m.Seconds).ToList() : null;
        var numbers = new Dictionary<BurstKind, int>();
        var bursts = new List<BurstStats>();
        for (var i = 0; i < windows.Count; i++)
        {
            var (kind, all) = windows[i];
            numbers[kind] = numbers.GetValueOrDefault(kind) + 1;
            var (time, window) = (Clip(all, within), i);
            if (rows.Count == 0 || rows.Peek().Time != time)
            {
                continue; // not in the section
            }
            var row = rows.Dequeue();
            bursts.Add(new BurstStats(kind, numbers[kind], time, origins?.Exists(at => IsFor(at, window)), row.Damage, row.Share,
                [.. Openings.Select(o => time.From == all.From && time.Seconds >= o - Tolerance ? TableRow.DamageIn(graph.Total, time with { To = Math.Min(time.To, time.From + o) }) : null)],
                row.HpLost, null) { IsWhole = time == all && row.Damage is { Certainty: Certainty.Exact } && graph.IsWhole(kind, all) });
        }
        var best = bursts.Where(b => b.IsWhole).GroupBy(b => b.Kind).ToDictionary(g => g.Key, g => g.Max(b => b.Damage!.Value.Value));
        return [.. bursts.Select(b => !b.IsWhole ? b : b with { BelowBest = best[b.Kind] > 0 ? 1 - (b.Damage!.Value.Value / best[b.Kind]) : 0 })];

        // A use belongs to the window it is in; only one in none may be for the next.
        bool IsFor(double at, int i)
        {
            var time = windows[i].Time;
            return at >= time.From
                ? at <= time.To && !(i + 1 < windows.Count && at >= windows[i + 1].Time.From)
                : at >= time.From - choices.OriginBefore - ReadBefore && !(i > 0 && windows[i - 1].Time.Contains(at));
        }
    }

    private static List<BurstGroup> GroupsOf(List<BurstStats> bursts) =>
        [.. bursts.Where(b => b.IsWhole && b.Kind != BurstKind.Unknown).GroupBy(b => b.Kind, b => b.Damage!.Value.Value).OrderBy(g => g.Key)
            .Select(g => new BurstGroup(g.Key, g.Count(), g.Average(), g.Max(), g.Min()))];

    /// <summary>When Ring of Restraint was on: as its buff shows, or for as long as it lasts from each use.</summary>
    private static IEnumerable<Span> RorTimes(FightGraph graph, StatChoices choices)
    {
        if (choices.Ror is not { } ror)
        {
            return [];
        }
        if (graph.Bars.FirstOrDefault(b => b.Id == ror) is { } row)
        {
            return row.Bars;
        }
        var uses = graph.Uses.Where(u => u.Id == ror).Select(u => u.Seconds).ToList();
        return uses.Select((at, i) => new Span(at, Math.Min(at + choices.RorSeconds, i + 1 < uses.Count ? uses[i + 1] : graph.Fight.Seconds)))
            .Where(t => t.Seconds > 0);
    }

    /// <returns>The skills, and all uses in the fight that came after a skipped cooldown.</returns>
    private static (List<SkillStats> Skills, HashSet<SkillUse> Skips) SkillsOf(FightGraph graph, Span within)
    {
        var skips = new HashSet<SkillUse>();
        var marks = graph.Fight.Marks.OrderBy(m => m.Seconds).ToList();
        List<SkillStats> skills = [.. graph.SkillIds.Select(id =>
        {
            var uses = graph.Uses.Where(u => u.Id == id && within.Contains(u.Seconds)).ToList();
            var (ran, skipped) = WaysOf(id, marks, within, skips);
            return new SkillStats(id, uses.Count, uses.Count(u => graph.Bursts.Any(b => b.Time.Contains(u.Seconds)))) { OffCooldown = ran, FromSkips = skipped };
        }).Where(s => s.Uses > 0)];
        return (skills, skips);
    }

    /// <summary>
    /// How many uses in a section of the fight came after a cooldown that ran out and after one that was skipped; both null
    /// if the skill was never seen coming ready. How it came ready is told by the whole fight.
    /// </summary>
    private static (int? Ran, int? Skipped) WaysOf(string id, List<FightMark> marks, Span within, HashSet<SkillUse> allSkips)
    {
        const double AtOnce = 1; // ready sooner than this after a use: that use had no cooldown
        double? used = null; // the last use, if nothing was unseen since
        var (ran, skips, seenReady) = (0, 0, false);
        bool? skipped = false; // how it came ready, null if that wasn't seen; before its first use it just was
        double? skippedAt = null;
        foreach (var mark in marks)
        {
            if (mark.Type == FightMarkTypes.SkillsUnseen)
            {
                (used, skipped) = (null, null);
            }
            else if (mark.Id == id && mark.Type == FightMarkTypes.CooldownSkipped)
            {
                skippedAt = mark.Seconds;
            }
            else if (mark.Id == id && mark.Type == FightMarkTypes.SkillReady)
            {
                skipped = skippedAt == mark.Seconds || mark.Seconds - used < AtOnce;
                (seenReady, used) = (true, null);
            }
            else if (mark.Id == id && mark.Type == FightMarkTypes.SkillUsed)
            {
                var counts = within.Contains(mark.Seconds);
                ran += counts && skipped == false ? 1 : 0;
                skips += counts && skipped == true ? 1 : 0;
                if (skipped == true)
                {
                    allSkips.Add(new SkillUse(mark.Seconds, id));
                }
                (used, skipped) = (mark.Seconds, null);
            }
        }
        return seenReady ? (ran, skips) : (null, null);
    }

    /// <summary>Damage per second in stretches that were read from end to end; null for less than a second.</summary>
    private static double? Rate(ReadCurve total, List<Span> read)
    {
        var seconds = read.Sum(s => s.Seconds);
        return seconds >= DamagePerSecond.MinRead - 1e-9 ? read.Sum(s => total.At(s.To)!.Value - total.At(s.From)!.Value) / seconds : null;
    }

    private static List<Span> Inside(IEnumerable<Span> spans, IEnumerable<Span> others) =>
        [.. others.SelectMany(o => spans.Where(s => s.Overlap(o) > 0).Select(s => new Span(Math.Max(s.From, o.From), Math.Min(s.To, o.To))))];

    private static List<Span> Without(IEnumerable<Span> spans, IEnumerable<Span> taken)
    {
        List<Span> left = [.. spans.Where(s => s.Seconds > 0)];
        foreach (var gone in taken)
        {
            left = [.. left.SelectMany(s => s.Overlap(gone) > 0 ? new[] { new Span(s.From, gone.From), new Span(gone.To, s.To) } : [s]).Where(s => s.Seconds > 0)];
        }
        return left;
    }

    private static List<Span> Merge(IEnumerable<Span> spans)
    {
        var merged = new List<Span>();
        foreach (var span in spans.OrderBy(s => s.From))
        {
            if (merged.Count > 0 && span.From <= merged[^1].To)
            {
                merged[^1] = merged[^1] with { To = Math.Max(merged[^1].To, span.To) };
                continue;
            }
            merged.Add(span);
        }
        return merged;
    }
}
