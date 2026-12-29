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
        List<DamageStretch> binds = [.. Inside(bound, [within]).Select(b => Stretch(graph, b, whole.Damage))];
        List<DamageStretch> ror = [.. Inside(RorTimes(graph, choices), [within]).Select(t => Stretch(graph, t, whole.Damage))];
        var (bindDamage, rorDamage) = (Sum(binds.Select(b => b.Damage)), Sum(ror.Select(r => r.Damage)));

        var (skills, skips) = SkillsOf(graph, within);

        return new FightStats
        {
            Length = length,
            Section = section,
            Parts = PartsOf(graph, within, skips),
            ReadShare = total.IsEmpty || length <= 0 ? 0 : Math.Clamp(1 - (whole.NotRead / length), 0, 1),
            Damage = whole.Damage,
            Dps = lengthOfPhases > 0 ? whole.Damage?.Value / lengthOfPhases : null,
            ActiveDps = Rate(total, active),
            ActiveSeconds = active.Sum(a => a.Seconds),
            BurstShare = ShareIn(BurstKind.Burst),
            MiniBurstShare = ShareIn(BurstKind.MiniBurst),
            UnknownShare = graph.Bursts.Any(b => b.Kind == BurstKind.Unknown && b.Time.Overlap(within) > 0) ? ShareIn(BurstKind.Unknown) : null,
            OutsideShare = (rows.FirstOrDefault(r => r.Kind == RowKind.Rest) ?? whole).Share,
            BurstDps = Rate(total, Inside(active, TimesOf(BurstKind.Burst))),
            MiniBurstDps = Rate(total, Inside(active, TimesOf(BurstKind.MiniBurst))),
            NormalDps = Rate(total, Without(active, graph.Bursts.Select(b => b.Time))),
            Bursts = bursts,
            Groups = GroupsOf(bursts),
            Binds = binds,
            BindSeconds = Merge(binds.Select(b => b.Time)).Sum(b => b.Seconds),
            BindDamage = bindDamage,
            BindShare = TableRow.ShareOf(bindDamage, whole.Damage),
            Ror = ror,
            RorDamage = rorDamage,
            RorShare = TableRow.ShareOf(rorDamage, whole.Damage),
            NoDamage = section is null ? graph.NoDamage : [.. Inside(graph.NoDamage, [within]).Where(s => s.Seconds >= StillTimes.MinSeconds)],
            Skills = skills,
            HasReadyTimes = graph.Fight.Marks.Any(m => m.Type == FightMarkTypes.SkillReady),
            Buffs = [.. graph.Bars.Where(b => b.Id is not null).Select(b =>
            {
                var up = Without(Inside(b.Bars, [within]), transitions).Sum(s => s.Seconds);
                return new BuffStats(b.Id!, up, lengthOfPhases > 0 ? up / lengthOfPhases : 0);
            })],
        };

        IEnumerable<Span> TimesOf(BurstKind kind) => graph.Bursts.Where(b => b.Kind == kind).Select(b => b.Time);

        Amount? ShareIn(BurstKind kind)
        {
            if (total.IsEmpty)
            {
                return null;
            }
            var ofKind = rows.Where(r => r.Burst == kind).ToList();
            return ofKind.Count == 0 ? new Amount(0, Certainty.Exact) : TableRow.ShareOf(Sum(ofKind.Select(r => r.Damage)), whole.Damage);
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

    private static List<FightPart> PartsOf(FightGraph graph, Span within, HashSet<SkillUse> skips)
    {
        var parts = PartsOf(graph);
        var uses = graph.Uses.Where(u => within.Contains(u.Seconds)).ToLookup(u => parts.LastOrDefault(p => p.Time.From <= u.Seconds)); // one at an edge is of the later part
        return [.. parts.Where(p => p.Time.Overlap(within) > 0).Select(p =>
            new FightPart(p.Kind, p.Number, Clip(p.Time, within), [.. uses[p].GroupBy(u => u.Id).Select(g => new PartUse(g.Key, g.Count(), g.Count(skips.Contains)))]))];
    }

    private static Span Clip(Span time, Span to) => new(Math.Max(time.From, to.From), Math.Min(time.To, to.To));

    private static DamageStretch Stretch(FightGraph graph, Span time, Amount? whole)
    {
        var damage = TableRow.DamageIn(graph.Total, time);
        return new DamageStretch(time, damage, TableRow.ShareOf(damage, whole)) { InBurst = graph.Bursts.Sum(b => b.Time.Overlap(time)) };
    }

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

    private static List<BurstGroup> GroupsOf(List<BurstStats> bursts)
    {
        var big = bursts.Where(b => b.Kind == BurstKind.Burst).ToList();
        var groups = new List<(string Name, IEnumerable<BurstStats> Bursts)> { ("Bursts", big) };
        if (big.Exists(b => b.WithOrigin == true) && big.Exists(b => b.WithOrigin == false))
        {
            groups.Add(("With Origin", big.Where(b => b.WithOrigin == true)));
            groups.Add(("Without Origin", big.Where(b => b.WithOrigin == false)));
        }
        groups.Add(("Mini bursts", bursts.Where(b => b.Kind == BurstKind.MiniBurst)));
        return [.. groups.Select(g => (g.Name, Bursts: g.Bursts.Where(b => b.IsWhole).ToList())).Where(g => g.Bursts.Count > 0).Select(g =>
        {
            var damage = g.Bursts.Select(b => b.Damage!.Value.Value).ToList();
            return new BurstGroup(g.Name, damage.Count, damage.Average(), damage.Max(), damage.Min(),
                [.. Openings.Select((_, i) => g.Bursts.Average(b => b.Opening[i] is { Certainty: Certainty.Exact } o ? o.Value : (double?)null))]);
        })];
    }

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
            var (delay, missed, ran, skipped) = WaitsOf(id, marks, graph.Hp.Transitions, graph.Fight.Seconds, within, skips);
            return new SkillStats(id, uses.Count, uses.Count(u => graph.Bursts.Any(b => b.Time.Contains(u.Seconds))), delay, missed) { OffCooldown = ran, FromSkips = skipped };
        }).Where(s => s.Uses > 0 || s.Missed > 0)]; // in a section also one that only stood ready
        return (skills, skips);
    }

    /// <summary>
    /// How long a skill stood ready before it was used, how many uses would have fitted in all the time it stood ready, and
    /// how many uses came after a cooldown that ran out and after one that was skipped; all of this in a section of the
    /// fight. How long the cooldown is and how the skill came ready is told by the whole fight.
    /// </summary>
    private static (double? Delay, int? Missed, int? Ran, int? Skipped) WaitsOf(string id, List<FightMark> marks, IReadOnlyList<Span> transitions, double length, Span within, HashSet<SkillUse> allSkips)
    {
        const double Skipped = 1; // ready sooner than this after a use: that use had no cooldown
        var (delays, cooldowns) = (new List<double>(), new List<double>());
        double? ready = null, used = null; // the last mark of the skill, if nothing was unseen since
        var (ran, skips, seenReady) = (0, 0, false);
        bool? skipped = false; // how it came ready, null if that wasn't seen; before its first use it just was
        double? skippedAt = null;
        double? stood = null; // seconds ready in the section, null if it never was as far as was seen
        foreach (var mark in marks)
        {
            if (mark.Type == FightMarkTypes.SkillsUnseen)
            {
                (ready, used, skipped) = (null, null, null);
            }
            else if (mark.Id == id && mark.Type == FightMarkTypes.CooldownSkipped)
            {
                skippedAt = mark.Seconds;
            }
            else if (mark.Id == id && mark.Type == FightMarkTypes.SkillReady)
            {
                skipped = skippedAt == mark.Seconds || mark.Seconds - used < Skipped;
                seenReady = true;
                if (used is { } last && skipped == false)
                {
                    cooldowns.Add(mark.Seconds - last);
                }
                (ready, used) = (mark.Seconds, null);
            }
            else if (mark.Id == id && mark.Type == FightMarkTypes.SkillUsed)
            {
                var counts = within.Contains(mark.Seconds);
                if (ready is { } since)
                {
                    Stand(since, mark.Seconds);
                    if (counts)
                    {
                        delays.Add(Standing(since, mark.Seconds));
                    }
                }
                ran += counts && skipped == false ? 1 : 0;
                skips += counts && skipped == true ? 1 : 0;
                if (skipped == true)
                {
                    allSkips.Add(new SkillUse(mark.Seconds, id));
                }
                (ready, used, skipped) = (null, mark.Seconds, null);
            }
        }
        double? delay = delays.Count > 0 ? delays.Average() : null;
        if (ready is { } open)
        {
            Stand(open, length);
        }
        if (cooldowns.Count == 0 || stood is not { } standing)
        {
            return (delay, null, seenReady ? ran : null, seenReady ? skips : null);
        }
        cooldowns.Sort();
        var cooldown = (cooldowns[(cooldowns.Count - 1) / 2] + cooldowns[cooldowns.Count / 2]) / 2;
        return (delay, (int)Math.Floor((standing / cooldown) + 1e-9), ran, skips); // the sums may be a hair below a whole number

        void Stand(double from, double to)
        {
            var part = Clip(new Span(from, to), within);
            if (part.Seconds >= 0)
            {
                stood = (stood ?? 0) + Standing(part.From, part.To);
            }
        }

        double Standing(double from, double to) => to - from - transitions.Sum(t => t.Overlap(new Span(from, to)));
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
