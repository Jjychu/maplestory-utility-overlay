using MapleOverlay.Features.DamageGraph.Graph;

namespace MapleOverlay.Features.DamageGraph.Stats;

/// <summary>Works the numbers out from a fight's readings.</summary>
internal sealed partial record FightStats
{
    /// <summary>Less time than this is none: there is no damage per second of it.</summary>
    private const double NoTime = 0.01;

    /// <summary>The use of Origin may be read this much before that of a burst made right after it.</summary>
    private const double ReadBefore = 0.5;

    /// <summary>Outside of bursts less than this is no part of its own, unless a skill was used in it.</summary>
    private const double ShortestPart = 1;

    /// <summary>All of the fight, whatever phases the graph leaves out.</summary>
    /// <param name="sections">Only these stretches of it, taken together; none for all of it.</param>
    /// <param name="outOf">The damage that shares are of; null for that of the sections.</param>
    /// <param name="counting">Null for the usual.</param>
    public static FightStats Of(FightGraph graph, StatChoices choices, IReadOnlyList<Span>? sections = null, Amount? outOf = null, Counting? counting = null)
    {
        ArgumentNullException.ThrowIfNull(graph);
        ArgumentNullException.ThrowIfNull(choices);
        sections = [.. (sections ?? []).OrderBy(s => s.From)];
        // Parts that follow each other are one stretch: a buff that is up from one to the next was up once.
        IReadOnlyList<Span> within = sections.Count == 0 ? [new Span(0, graph.Fight.Seconds)] : Merge(sections);
        counting ??= new Counting();
        IReadOnlyList<Span> gone = counting.LeaveOut ? graph.NoDamage : [];
        var (length, total) = (within.Sum(w => w.Seconds), graph.Total);
        IReadOnlyList<Span> bound = graph.Bars.FirstOrDefault(b => b.Id is null)?.Bars ?? [];
        List<IReadOnlyList<TableRow>> tables = sections.Count == 0 ? [graph.Rows]
            : [.. within.Select(w => TableRow.OfSection(w, total, graph.Hp, [.. graph.Bursts.Where(b => b.Time.Overlap(w) > 0).Select(b => b with { Time = Clip(b.Time, w) })], bound))];
        var rows = tables.SelectMany(t => t.Where(r => r.Kind == RowKind.Burst)).ToList();
        var whole = tables.Count == 1 ? tables[0][^1].Damage : Sum(tables.Select(t => t[^1].Damage));
        var all = outOf ?? whole;
        var notRead = tables.Sum(t => t[^1].NotRead);
        var counted = Counted(within, gone);

        var (bursts, ignored) = BurstsOf(graph, choices, within, rows, all, counting, gone);
        var allBursts = bursts.Where(b => b.Kind == BurstKind.Burst).ToList();
        var inBursts = bursts.ConvertAll(b => b.Damage);
        List<Span> used = [.. within.Select(w => w.To >= graph.Fight.Seconds ? w with { To = double.PositiveInfinity } : w)]; // also at the very end
        var (skills, uses, skips) = SkillsOf(graph, used, gone);
        var still = Inside(graph.NoDamage, within);
        var buffs = BuffsOf(graph, choices).Select(b => (b.Id, Times: Merge(Inside(b.Times, within)))).ToList();
        var binds = buffs.Where(b => b.Id is null).SelectMany(b => b.Times).ToList();

        return new FightStats
        {
            Length = counted,
            WithoutDamage = still.Sum(s => s.Seconds),
            NoDamage = still,
            Sections = sections,
            Parts = PartsOf(graph, within, used, all, skips, gone),
            ReadShare = total.IsEmpty || length <= 0 ? 0 : Math.Clamp(1 - (notRead / length), 0, 1),
            Damage = whole,
            InBursts = inBursts.Count > 0 ? TableRow.ShareOf(Sum(inBursts), all) : total.IsEmpty ? null : new Amount(0, Certainty.Exact),
            Bursts = bursts,
            Ignored = ignored,
            Groups = GroupsOf(bursts),
            AllBursts = allBursts.Count > 0 ? SumOf(allBursts, all) : null,
            Skills = skills,
            Uses = uses,
            HasReadyTimes = graph.Fight.Marks.Any(m => m.Type == FightMarkTypes.SkillReady),
            Buffs = [.. buffs.Select(b => Up(b.Id, b.Times))],
            Details = [.. buffs.Where(b => b.Times.Count > 0).Select(b => new BuffDetail(Up(b.Id, b.Times), [.. b.Times.Select(t => TimeOf(b.Id, t))])
            {
                InBind = b.Id is not null && Inside(b.Times, binds) is { Count: > 0 } both ? Up(b.Id, both) : null,
            })],
        };

        BuffStats Up(string? id, List<Span> time)
        {
            var up = Counted(time, gone);
            var damage = Sum(time.Select(s => TableRow.DamageIn(total, s)));
            return new BuffStats(id, up, counted > 0 ? up / counted : 0) { Damage = damage, DamageShare = TableRow.ShareOf(damage, all) };
        }

        BuffTime TimeOf(string? id, Span time)
        {
            var damage = TableRow.DamageIn(total, time);
            var most = bursts.MaxBy(b => b.Time.Overlap(time));
            return new BuffTime(time, Counted([time], gone), damage, TableRow.ShareOf(damage, all),
                bursts.Sum(b => Counted(Inside([b.Time], [time]), gone)), most is not null && most.Time.Overlap(time) > 0 ? (most.Kind, most.Number) : null)
            {
                Unseen = time.To >= graph.Fight.Seconds || (id is not null && id == choices.Ror && RorTimes(graph, choices).Any(r => r.To == time.To)
                    && graph.Bars.FirstOrDefault(b => b.Id == id)?.Bars.Any(b => b.To == time.To) != true) ? GraphText.WhyNotSeen(time.To, graph.Fight.Seconds) : null,
                Used = UsedIn(graph.Uses.Where(u => IsIn(used, u.Seconds) && IsIn([time], u.Seconds)), skips),
            };
        }
    }

    private static double Counted(IEnumerable<Span> time, IReadOnlyList<Span> gone) => Without(time, gone).Sum(s => s.Seconds);

    /// <summary>The damage per second; null for no time.</summary>
    public static Amount? Rate(Amount? damage, double seconds) => damage is { } d && seconds >= NoTime ? d with { Value = d.Value / seconds } : null;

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
        foreach (var buff in graph.Icons.Where(b => b.Id is not null && b.Id != choices.Ror))
        {
            yield return (buff.Id, buff.Bars);
        }
    }

    /// <summary>
    /// The bursts and the times between them. They are counted over the whole fight, so that they are called the same in a
    /// section. An ignored burst is part of the time around it; the others keep their numbers.
    /// </summary>
    public static IReadOnlyList<(BurstKind? Kind, int Number, Span Time)> PartsOf(FightGraph graph)
    {
        var (parts, between, at) = (new List<(BurstKind?, int, Span)>(), 0, 0d);
        foreach (var (burst, number) in graph.Bursts.Zip(graph.BurstNumbers).Where(b => !graph.IsIgnored(b.First)).OrderBy(b => b.First.Time.From))
        {
            Between(burst.Time.From);
            parts.Add((burst.Kind, number, burst.Time));
            at = Math.Max(at, burst.Time.To);
        }
        Between(graph.Fight.Seconds);
        return parts;

        void Between(double to)
        {
            if (to - at >= ShortestPart || (to > at && graph.Uses.Any(u => u.Seconds >= at && u.Seconds < to)))
            {
                parts.Add((null, ++between, new Span(at, to)));
            }
        }
    }

    private static List<FightPart> PartsOf(FightGraph graph, IReadOnlyList<Span> within, IReadOnlyList<Span> used, Amount? whole, HashSet<SkillUse> skips, IReadOnlyList<Span> gone)
    {
        var parts = PartsOf(graph);
        var uses = graph.Uses.Where(u => IsIn(used, u.Seconds)).ToLookup(u => parts.LastOrDefault(p => p.Time.From <= u.Seconds)); // one at an edge is of the later part
        return [.. parts.SelectMany(p => within.Where(w => p.Time.Overlap(w) > 0).Select(w => (Part: p, Time: Clip(p.Time, w)))).Select(found =>
        {
            var (p, time) = found;
            var damage = TableRow.DamageIn(graph.Total, time);
            return new FightPart(p.Kind, p.Number, time, UsedIn(uses[p], skips))
            {
                Seconds = Counted([time], gone), Damage = damage, Share = TableRow.ShareOf(damage, whole),
            };
        })];
    }

    private static IReadOnlyList<PartUse> UsedIn(IEnumerable<SkillUse> uses, HashSet<SkillUse> skips) =>
        [.. uses.GroupBy(u => u.Id).Select(g => new PartUse(g.Key, g.Count(), g.Count(skips.Contains)))];

    private static bool IsIn(IReadOnlyList<Span> within, double at) => within.Any(w => at >= w.From && at < w.To); // one at an edge is of the later part

    private static Span Clip(Span time, Span to) => new(Math.Max(time.From, to.From), Math.Min(time.To, to.To));

    /// <summary>All parts together: at least that much if one of them isn't known. Null if none is.</summary>
    public static Amount? Sum(IEnumerable<Amount?> parts)
    {
        var list = parts.ToList();
        return list.Exists(p => p is not null)
            ? new Amount(list.Sum(p => p?.Value ?? 0), list.TrueForAll(p => p is { Certainty: Certainty.Exact }) ? Certainty.Exact : Certainty.AtLeast)
            : null;
    }

    /// <returns>Those that count, and those the player wants left out.</returns>
    private static (List<BurstStats> Counted, List<BurstStats> Ignored) BurstsOf(FightGraph graph, StatChoices choices, IReadOnlyList<Span> within, List<TableRow> table, Amount? whole, Counting counting, IReadOnlyList<Span> gone)
    {
        var windows = graph.Bursts;
        var rows = new Queue<TableRow>(table); // one for each window in the sections, in the same order
        var origins = OriginsOf(graph, choices);
        var numbers = new Dictionary<BurstKind, int>();
        var (bursts, ignored) = (new List<BurstStats>(), new List<BurstStats>());
        for (var i = 0; i < windows.Count; i++)
        {
            var (kind, all) = windows[i];
            numbers[kind] = numbers.GetValueOrDefault(kind) + 1;
            if (within.Where(w => w.Overlap(all) > 0).Select(w => (Span?)Clip(all, w)).FirstOrDefault() is not { } time || rows.Count == 0 || rows.Peek().Time != time)
            {
                continue; // not in the section
            }
            var row = rows.Dequeue();
            var withOrigin = origins?[i];
            (graph.IsIgnored(windows[i]) ? ignored : bursts).Add(new BurstStats(kind, numbers[kind], time, withOrigin, Counted([time], gone), row.Damage, TableRow.ShareOf(row.Damage, whole),
                StartOf(all, time, kind == BurstKind.Burst && withOrigin == true ? counting.OriginFirst : counting.First), row.HpLost, null)
            {
                IsWhole = time == all && row.Damage is { Certainty: Certainty.Exact } && graph.IsWhole(kind, all),
                Unseen = graph.UnseenEnds.Contains(all) ? GraphText.WhyNotSeen(all.To, graph.Fight.Seconds) : null,
            });
        }
        var best = bursts.Where(b => b.IsWhole).GroupBy(b => b.Kind).ToDictionary(g => g.Key, g => g.Max(b => b.Damage!.Value.Value));
        return ([.. bursts.Select(b => !b.IsWhole ? b : b with { BelowBest = best[b.Kind] > 0 ? 1 - (b.Damage!.Value.Value / best[b.Kind]) : 0 })], ignored);

        // The first seconds of the burst, not of what a section shows of it.
        BurstStart StartOf(Span all, Span shown, double seconds)
        {
            var end = all.To;
            foreach (var part in Without([all], gone))
            {
                if (part.Seconds >= seconds)
                {
                    end = part.From + seconds;
                    break;
                }
                seconds -= part.Seconds;
            }
            if (end <= shown.From)
            {
                return new BurstStart(0, new Amount(0, Certainty.Exact), null);
            }
            var start = shown with { To = Math.Min(shown.To, end) };
            var damage = TableRow.DamageIn(graph.Total, start);
            return new BurstStart(Counted([start], gone), damage, TableRow.ShareOf(damage, whole));
        }
    }

    /// <summary>For each of the fight's bursts whether Origin was used for it; null if no skill was chosen as Origin.</summary>
    public static IReadOnlyList<bool>? OriginsOf(FightGraph graph, StatChoices choices)
    {
        if (choices.Origin is not { } origin)
        {
            return null;
        }
        var windows = graph.Bursts;
        var uses = graph.Fight.Marks.Where(m => m.Type == FightMarkTypes.SkillUsed && m.Id == origin).Select(m => m.Seconds).ToList();
        return [.. windows.Select((_, i) => uses.Exists(at => IsFor(at, i)))];

        // A use belongs to the window it is in; only one in none may be for the next.
        bool IsFor(double at, int i)
        {
            var time = windows[i].Time;
            return at >= time.From
                ? at <= time.To && !(i + 1 < windows.Count && at >= windows[i + 1].Time.From)
                : at >= time.From - choices.OriginBefore - ReadBefore && !(i > 0 && windows[i - 1].Time.Contains(at));
        }
    }

    /// <summary>What some bursts come to.</summary>
    /// <param name="whole">The damage their share is of.</param>
    public static BurstSum SumOf(IReadOnlyList<BurstStats> bursts, Amount? whole)
    {
        var (damage, first) = (Sum(bursts.Select(b => b.Damage)), Sum(bursts.Select(b => b.Start.Damage)));
        return new BurstSum(bursts.Count, bursts.Sum(b => b.Seconds), damage, TableRow.ShareOf(damage, whole),
            new BurstStart(bursts.Sum(b => b.Start.Seconds), first, TableRow.ShareOf(first, whole)));
    }

    private static List<BurstGroup> GroupsOf(List<BurstStats> bursts) =>
        [.. bursts.Where(b => b.IsWhole && b.Kind != BurstKind.Unknown).GroupBy(b => b.Kind, b => b.Damage!.Value.Value).OrderBy(g => g.Key)
            .Select(g => new BurstGroup(g.Key, g.Count(), g.Average(), g.Max(), g.Min()))];

    /// <summary>When Ring of Restraint was on: as its buff shows, and for the set time from each use without one.</summary>
    private static IEnumerable<Span> RorTimes(FightGraph graph, StatChoices choices)
    {
        if (choices.Ror is not { } ror)
        {
            return [];
        }
        var seen = graph.Bars.FirstOrDefault(b => b.Id == ror)?.Bars ?? [];
        // A buff can be read a little before its use.
        var uses = graph.Uses.Where(u => u.Id == ror && !seen.Any(b => b.From <= u.Seconds + choices.RorSeconds && b.To >= u.Seconds - 1)).Select(u => u.Seconds).ToList();
        return seen.Concat(uses.Select((at, i) => new Span(at, Math.Min(at + choices.RorSeconds, i + 1 < uses.Count ? uses[i + 1] : graph.Fight.Seconds)))
            .Where(t => t.Seconds > 0)).OrderBy(t => t.From);
    }

    /// <returns>The skills, their uses, and all uses in the fight that came after a skipped cooldown.</returns>
    private static (List<SkillStats> Skills, List<SkillUsed> Uses, HashSet<SkillUse> Skips) SkillsOf(FightGraph graph, IReadOnlyList<Span> within, IReadOnlyList<Span> gone)
    {
        var (skips, natural) = (new HashSet<SkillUse>(), new HashSet<SkillUse>());
        var cooldowns = SkillCooldowns.Steady(graph.Fight);
        var marks = graph.Fight.Marks.OrderBy(m => m.Seconds).ToList();
        List<Span> noWait = [.. graph.Hp.Transitions, .. gone]; // the two never overlap
        var bursts = graph.Bursts.Where(b => !graph.IsIgnored(b)).ToList();
        List<SkillStats> skills = [.. graph.SkillIds.Select(id =>
        {
            var uses = graph.Uses.Where(u => u.Id == id && IsIn(within, u.Seconds)).ToList();
            if (IsAscent(graph, id))
            {
                return new SkillStats(id, uses.Count, uses.Count(u => bursts.Exists(b => b.Time.Contains(u.Seconds)))) { HasCharges = true };
            }
            var (ran, skipped, waits) = WaysOf(id, marks, within, skips, natural, cooldowns.TryGetValue(id, out var cooldown) ? cooldown : null, noWait);
            return new SkillStats(id, uses.Count, uses.Count(u => bursts.Exists(b => b.Time.Contains(u.Seconds)))) { OffCooldown = ran, FromSkips = skipped, Waits = SkillWaits.Of(waits) };
        }).Where(s => s.Uses > 0)];
        var isKnown = marks.Exists(m => m.Type == FightMarkTypes.SkillReady);
        List<SkillUsed> used = [.. graph.Uses.Where(u => IsIn(within, u.Seconds)).OrderBy(u => u.Seconds).Select(u =>
            new SkillUsed(u.Id, u.Seconds, IsAscent(graph, u.Id) ? UseWay.Charge : !isKnown ? UseWay.NotSeen : skips.Contains(u) ? UseWay.Skip : natural.Contains(u) ? UseWay.NaturalCooldown : UseWay.NotSeen))];
        return (skills, used, skips);
    }

    // Its slot stays lit until the last charge is gone, so there is no coming ready to see.
    private static bool IsAscent(FightGraph graph, string id) =>
        id == RecordedSkill.AscentId || graph.Fight.Names.GetValueOrDefault(id)?.Contains("Ascent", StringComparison.OrdinalIgnoreCase) == true;

    /// <summary>
    /// How many uses in a section of the fight came after a cooldown that ran out and after one that was skipped; both null
    /// in a fight saved without ready times. And how long it stood ready before each use it was seen coming ready for. How it
    /// came ready, and when, is told by the whole fight.
    /// </summary>
    /// <param name="cooldown">If it is always the same: a skill that is never reset can't have come ready in any other way.</param>
    /// <param name="noWait">Time in which there was nothing to use it on.</param>
    private static (int? Ran, int? Skipped, List<double> Waits) WaysOf(
        string id, List<FightMark> marks, IReadOnlyList<Span> within, HashSet<SkillUse> allSkips, HashSet<SkillUse> allNatural, double? cooldown, IReadOnlyList<Span> noWait)
    {
        const double AtOnce = 1; // ready sooner than this after a use: that use had no cooldown
        double? used = null; // the last use, if nothing was unseen since
        var (ran, skips) = (0, 0);
        bool? skipped = false; // how it came ready, null if that wasn't seen; before its first use it just was
        double? skippedAt = null, before = null, readyAt = null;
        var waits = new List<double>();
        if (marks.Exists(m => m.Id == id && m.Type == FightMarkTypes.CooldownSkipped))
        {
            cooldown = null;
        }
        foreach (var mark in marks)
        {
            if (mark.Type == FightMarkTypes.SkillsUnseen)
            {
                (used, skipped, readyAt) = (null, null, null);
            }
            else if (mark.Id == id && mark.Type == FightMarkTypes.CooldownSkipped)
            {
                skippedAt = mark.Seconds;
            }
            else if (mark.Id == id && mark.Type == FightMarkTypes.SkillReady)
            {
                skipped = skippedAt == mark.Seconds || mark.Seconds - used < AtOnce;
                (used, readyAt) = (null, mark.Seconds);
            }
            else if (mark.Id == id && mark.Type == FightMarkTypes.SkillUsed)
            {
                var counts = IsIn(within, mark.Seconds);
                if (skipped is null && before is null)
                {
                    skipped = false; // the first of the fight: it began ready, so its coming ready is never seen
                }
                if (skipped is null && cooldown is { } full && !(mark.Seconds - before < full - SkillCooldowns.Tolerance))
                {
                    skipped = false;
                }
                before = mark.Seconds;
                ran += counts && skipped == false ? 1 : 0;
                skips += counts && skipped == true ? 1 : 0;
                if (skipped is { } bySkip)
                {
                    (bySkip ? allSkips : allNatural).Add(new SkillUse(mark.Seconds, id));
                }
                if (counts && readyAt is { } since)
                {
                    waits.Add(Counted([new Span(since, mark.Seconds)], noWait));
                }
                (used, skipped, readyAt) = (mark.Seconds, null, null);
            }
        }
        return marks.Exists(m => m.Type == FightMarkTypes.SkillReady) ? (ran, skips, waits) : (null, null, waits);
    }

    private static List<Span> Inside(IEnumerable<Span> spans, IEnumerable<Span> others) =>
        [.. others.SelectMany(o => spans.Where(s => s.Overlap(o) > 0).Select(s => new Span(Math.Max(s.From, o.From), Math.Min(s.To, o.To))))];

    /// <summary>What is left of some stretches, in their order.</summary>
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
