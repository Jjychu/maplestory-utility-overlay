using MapleOverlay.Features.DamageGraph.Graph;

namespace MapleOverlay.Features.DamageGraph.Stats;

/// <summary>Works the numbers out from a fight's readings.</summary>
internal sealed partial record FightStats
{
    private const double BestSeconds = 30;

    /// <summary>A stretch that is shorter than it should be by no more than this isn't cut short.</summary>
    private const double Tolerance = 0.05;

    /// <summary>The use of Origin may be read this much before that of a burst made right after it.</summary>
    private const double ReadBefore = 0.5;

    /// <summary>All of the fight, whatever phases the graph leaves out.</summary>
    public static FightStats Of(FightGraph graph, StatChoices choices)
    {
        ArgumentNullException.ThrowIfNull(graph);
        ArgumentNullException.ThrowIfNull(choices);
        var (length, total, transitions) = (graph.Fight.Seconds, graph.Total, graph.Hp.Transitions);
        var whole = graph.Rows[^1];
        var active = Without(total.Runs.Select(r => new Span(r[0].Seconds, r[^1].Seconds)), [.. transitions, .. graph.NoDamage]);
        var lengthOfPhases = length - transitions.Sum(t => t.Seconds);

        var bursts = BurstsOf(graph, choices);
        List<DamageStretch> binds = [.. (graph.Bars.FirstOrDefault(b => b.Id is null)?.Bars ?? []).Select(b => Stretch(graph, b))];
        List<DamageStretch> ror = [.. RorTimes(graph, choices).Select(t => Stretch(graph, t))];
        var (bindDamage, rorDamage) = (Sum(binds.Select(b => b.Damage)), Sum(ror.Select(r => r.Damage)));

        return new FightStats
        {
            Length = length,
            ReadShare = total.IsEmpty || length <= 0 ? 0 : Math.Clamp(1 - (whole.NotRead / length), 0, 1),
            Damage = whole.Damage,
            Dps = lengthOfPhases > 0 ? whole.Damage?.Value / lengthOfPhases : null,
            ActiveDps = Rate(total, active),
            ActiveSeconds = active.Sum(a => a.Seconds),
            Best30 = BestOf(graph),
            BurstShare = ShareIn(BurstKind.Burst),
            MiniBurstShare = ShareIn(BurstKind.MiniBurst),
            UnknownShare = graph.Bursts.Any(b => b.Kind == BurstKind.Unknown) ? ShareIn(BurstKind.Unknown) : null,
            OutsideShare = (graph.Rows.FirstOrDefault(r => r.Kind == RowKind.Rest) ?? whole).Share,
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
            NoDamage = graph.NoDamage,
            Skills = SkillsOf(graph),
            HasReadyTimes = graph.Fight.Marks.Any(m => m.Type == FightMarkTypes.SkillReady),
            Buffs = [.. graph.Bars.Where(b => b.Id is not null).Select(b =>
            {
                var up = Without(b.Bars, transitions).Sum(s => s.Seconds);
                return new BuffStats(b.Id!, up, lengthOfPhases > 0 ? up / lengthOfPhases : 0);
            })],
            HpPerMinute = whole.HpLost is { } lost && lengthOfPhases > 0 ? lost with { Value = lost.Value * 60 / lengthOfPhases } : null,
        };

        IEnumerable<Span> TimesOf(BurstKind kind) => graph.Bursts.Where(b => b.Kind == kind).Select(b => b.Time);

        Amount? ShareIn(BurstKind kind)
        {
            if (total.IsEmpty)
            {
                return null;
            }
            var rows = graph.Rows.Where(r => r.Burst == kind).ToList();
            return rows.Count == 0 ? new Amount(0, Certainty.Exact) : TableRow.ShareOf(Sum(rows.Select(r => r.Damage)), whole.Damage);
        }
    }

    private static DamageStretch Stretch(FightGraph graph, Span time)
    {
        var damage = TableRow.DamageIn(graph.Total, time);
        return new DamageStretch(time, damage, TableRow.ShareOf(damage, graph.Rows[^1].Damage)) { InBurst = graph.Bursts.Sum(b => b.Time.Overlap(time)) };
    }

    /// <summary>All parts together: at least that much if one of them isn't known. Null if none is.</summary>
    private static Amount? Sum(IEnumerable<Amount?> parts)
    {
        var list = parts.ToList();
        return list.Exists(p => p is not null)
            ? new Amount(list.Sum(p => p?.Value ?? 0), list.TrueForAll(p => p is { Certainty: Certainty.Exact }) ? Certainty.Exact : Certainty.AtLeast)
            : null;
    }

    /// <summary>
    /// The total runs straight from one reading to the next, so the best stretch is one that starts or ends at a reading. One
    /// that starts or ends in a gap isn't looked at: how much was done in it isn't known.
    /// </summary>
    private static DamageStretch? BestOf(FightGraph graph)
    {
        var (total, length) = (graph.Total, graph.Fight.Seconds);
        var starts = total.Runs.SelectMany(r => r).SelectMany(p => new[] { p.Seconds, p.Seconds - BestSeconds }).Append(0).Append(length - BestSeconds);
        var (best, most) = ((Span?)null, double.MinValue);
        foreach (var from in starts.Where(f => f >= 0 && f + BestSeconds <= length).Order())
        {
            var time = new Span(from, from + BestSeconds);
            if (total.At(time.From) is not null && total.At(time.To) is not null && TableRow.DamageIn(total, time) is { } damage && damage.Value > most)
            {
                (best, most) = (time, damage.Value);
            }
        }
        return best is { } found ? Stretch(graph, found) : null;
    }

    private static List<BurstStats> BurstsOf(FightGraph graph, StatChoices choices)
    {
        var windows = graph.Bursts;
        var rows = graph.Rows.Where(r => r.Kind == RowKind.Burst).ToList(); // one for each window, in the same order
        var origins = choices.Origin is { } origin
            ? graph.Fight.Marks.Where(m => m.Type == FightMarkTypes.SkillUsed && m.Id == origin).Select(m => m.Seconds).ToList() : null;
        var best = rows.Where(r => IsWhole(r.Burst!.Value, r.Time!.Value, r.Damage)).GroupBy(r => r.Burst!.Value)
            .ToDictionary(g => g.Key, g => g.Max(r => r.Damage!.Value.Value));
        var numbers = new Dictionary<BurstKind, int>();
        return [.. windows.Select((window, i) =>
        {
            var (kind, time) = window;
            var row = rows[i];
            numbers[kind] = numbers.GetValueOrDefault(kind) + 1;
            return new BurstStats(kind, numbers[kind], time, origins?.Exists(at => IsFor(at, i)), row.Damage, row.Share,
                [.. Openings.Select(o => time.Seconds >= o - Tolerance ? TableRow.DamageIn(graph.Total, time with { To = Math.Min(time.To, time.From + o) }) : null)],
                row.HpLost,
                !IsWhole(kind, time, row.Damage) ? null : best[kind] > 0 ? 1 - (row.Damage!.Value.Value / best[kind]) : 0);
        })];

        // A use belongs to the window it is in; only one in none may be for the next.
        bool IsFor(double at, int i)
        {
            var time = windows[i].Time;
            return at >= time.From
                ? at <= time.To && !(i + 1 < windows.Count && at >= windows[i + 1].Time.From)
                : at >= time.From - choices.OriginBefore - ReadBefore && !(i > 0 && windows[i - 1].Time.Contains(at));
        }
    }

    /// <summary>It lasted as long as its kind does, and its damage is known exactly: it can be compared with others.</summary>
    private static bool IsWhole(BurstKind kind, Span time, Amount? damage) =>
        damage is { Certainty: Certainty.Exact } && kind switch
        {
            BurstKind.Burst => time.Seconds >= BurstWindows.BurstSeconds - Tolerance,
            BurstKind.MiniBurst => time.Seconds >= BurstWindows.MiniBurstSeconds - Tolerance,
            _ => false,
        };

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
        return [.. groups.Select(g => (g.Name, Bursts: g.Bursts.Where(b => IsWhole(b.Kind, b.Time, b.Damage)).ToList())).Where(g => g.Bursts.Count > 0).Select(g =>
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

    private static List<SkillStats> SkillsOf(FightGraph graph)
    {
        var marks = graph.Fight.Marks.OrderBy(m => m.Seconds).ToList();
        return [.. graph.SkillIds.Select(id =>
        {
            var uses = graph.Uses.Where(u => u.Id == id).ToList();
            var (delay, missed) = WaitsOf(id, marks, graph.Hp.Transitions, graph.Fight.Seconds);
            return new SkillStats(id, uses.Count, uses.Count(u => graph.Bursts.Any(b => b.Time.Contains(u.Seconds))), delay, missed);
        })];
    }

    /// <summary>How long a skill stood ready before it was used, and how many uses would have fitted in all the time it stood ready.</summary>
    private static (double? Delay, int? Missed) WaitsOf(string id, List<FightMark> marks, IReadOnlyList<Span> transitions, double length)
    {
        const double Skipped = 1; // ready sooner than this after a use: that use had no cooldown
        var (delays, cooldowns) = (new List<double>(), new List<double>());
        double? ready = null, used = null; // the last mark of the skill, if nothing was unseen since
        foreach (var mark in marks)
        {
            if (mark.Type == FightMarkTypes.SkillsUnseen)
            {
                (ready, used) = (null, null);
            }
            else if (mark.Id == id && mark.Type == FightMarkTypes.SkillReady)
            {
                if (used is { } last && mark.Seconds - last >= Skipped)
                {
                    cooldowns.Add(mark.Seconds - last);
                }
                (ready, used) = (mark.Seconds, null);
            }
            else if (mark.Id == id && mark.Type == FightMarkTypes.SkillUsed)
            {
                if (ready is { } since)
                {
                    delays.Add(Standing(since, mark.Seconds));
                }
                (ready, used) = (null, mark.Seconds);
            }
        }
        double? delay = delays.Count > 0 ? delays.Average() : null;
        if (cooldowns.Count == 0 || (delays.Count == 0 && ready is null))
        {
            return (delay, null);
        }
        cooldowns.Sort();
        var cooldown = (cooldowns[(cooldowns.Count - 1) / 2] + cooldowns[cooldowns.Count / 2]) / 2;
        var standing = delays.Sum() + (ready is { } open ? Standing(open, length) : 0);
        return (delay, (int)Math.Floor((standing / cooldown) + 1e-9)); // the sums may be a hair below a whole number

        double Standing(double from, double to) => to - from - transitions.Sum(t => t.Overlap(new Span(from, to)));
    }

    /// <summary>Damage per second in stretches that were read from end to end; null for less than a second.</summary>
    private static double? Rate(ReadCurve total, List<Span> read)
    {
        var seconds = read.Sum(s => s.Seconds);
        return seconds >= DamagePerSecond.MinRead - 1e-9 ? read.Sum(s => total.At(s.To)!.Value - total.At(s.From)!.Value) / seconds : null;
    }

    private static List<Span> Inside(List<Span> spans, IEnumerable<Span> others) =>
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
