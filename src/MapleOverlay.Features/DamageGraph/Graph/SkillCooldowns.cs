namespace MapleOverlay.Features.DamageGraph.Graph;

/// <summary>
/// The cooldowns of a fight's skills, where they are always the same. They tell what happened while the quickslots weren't
/// seen; of a skill whose cooldown varies nothing can be said.
/// </summary>
internal static class SkillCooldowns
{
    /// <summary>A cooldown is seen this exactly.</summary>
    public const double Tolerance = 0.5;

    private const int Fewest = 3;
    private const double MostOf = 0.8;

    /// <summary>The seconds from use to ready of each skill for which they are nearly always the same.</summary>
    public static IReadOnlyDictionary<string, double> Steady(SavedFight fight)
    {
        var used = new Dictionary<string, double>(StringComparer.Ordinal);
        var skipped = new Dictionary<string, double>(StringComparer.Ordinal);
        var lengths = new Dictionary<string, List<double>>(StringComparer.Ordinal);
        foreach (var mark in fight.Marks.OrderBy(m => m.Seconds))
        {
            if (mark.Type == FightMarkTypes.SkillsUnseen)
            {
                used.Clear();
            }
            else if (mark.Id is { } id)
            {
                if (mark.Type == FightMarkTypes.SkillUsed)
                {
                    used[id] = mark.Seconds;
                }
                else if (mark.Type == FightMarkTypes.CooldownSkipped)
                {
                    skipped[id] = mark.Seconds;
                }
                else if (mark.Type == FightMarkTypes.SkillReady && used.Remove(id, out var from) && !(skipped.TryGetValue(id, out var at) && at == mark.Seconds))
                {
                    if (!lengths.TryGetValue(id, out var list))
                    {
                        lengths[id] = list = [];
                    }
                    list.Add(mark.Seconds - from);
                }
            }
        }
        var steady = new Dictionary<string, double>(StringComparer.Ordinal);
        foreach (var (id, list) in lengths.Where(l => l.Value.Count >= Fewest))
        {
            list.Sort();
            var middle = list[list.Count / 2];
            if (list.Count(l => Math.Abs(l - middle) <= Tolerance) >= MostOf * list.Count)
            {
                steady[id] = middle;
            }
        }
        return steady;
    }

    /// <summary>
    /// The fight without uses that weren't any: a skill that comes ready after the quickslots were gone for a while can look
    /// as if it was used and reset at that moment. If just its cooldown has passed since the use before, it only came ready.
    /// </summary>
    public static SavedFight WithoutFalseUses(SavedFight fight)
    {
        var steady = Steady(fight);
        var gone = new HashSet<FightMark>();
        foreach (var (id, cooldown) in steady)
        {
            FightMark? last = null;
            var unseen = false;
            var marks = fight.Marks.Where(m => m.Id == id || m.Type == FightMarkTypes.SkillsUnseen).OrderBy(m => m.Seconds).ToList();
            foreach (var mark in marks)
            {
                if (mark.Type == FightMarkTypes.SkillsUnseen)
                {
                    unseen = true;
                }
                else if (mark.Type == FightMarkTypes.SkillUsed)
                {
                    var skip = new FightMark(mark.Seconds, FightMarkTypes.CooldownSkipped, id);
                    if (unseen && last is { } before && Math.Abs(mark.Seconds - before.Seconds - cooldown) <= Tolerance && marks.Contains(skip))
                    {
                        gone.Add(mark);
                        gone.Add(skip);
                        continue;
                    }
                    (last, unseen) = (mark, false);
                }
            }
        }
        return gone.Count == 0 ? fight : fight with { Marks = [.. fight.Marks.Where(m => !gone.Contains(m))] };
    }
}
