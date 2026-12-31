namespace MapleOverlay.Features.DamageGraph.Graph;

/// <summary>How a number in the table is to be read when part of the time wasn't seen.</summary>
internal enum Certainty
{
    Exact,
    AtLeast,
    AtMost,
}

/// <summary>A number in the table.</summary>
internal readonly record struct Amount(double Value, Certainty Certainty);

/// <summary>What a table row is about.</summary>
internal enum RowKind
{
    Burst,
    Rest,
    Whole,
}

/// <param name="Burst">Set for <see cref="RowKind.Burst"/>.</param>
/// <param name="Time">When it was; the rest has none.</param>
/// <param name="Damage">Null if it isn't known.</param>
/// <param name="Share">Of the whole fight's damage as far as it was read, 0 to 1.</param>
/// <param name="Bound">Damage done while the boss was bound; null if the damage isn't known.</param>
/// <param name="HpLost">HP points the boss lost, added up over the phases.</param>
/// <param name="NotRead">Seconds of it in which the damage wasn't read.</param>
internal sealed record TableRow(RowKind Kind, BurstKind? Burst, Span? Time, Amount? Damage, Amount? Share, Amount? Bound, Amount? HpLost, double NotRead)
{
    /// <summary>One row for each burst, then the rest and the whole fight.</summary>
    public static IReadOnlyList<TableRow> Build(double length, ReadCurve total, BossPhases hp, IReadOnlyList<BurstWindow> bursts, IReadOnlyList<Span> binds) =>
        Build(new Span(0, length), total, hp, bursts, binds, total.IsEmpty ? null : new Amount(total.Last.Value, DamageIn(total, new Span(0, length))!.Value.Certainty));

    /// <summary>The same for a section of the fight, with shares of the section's damage.</summary>
    /// <param name="bursts">Only as much of each as is in the section.</param>
    public static IReadOnlyList<TableRow> OfSection(Span section, ReadCurve total, BossPhases hp, IReadOnlyList<BurstWindow> bursts, IReadOnlyList<Span> binds) =>
        Build(section, total, hp, bursts, binds, DamageIn(total, section));

    private static List<TableRow> Build(Span fight, ReadCurve total, BossPhases hp, IReadOnlyList<BurstWindow> bursts, IReadOnlyList<Span> binds, Amount? wholeDamage)
    {
        var wholeHp = HpIn(hp, fight);

        var rows = bursts.Select(b =>
        {
            var damage = DamageIn(total, b.Time);
            return new TableRow(RowKind.Burst, b.Kind, b.Time, damage, ShareOf(damage, wholeDamage), BoundIn(total, b.Time, binds), HpIn(hp, b.Time), NotReadIn(total, b.Time));
        }).ToList();

        var whole = new TableRow(RowKind.Whole, null, fight, wholeDamage, ShareOf(wholeDamage, wholeDamage), BoundIn(total, fight, binds), wholeHp, NotReadIn(total, fight));
        if (rows.Count > 0)
        {
            var rest = Less(wholeDamage, rows.Select(r => r.Damage));
            rows.Add(new TableRow(RowKind.Rest, null, null, rest, ShareOf(rest, wholeDamage), Less(whole.Bound, rows.Select(r => r.Bound)), Less(wholeHp, rows.Select(r => r.HpLost)),
                Math.Max(0, whole.NotRead - rows.Sum(r => r.NotRead))));
        }
        rows.Add(whole);
        return rows;
    }

    private static double NotReadIn(ReadCurve total, Span time) => total.Gaps.Sum(g => g.Overlap(time));

    /// <summary>
    /// The damage done in a stretch of the fight. A gap inside it hides nothing, as each reading is a full total; one that
    /// reaches over its edge does, as nobody knows on which side the damage was done.
    /// </summary>
    internal static Amount? DamageIn(ReadCurve total, Span time)
    {
        if (total.IsEmpty)
        {
            return null;
        }
        var certainty = Certainty.Exact;
        // The total counts from the fight's start, so nothing was done before it. The one exception: a first total that
        // came late and is 0 may have been where the counting began.
        var from = time.From <= 0 && (total.First.Value > 0 || total.GapAt(0) is null) ? 0 : total.At(time.From);
        if (from is null)
        {
            certainty = Certainty.AtLeast;
            var end = total.GapAt(time.From)!.Value.To;
            from = end <= time.To ? total.At(end) : null;
        }
        var to = total.At(time.To);
        if (to is null)
        {
            certainty = Certainty.AtLeast;
            var start = total.GapAt(time.To)!.Value.From;
            to = start >= time.From ? total.At(start) : null;
        }
        return from is { } a && to is { } b && b >= a ? new Amount(b - a, certainty) : null;
    }

    /// <summary>The damage done while the boss was bound, in a stretch of the fight.</summary>
    private static Amount? BoundIn(ReadCurve total, Span time, IReadOnlyList<Span> binds)
    {
        if (total.IsEmpty)
        {
            return null;
        }
        var (sum, certainty) = (0d, Certainty.Exact);
        foreach (var bind in binds.Where(b => b.Overlap(time) > 0))
        {
            var damage = DamageIn(total, new Span(Math.Max(bind.From, time.From), Math.Min(bind.To, time.To)));
            sum += damage?.Value ?? 0;
            certainty = damage is { Certainty: Certainty.Exact } ? certainty : Certainty.AtLeast;
        }
        return new Amount(sum, certainty);
    }

    private static Amount? HpIn(BossPhases hp, Span time) =>
        hp.Lost(time) is { } lost ? new Amount(lost.Lost, lost.Complete ? Certainty.Exact : Certainty.AtLeast) : null;

    /// <summary>
    /// Of the damage that was read: a fight, or section, whose total is incomplete still shares out what is known of it.
    /// </summary>
    internal static Amount? ShareOf(Amount? part, Amount? whole) =>
        part is { } p && whole is { Value: > 0 } w
            // Against an incomplete total "at least" would say nothing true: it is simply the part of what was read.
            ? new Amount(p.Value / w.Value, w.Certainty == Certainty.Exact ? p.Certainty : Certainty.Exact)
            : null;

    private static Amount? Less(Amount? whole, IEnumerable<Amount?> parts)
    {
        var list = parts.ToList();
        if (whole is not { } w || list.Any(p => p is null))
        {
            return null;
        }
        var partsExact = list.TrueForAll(p => p!.Value.Certainty == Certainty.Exact);
        Certainty? certainty = (w.Certainty, partsExact) switch
        {
            (Certainty.Exact, true) => Certainty.Exact,
            (Certainty.Exact, false) => Certainty.AtMost,
            (_, true) => Certainty.AtLeast,
            _ => null, // some is missing on both sides
        };
        return certainty is { } c ? new Amount(Math.Max(0, w.Value - list.Sum(p => p!.Value.Value)), c) : null;
    }
}
