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

    /// <summary>What a burst that ends as an icon goes counts where that wasn't seen, unless the player set another time.</summary>
    public const double BurstIconSeconds = 40, MiniBurstIconSeconds = 30;

    public static bool IsBurstButton(string? id) => id is BurstCooldowns.BurstId or BurstCooldowns.MiniBurstId;

    /// <summary>A burst's buff icon is read this soon after its use.</summary>
    private const double BuffWithin = 4;

    /// <summary>
    /// The burst's own icon can be read this late: seen up to 23 s after the use in saved fights, where many buffs were up.
    /// A mini burst is never followed by a burst this soon, as each puts the other's button on cooldown.
    /// </summary>
    private const double BurstBuffWithin = 25;

    /// <summary>
    /// A burst button that is ready again this soon wasn't used: its cooldown is far longer. Until 2026-12-29 something
    /// bright behind a button could look like its cooldown.
    /// </summary>
    private const double ReadyAgain = 10;

    /// <summary>
    /// A burst's own icon seen up for longer than this was taken for another: it was once "up" for 300 s, and the mini
    /// bursts it covered were lost.
    /// </summary>
    private const double NoBurstLastsSoLong = 90;

    /// <summary>
    /// The fight without the burst icons of other characters, where its own character's were seen too. Until 2026-12-31 every
    /// character's icon was searched, and one could match another buff: a mini burst of 3.5 s that never was.
    /// </summary>
    public static SavedFight WithoutOthersIcons(SavedFight fight)
    {
        bool IsOwn(string id) => id.EndsWith("-" + fight.Character, StringComparison.Ordinal);
        return fight.Character is null || !fight.Marks.Any(m => BurstCooldowns.IsBurstBuff(m.Id) && IsOwn(m.Id!)) ? fight
            : fight with { Marks = [.. fight.Marks.Where(m => !BurstCooldowns.IsBurstBuff(m.Id) || IsOwn(m.Id!) || m.Id is BurstCooldowns.BurstBuff or BurstCooldowns.MiniBurstBuff)] };
    }

    /// <summary>
    /// The fight without uses of the burst buttons that weren't any, nor the ready that followed each, and without a press
    /// that a burst followed at once (<see cref="BurstCooldowns.PressedAgainWithin"/>).
    /// </summary>
    public static SavedFight WithoutFalseUses(SavedFight fight)
    {
        var gone = new HashSet<FightMark>();
        var minis = fight.Marks.Where(m => m.Id == BurstCooldowns.MiniBurstId && m.Type is FightMarkTypes.SkillUsed or FightMarkTypes.SkillReady).OrderBy(m => m.Seconds).ToList();
        // Until 2027-01-02 a burst was marked as the mini burst's button went dark, which can be just before its own came
        // ready. The mini burst's button was up then and cooled from there, or the burst's was still cooling until then.
        bool CameReadyAsUsed(FightMark use, FightMark ready, bool cooling) =>
            use.Id == BurstCooldowns.BurstId && ready.Seconds - use.Seconds <= BurstCooldowns.PairWithin.TotalSeconds
            && minis.LastOrDefault(m => m.Seconds <= use.Seconds) is { Type: FightMarkTypes.SkillReady }
            && (cooling || (minis.FirstOrDefault(m => m.Seconds > use.Seconds) is { Type: FightMarkTypes.SkillReady } next
                && next.Seconds - use.Seconds >= (BurstCooldowns.MiniBurst.From - BurstCooldowns.Slack).TotalSeconds));
        foreach (var button in fight.Marks.Where(m => IsBurstButton(m.Id) && m.Type is FightMarkTypes.SkillUsed or FightMarkTypes.SkillReady).GroupBy(m => m.Id))
        {
            FightMark? used = null;
            var (cooling, before) = (false, false); // the button, now and before the use
            foreach (var mark in button.OrderBy(m => m.Seconds))
            {
                if (mark.Type == FightMarkTypes.SkillUsed)
                {
                    (used, before, cooling) = (mark, cooling, true);
                    continue;
                }
                if (used is { } use && mark.Seconds - use.Seconds < ReadyAgain)
                {
                    if (!CameReadyAsUsed(use, mark, before))
                    {
                        gone.Add(use);
                        gone.Add(mark);
                        cooling = before;
                    }
                }
                else
                {
                    cooling = false;
                }
                used = null;
            }
        }
        var uses = fight.Marks.Where(m => IsBurstButton(m.Id) && m.Type == FightMarkTypes.SkillUsed && !gone.Contains(m)).OrderBy(m => m.Seconds).ToList();
        foreach (var (early, again) in uses.Zip(uses.Skip(1)))
        {
            // Closer together they are two marks of one use, which Find tells apart.
            if (again.Id == BurstCooldowns.BurstId && again.Seconds - early.Seconds is var apart
                && apart > BurstCooldowns.PairWithin.TotalSeconds && apart <= BurstCooldowns.PressedAgainWithin.TotalSeconds)
            {
                gone.Add(early);
            }
        }
        return gone.Count == 0 ? fight : fight with { Marks = [.. fight.Marks.Where(m => !gone.Contains(m))] };
    }

    /// <summary>
    /// A burst button that isn't ready this long after it should have been is on a longer cooldown. After a mini burst both
    /// were seen ready at the same moment.
    /// </summary>
    private const double ReadyLate = 0.5;

    /// <summary>
    /// The fight with a burst in place of each mini burst that the cooldowns show was one: the mini burst's button came ready
    /// again and the burst's didn't, though after a mini burst both do. Until 2027-01-02 a burst whose slot showed the mini
    /// burst's cooldown for a moment was saved as one (<see cref="BurstCooldowns.MiniShownFirst"/>). A mini burst pressed while the burst
    /// was still cooling from an earlier use stays one.
    /// </summary>
    public static SavedFight WithBurstsByReady(SavedFight fight)
    {
        var marks = fight.Marks.Where(m => IsBurstButton(m.Id) && m.Type is FightMarkTypes.SkillUsed or FightMarkTypes.SkillReady).OrderBy(m => m.Seconds).ToList();
        var pair = BurstCooldowns.PairWithin.TotalSeconds;
        var slack = BurstCooldowns.Slack.TotalSeconds;
        var (shortest, longest) = (BurstCooldowns.MiniBurst.From.TotalSeconds - slack, BurstCooldowns.MiniBurst.To.TotalSeconds + slack);
        var full = BurstCooldowns.Burst.To.TotalSeconds;
        var bursts = new HashSet<FightMark>();
        double? lastBurst = null;
        foreach (var use in marks.Where(m => m.Type == FightMarkTypes.SkillUsed))
        {
            var at = use.Seconds;
            if (use.Id == BurstCooldowns.BurstId)
            {
                lastBurst = at;
                continue;
            }
            if (marks.Exists(m => m.Type == FightMarkTypes.SkillUsed && m.Id == BurstCooldowns.BurstId && Math.Abs(m.Seconds - at) <= pair))
            {
                continue; // one use, kind not known: the icons may tell
            }
            double? Ready(string id) => marks.Where(m => m.Type == FightMarkTypes.SkillReady && m.Id == id && m.Seconds > at).Select(m => (double?)m.Seconds).FirstOrDefault();
            if (Ready(BurstCooldowns.MiniBurstId) is not { } mini || mini - at < shortest || mini - at > longest || Ready(BurstCooldowns.BurstId) is not { } burst)
            {
                continue;
            }
            // When the burst's button would be ready at the latest had this been a mini burst. A burst from before the log
            // can't be known; in a boss fight there is none, as cooldowns start over on entering.
            var due = lastBurst is { } last ? Math.Max(mini, last + full)
                : fight.Kind == FightKind.Boss ? mini : Math.Max(mini, at - shortest + full);
            due += ReadyLate;
            var next = marks.Where(m => m.Type == FightMarkTypes.SkillUsed && m.Seconds > at + pair).Select(m => m.Seconds).DefaultIfEmpty(fight.Seconds).First();
            if (burst > due && next > due
                && !fight.Marks.Any(m => m.Type == FightMarkTypes.SkillsUnseen && m.Seconds > at + shortest && m.Seconds < due)) // it could have come ready unseen
            {
                bursts.Add(use);
                lastBurst = at;
            }
        }
        return bursts.Count == 0 ? fight
            : fight with { Marks = [.. fight.Marks.Select(m => bursts.Contains(m) ? m with { Id = BurstCooldowns.BurstId } : m)] };
    }

    /// <summary>
    /// Each window runs from the use for the burst's length, until the next one or the fight's end at most, so no damage
    /// counts twice. The buff icons tell which burst it was where the buttons don't, and make a window where no use was
    /// read. A burst wins: a mini burst that overlaps one isn't a window, unless it comes later than a burst usually lasts:
    /// then the burst's icon was read as up too long, and its set time counts.
    /// </summary>
    /// <param name="buffs">Every bar of the fight, also those of the bursts' buffs.</param>
    /// <param name="rules">What the player says a burst is. One that starts with something else than its button is found from that alone.</param>
    public static IReadOnlyList<BurstWindow> Find(SavedFight fight, IReadOnlyList<BarRow> buffs, BurstRules rules)
    {
        List<Span> Up(string buff) => [.. buffs.Where(b => BurstCooldowns.IsBuff(b.Id, buff)).SelectMany(b => b.Bars)];
        var (burstUp, miniUp) = (Up(BurstCooldowns.BurstBuff), Up(BurstCooldowns.MiniBurstBuff));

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
        // An icon belongs to the last use before it: a mini burst pressed by mistake can be followed by the burst.
        bool Came(List<Span> up, double use, double within = BuffWithin)
        {
            var next = uses.Where(u => u.At > use).Select(u => u.At - 1).DefaultIfEmpty(double.MaxValue).Min();
            return up.Exists(b => b.From >= use - 1 && b.From <= use + within && b.From < Math.Max(next, use));
        }
        // The mini burst's buff alone only tells if the burst's is known to be read, as it was at another time in this fight.
        var windows = uses.Select(u => new BurstWindow(
            // An icon doesn't overrule a button that is what the player goes by.
            (u.Kind == BurstKind.Unknown || !rules.IsByButton(u.Kind)) && Came(burstUp, u.At, BurstBuffWithin) ? BurstKind.Burst
                : u.Kind == BurstKind.Unknown && burstUp.Count > 0 && Came(miniUp, u.At) && u.At + BuffWithin <= fight.Seconds ? BurstKind.MiniBurst : u.Kind,
            new Span(u.At, u.At))).Select(w => w with { Time = From(w.Time.From, w.Kind, buffs, rules, fight.Seconds) }).ToList();
        if (!rules.IsByButton(BurstKind.Burst))
        {
            AddUnseen(burstUp, BurstKind.Burst);
        }
        if (!rules.IsByButton(BurstKind.MiniBurst))
        {
            AddUnseen(miniUp, BurstKind.MiniBurst);
        }

        // Only now: the buttons tell a mini burst from a burst even if just one of them counts.
        List<BurstWindow> own = [.. new[] { BurstKind.Burst, BurstKind.MiniBurst }.Where(k => rules.StartOf(k) is not null).SelectMany(k => FromStart(fight, buffs, k, rules))];
        windows.RemoveAll(w => w.Kind != BurstKind.Unknown ? rules.StartOf(w.Kind) is not null
            : (rules.StartOf(BurstKind.Burst) is not null && rules.StartOf(BurstKind.MiniBurst) is not null) || own.Exists(o => o.Time.Overlap(w.Time) > 0));
        windows.AddRange(own);

        var bursts = windows.Where(w => w.Kind == BurstKind.Burst).ToList();
        windows = [.. windows.Where(w => w.Kind == BurstKind.Burst || !bursts.Exists(b => b.Time.Overlap(w.Time) > 0 && w.Time.From < b.Time.From + rules.Length(BurstKind.Burst))).OrderBy(w => w.Time.From)];
        for (var i = 0; i < windows.Count; i++)
        {
            var (kind, time) = windows[i];
            var end = Math.Min(time.To, fight.Seconds);
            if (i + 1 < windows.Count && windows[i + 1].Time.From is var next && next < end)
            {
                // An icon still up as the next burst came was misread: a burst is long over by then.
                end = Math.Min(next, time.From + rules.Length(kind));
            }
            windows[i] = windows[i] with { Time = time with { To = end } };
        }
        return [.. windows.Where(w => w.Time.To > w.Time.From)];

        void AddUnseen(List<Span> up, BurstKind kind)
        {
            foreach (var read in up)
            {
                var seen = read.Seconds > NoBurstLastsSoLong ? read with { To = read.From + rules.Length(kind) } : read;
                // The mini burst's icon comes with a burst too, and is often read before the burst's own.
                var buff = kind == BurstKind.Burst && miniUp.FirstOrDefault(m => m.From <= seen.From && m.From >= seen.From - BurstBuffWithin) is { Seconds: > 0 } mini
                    ? seen with { From = mini.From } : seen;
                if (!windows.Exists(w => w.Time.Overlap(buff) > 0 && (w.Kind == kind || w.Kind != BurstKind.MiniBurst)))
                {
                    windows.Add(new BurstWindow(kind, rules.Of(kind).End is null ? buff with { To = Math.Min(buff.To, buff.From + rules.Length(kind)) } : From(buff.From, kind, buffs, rules, fight.Seconds)));
                }
            }
        }
    }

    /// <summary>
    /// A burst that starts at a moment. It ends as the icon that ends it is seen to go, however long that is. That icon
    /// must be up then or come up within the set time; one that goes at once is left from before. Else the set time
    /// counts, or as long as the icon was seen up if that is longer.
    /// </summary>
    private static Span From(double at, BurstKind kind, IReadOnlyList<BarRow> buffs, BurstRules rules, double fightEnds)
    {
        var length = rules.Length(kind);
        if (kind != BurstKind.Unknown && rules.Of(kind).End is { } end)
        {
            var isOwn = end == BurstRules.BurstIcon || end == BurstRules.MiniBurstIcon;
            foreach (var up in BurstRules.Up(buffs, end).Where(b => !isOwn || b.Seconds <= NoBurstLastsSoLong).OrderBy(b => b.From))
            {
                if (up.From <= at + length && (up.From >= at || up.To - at >= BurstRule.Shortest))
                {
                    return new Span(at, up.To < fightEnds ? up.To : Math.Max(up.To, at + length));
                }
            }
        }
        return new Span(at, at + length);
    }

    /// <summary>The burst lasted as long as the rules say, as far as nothing cut it short: until its icon went, or its seconds were over.</summary>
    internal static double FullLength(double at, BurstKind kind, IReadOnlyList<BarRow> buffs, BurstRules rules, double fightEnds) => From(at, kind, buffs, rules, fightEnds).Seconds;

    /// <summary>
    /// Whether the burst's end is known: it lasts a set time, or an icon was seen to disappear as it ended (the one that
    /// ends it, or its own). Otherwise its length is an estimate, as it is where the fight ended first.
    /// </summary>
    internal static bool IsEndSeen(BurstWindow burst, IReadOnlyList<BarRow> buffs, BurstRules rules, double fightEnds)
    {
        var own = burst.Kind == BurstKind.Burst ? BurstRules.BurstIcon : BurstRules.MiniBurstIcon;
        return burst.Time.To < fightEnds && burst.Kind != BurstKind.Unknown
            && (rules.Of(burst.Kind).End is null
                || new[] { rules.Of(burst.Kind).End, own }.OfType<string>().SelectMany(key => BurstRules.Up(buffs, key)).Any(up => Math.Abs(up.To - burst.Time.To) < 0.01));
    }

    // From each use of a skill, or each time a buff came up, that isn't in the window before.
    private static List<BurstWindow> FromStart(SavedFight fight, IReadOnlyList<BarRow> buffs, BurstKind kind, BurstRules rules)
    {
        var (rule, length) = (rules.Of(kind), rules.Length(kind));
        var id = GraphKeys.IdOf(rule.Start!);
        var starts = GraphKeys.IsSkill(rule.Start!)
            ? fight.Marks.Where(m => m.Type == FightMarkTypes.SkillUsed && m.Id == id).OrderBy(m => m.Seconds).Select(m => From(m.Seconds, kind, buffs, rules, fight.Seconds))
            : BurstRules.Up(buffs, rule.Start!).OrderBy(b => b.From).Select(b => rule.End is not null ? From(b.From, kind, buffs, rules, fight.Seconds)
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
    /// <summary>
    /// A buff back this soon without a new use was up all the time: something covered it, such as a boss's text over the
    /// buff bar. The bursts' own buffs may be gone longer, as a burst can't be used again within its length.
    /// </summary>
    public const double Covered = 10;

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
            .Select(b => new BarRow(b.Key == Bind ? null : b.Key, b.Key == Bind ? b.Value : Joined(fight, b.Key, b.Value)))];

        void Add(string id, double from, double to)
        {
            if (!bars.TryGetValue(id, out var row))
            {
                bars[id] = row = [];
            }
            row.Add(new Span(from, to));
        }
    }

    private static List<Span> Joined(SavedFight fight, string id, List<Span> bars)
    {
        var isBurst = BurstCooldowns.IsBurstBuff(id);
        var length = BurstCooldowns.IsBuff(id, BurstCooldowns.BurstBuff) ? BurstWindows.BurstIconSeconds : BurstWindows.MiniBurstIconSeconds;
        var uses = fight.Marks.Where(m => m.Type == FightMarkTypes.SkillUsed && (isBurst ? BurstWindows.IsBurstButton(m.Id) : m.Id == id)).Select(m => m.Seconds).ToList();
        var joined = new List<Span>();
        foreach (var bar in bars)
        {
            // Its icon can be read a little before its use.
            if (joined.Count > 0 && joined[^1] is var last && (isBurst ? bar.From - last.From <= length : bar.From - last.To <= Covered)
                && !uses.Exists(u => u > last.From + 1 && u <= bar.From + 1 && (isBurst || u > last.To - 1)))
            {
                joined[^1] = last with { To = bar.To };
            }
            else
            {
                joined.Add(bar);
            }
        }
        return joined;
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
