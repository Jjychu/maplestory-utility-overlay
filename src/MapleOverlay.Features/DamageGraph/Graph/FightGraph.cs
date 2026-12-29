using MapleOverlay.Features.Common;

namespace MapleOverlay.Features.DamageGraph.Graph;

/// <summary>What was read at one moment of a fight. A number that wasn't read is null.</summary>
internal sealed record Moment(double Seconds, double? PerSecond, double? Total, (int Phase, double Percent)? BossHp, IReadOnlyList<SkillUse> Uses);

/// <summary>Everything the graph window shows of one saved fight, worked out from its readings. Nothing is guessed: what wasn't read is a gap.</summary>
internal sealed class FightGraph
{
    public FightGraph(SavedFight fight)
    {
        ArgumentNullException.ThrowIfNull(fight);
        Fight = fight;
        Total = new ReadCurve(fight.Damage.Select(d => new CurvePoint(d.Seconds, d.Damage)), fight.Seconds);
        PerSecond = DamagePerSecond.Lines(Total, Dps);
        Hp = new BossPhases(fight.BossHp, fight.Seconds);
        var bars = BarRow.Find(fight);
        Bursts = BurstWindows.Find(fight, bars);
        Bars = [.. bars.Where(b => !BurstCooldowns.IsBurstBuff(b.Id))]; // those are the windows
        Uses = SkillUse.Find(fight);
        SkillIds = [.. Uses.Select(u => u.Id).Distinct().OrderBy(id => id.TrimEnd([.. "0123456789"]), StringComparer.Ordinal).ThenBy(id => id.Length).ThenBy(id => id, StringComparer.Ordinal)];
        NoDamage = StillTimes.Find(Total);
        Rows = TableRow.Build(fight.Seconds, Total, Hp, Bursts, Bars.FirstOrDefault(b => b.Id is null)?.Bars ?? []);
    }

    public SavedFight Fight { get; }

    /// <summary>The damage done so far.</summary>
    public ReadCurve Total { get; }

    /// <summary>How <see cref="PerSecond"/> is counted.</summary>
    public DpsWay Dps { get; private set; } = new(DpsWay.AtFirst);

    public IReadOnlyList<IReadOnlyList<CurvePoint>> PerSecond { get; private set; }

    public BossPhases Hp { get; }

    public IReadOnlyList<BurstWindow> Bursts { get; }

    public IReadOnlyList<BarRow> Bars { get; }

    /// <summary>Where the damage was read and didn't go up for a while.</summary>
    public IReadOnlyList<Span> NoDamage { get; }

    public IReadOnlyList<SkillUse> Uses { get; }

    /// <summary>The skills used, each once, in an order that doesn't depend on when they were used.</summary>
    public IReadOnlyList<string> SkillIds { get; }

    public IReadOnlyList<TableRow> Rows { get; }

    public void Count(DpsWay way)
    {
        if (way != Dps)
        {
            (Dps, PerSecond) = (way, DamagePerSecond.Lines(Total, way));
        }
    }

    /// <summary>The average damage per second over a gap, from the totals on both sides of it; null without one of them.</summary>
    public double? AverageOver(Span gap) =>
        !Total.IsEmpty && gap.From >= Total.First.Seconds && gap.To <= Total.Last.Seconds
        && Total.At(gap.From) is { } before && Total.At(gap.To) is { } after ? (after - before) / gap.Seconds : null;

    /// <param name="near">Uses up to this many seconds away count as made then.</param>
    public Moment At(double seconds, double near = 0.5) => new(
        seconds, DamagePerSecond.At(Total, seconds, Dps), Total.At(seconds), Hp.At(seconds),
        [.. Uses.Where(u => Math.Abs(u.Seconds - seconds) <= near)]);

    /// <summary>
    /// The top of the total's scale. The damage and the HP lost start at the same height and end at the same height, so with
    /// the HP upside down the two lines lie on each other when the player did all the damage at the rate the HP fell.
    /// </summary>
    public double TotalScale(bool joined)
    {
        if (Total.IsEmpty || Total.Last.Value <= 0)
        {
            return 1;
        }
        var total = Total.Last.Value;
        if (Hp.IsEmpty || (Hp.Phases.Count > 1 && !joined))
        {
            return total;
        }
        var full = Hp.Full(joined);
        var lost = 1 - (Hp.Phases[^1].Last.Value / full);
        return lost >= 0.1 ? total / lost : total; // hardly any HP gone: the scale would be mostly empty
    }
}
