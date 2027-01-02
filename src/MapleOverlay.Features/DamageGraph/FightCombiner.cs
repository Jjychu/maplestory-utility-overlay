namespace MapleOverlay.Features.DamageGraph;

/// <summary>
/// Makes one fight of logs that are parts of it: one that ended early and the one begun after it. They follow each other in
/// the order given, the damage going on from the part before. Where a part's time of day is later than the end of the one
/// before, the time between them is a transition; else it follows straight on.
/// </summary>
internal static class FightCombiner
{
    /// <param name="parts">At least one, in the order they are to stand.</param>
    public static SavedFight Combine(IReadOnlyList<SavedFight> parts)
    {
        ArgumentNullException.ThrowIfNull(parts);
        var ordered = parts;
        var first = ordered[0];
        List<DamageReading> damage = [];
        List<HpReading> hp = [];
        List<FightMark> marks = [];
        List<HpStretch> between = [], deleted = [];
        List<double> joined = [], ignored = [];
        List<PhaseName> phases = [];
        var names = new Dictionary<string, string>(StringComparer.Ordinal);
        var pictures = new Dictionary<string, RecordedPicture>(StringComparer.Ordinal);
        var end = 0.0;
        foreach (var part in ordered)
        {
            // Never into the part before, whatever the PC's clock said.
            var at = Math.Max(Math.Round((part.StartedUtc - first.StartedUtc).TotalSeconds, 3), end);
            var done = damage.Count > 0 ? damage[^1].Damage : 0;
            if (part != first)
            {
                if (at > end)
                {
                    between.Add(new HpStretch(end, at));
                }
                marks.Add(new FightMark(at, FightMarkTypes.SkillsUnseen, null));
                marks.Add(new FightMark(at, FightMarkTypes.AnalysisRestarted, null));
            }
            damage.AddRange(part.Damage.Select(d => new DamageReading(d.Seconds + at, d.Damage + done)));
            hp.AddRange(part.BossHp.Select(h => new HpReading(h.Seconds + at, h.Percent)));
            marks.AddRange(part.Marks.Select(m => m with { Seconds = m.Seconds + at }));
            between.AddRange((part.MarkedTransitions ?? []).Select(s => new HpStretch(s.From + at, s.To + at)));
            deleted.AddRange((part.DeletedPhases ?? []).Select(s => new HpStretch(s.From + at, s.To + at)));
            joined.AddRange((part.JoinedPhases ?? []).Select(s => s + at));
            ignored.AddRange((part.IgnoredBursts ?? []).Select(s => s + at));
            phases.AddRange((part.PhaseNames ?? []).Select(n => n with { At = n.At + at }));
            foreach (var (id, name) in part.Names)
            {
                names[id] = name;
            }
            foreach (var (id, picture) in part.Pictures ?? new Dictionary<string, RecordedPicture>())
            {
                pictures[id] = picture;
            }
            end = at + part.Seconds;
        }
        return first with
        {
            Kind = ordered.Any(p => p.Kind == FightKind.Boss) ? FightKind.Boss : FightKind.Run,
            Temporary = false,
            Title = ordered.Select(p => p.Title).FirstOrDefault(t => t is not null),
            Notes = ordered.Select(p => p.Notes).FirstOrDefault(t => t is not null),
            Group = ordered.Select(p => p.Group).FirstOrDefault(t => t is not null),
            Boss = ordered.Select(p => p.Boss).FirstOrDefault(t => t is not null),
            Character = ordered.Select(p => p.Character).FirstOrDefault(t => t is not null),
            RestartsRecorded = ordered.All(p => p.RestartsRecorded),
            Seconds = end,
            Damage = damage,
            BossHp = hp,
            Marks = marks,
            Names = names,
            Pictures = pictures.Count > 0 ? pictures : null,
            MarkedTransitions = between.Count > 0 ? between : null,
            DeletedPhases = deleted.Count > 0 ? deleted : null,
            JoinedPhases = joined.Count > 0 ? joined : null,
            IgnoredBursts = ignored.Count > 0 ? ignored : null,
            PhaseNames = phases.Count > 0 ? phases : null,
        };
    }
}
