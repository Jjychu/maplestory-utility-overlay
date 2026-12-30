using MapleOverlay.Core;
using MapleOverlay.Core.Events;
using MapleOverlay.Features.Common;

namespace MapleOverlay.Features.DamageGraph;

/// <summary>
/// Turns detector events into fights. It only keeps what was read: nothing is filled in, so a time the panel or the
/// number couldn't be read stays a gap between two readings. Holds no timer, file or window; call <see cref="Advance"/>
/// about once a second so that a fight also ends when no event comes any more. UI thread only.
/// </summary>
/// <remarks>
/// A boss fight runs from <see cref="BossFightStarted"/> to <see cref="BossFightEnded"/>. With no boss, a run lasts as long
/// as Battle Analysis's own duration moves on. One boss fight or one run is recorded at a time, never both.
/// </remarks>
/// <param name="clock">For the wall-clock time a fight started at.</param>
/// <param name="finished">Called with each fight worth saving.</param>
/// <param name="countsBuff">False for a buff that isn't to be recorded, though its icon is seen. Null: every buff counts.</param>
/// <param name="countsUse">
/// False for a skill whose use is already counted under another id, or by its charges. Null: every use counts.
/// </param>
/// <param name="nameOf">What the player calls the skill or buff with this id now; null where it isn't known.</param>
/// <param name="shortest">A fight or run shorter than this isn't saved. Null: every boss fight, and runs of <see cref="MinRun"/>.</param>
/// <param name="started">Called when a fight or run begins to be recorded.</param>
public sealed class FightRecorder(
    IClock clock, Action<SavedFight> finished, Func<string, bool>? countsUse = null, Func<string, string?>? nameOf = null,
    Func<string, bool>? countsBuff = null, Func<TimeSpan>? shortest = null, Action<FightKind>? started = null)
{
    /// <summary>A boss fight with no reading of either kind for this long is over: the game was closed.</summary>
    public static readonly TimeSpan CloseAfter = TimeSpan.FromMinutes(5);

    /// <summary>A run is over once its duration hasn't been seen to move on for this long.</summary>
    public static readonly TimeSpan RunEndsAfter = TimeSpan.FromSeconds(15);

    /// <summary>A shorter run isn't saved, unless the player set another length.</summary>
    public static readonly TimeSpan MinRun = TimeSpan.FromSeconds(10);

    /// <summary>
    /// A panel that can be read gives a reading at least once a second. One older than this isn't "just before": a run
    /// first seen after such a silence starts at the new reading, as nothing is known of the time between.
    /// </summary>
    internal static readonly TimeSpan JustBefore = TimeSpan.FromSeconds(3);

    /// <summary>
    /// The game often drops Battle Analysis when a boss changes phase, and the player starts it again. All damage of an
    /// analysis started during the fight, or at most this long before it, belongs to the fight, also what was done
    /// before the panel was first read.
    /// </summary>
    internal static readonly TimeSpan LeadIn = TimeSpan.FromSeconds(10);

    /// <summary>
    /// The panel changes about once a second, so the last hits show only after the bar went: new damage up to this long
    /// after the last HP reading still belongs to the fight.
    /// </summary>
    internal static readonly TimeSpan LastHits = TimeSpan.FromSeconds(2);

    /// <summary>
    /// A boss first read below this HP % was being fought before its bar was noticed: the run that led into the fight is
    /// then its beginning. At or above it, that run was a warm-up and is dropped.
    /// </summary>
    internal const double SeenLateBelow = 90;

    // An analysis's start works out the same from each of its readings, give or take the panel's one-second steps. One
    // that starts this much later is not the same uninterrupted analysis.
    private static readonly TimeSpan StartMoved = TimeSpan.FromSeconds(3);

    private readonly IClock _clock = clock ?? throw new ArgumentNullException(nameof(clock));
    private readonly Action<SavedFight> _finished = finished ?? throw new ArgumentNullException(nameof(finished));

    // Marks of the last few seconds: a run is only recognised at its second reading, and starts at the one before.
    private readonly List<(TimeSpan At, string Type, string? Id)> _recent = [];

    // The numbers read on the burst's slot, which tell a burst from a mini burst. Kept while a fight is recorded.
    private readonly List<(TimeSpan At, TimeSpan Remaining)> _burstNumbers = [];

    // The skills known to be ready. One that flashes ready again while in here was used and had its cooldown skipped at
    // once, so its slot never went dark and no SkillUsed came.
    private readonly HashSet<string> _up = new(StringComparer.Ordinal);

    /// <summary>A use seen this soon after one told by the cooldown number going up is the same one.</summary>
    internal static readonly TimeSpan SameUse = TimeSpan.FromSeconds(1.5);

    // When each skill was last used, and when that was told by its cooldown number going up.
    private readonly Dictionary<string, TimeSpan> _used = new(StringComparer.Ordinal);
    private readonly Dictionary<string, TimeSpan> _restarted = new(StringComparer.Ordinal);

    // As they were at each mark: a skill can be renamed, removed or belong to another preset when the fight ends.
    private readonly Dictionary<string, string> _names = new(StringComparer.Ordinal);
    private BattleAnalysisRead? _last;
    private Recording? _fight;

    // The run a boss fight started in, recorded on beside the fight until the boss's first HP reading tells which to keep.
    private Recording? _leadIn;
    private bool _bossOn;

    // When a boss was last known to be there; what Battle Analysis was doing up to then belongs to that boss.
    private TimeSpan? _bossUntil;

    // The Battle Analysis run now in the panel was on during a boss fight: not a run of its own until it is reset.
    private bool _spent;

    // Recorded because the player said so, until they say stop: neither a boss nor a run begins or ends it.
    private bool _byHand;

    /// <summary>True while the player records by hand.</summary>
    public bool IsByHand => _byHand;

    /// <summary>
    /// Records from now on whatever is fought, until <see cref="StopByHand"/>. A run that was being recorded by itself ends
    /// here, and nothing is recorded by itself meanwhile: a boss that comes is part of it. False during a boss fight, which
    /// is recorded already and isn't to be cut in two.
    /// </summary>
    public bool StartByHand(TimeSpan now)
    {
        Advance(now);
        if (IsInBossFight)
        {
            return false;
        }
        if (!_byHand)
        {
            FinishRun();
            // An older total says nothing of when the damage since was done.
            _fight = new Recording(FightKind.Run, now, _last is { } last && now - last.Timestamp <= JustBefore ? last.TotalDamage : null);
            _byHand = true;
        }
        return true;
    }

    /// <summary>Ends what the player records by hand. False if nothing was read in it, so that there is nothing to save.</summary>
    public bool StopByHand(TimeSpan now)
    {
        Advance(now);
        return _byHand && FinishByHand(now);
    }

    private bool FinishByHand(TimeSpan end)
    {
        var fight = _fight!;
        (_fight, _byHand) = (null, false);
        _spent = true; // the analysis goes on: what is left of it is no run of its own
        if (fight.LastReading is null || end <= fight.Start)
        {
            return false;
        }
        if (fight.LastHp is not null)
        {
            fight.Kind = FightKind.Boss;
        }
        Save(fight, end);
        return true;
    }

    /// <summary>True while a boss fight is recorded.</summary>
    internal bool IsInBossFight => _fight?.Kind == FightKind.Boss;

    public void On(BossFightStarted evt)
    {
        ArgumentNullException.ThrowIfNull(evt);
        Advance(evt.Timestamp);
        _bossOn = true;
        _bossUntil = evt.Timestamp;
        if (_byHand || _fight?.Kind == FightKind.Boss)
        {
            return;
        }
        var run = _fight;
        DropRun();
        _leadIn = run;
        _fight = new Recording(FightKind.Boss, evt.Timestamp, _last?.TotalDamage);
        AddRecentMarks(_fight);
        started?.Invoke(FightKind.Boss);
    }

    public void On(BossFightEnded evt)
    {
        ArgumentNullException.ThrowIfNull(evt);
        Advance(evt.Timestamp);
        _bossOn = false;
        _bossUntil = evt.Timestamp;
        if (_fight is { Kind: FightKind.Boss } fight)
        {
            // The event comes some time after the bar went (15 s by default). Where the HP can't be read, the last
            // damage is the nearest thing to the boss's end.
            Finish(fight.LastHp is { } lastHp ? fight.LastDamageDoneBy(lastHp + LastHits) is { } hit && hit > lastHp ? hit : lastHp : fight.LastDamageDone);
        }
    }

    public void On(BossHpRead evt)
    {
        ArgumentNullException.ThrowIfNull(evt);
        Advance(evt.Timestamp);
        if (_byHand)
        {
            _bossUntil = evt.Timestamp;
            _fight!.Add(evt);
            return;
        }
        if (_bossOn)
        {
            if (_leadIn is { } leadIn && _fight is not null)
            {
                _leadIn = null;
                if (evt.Percent < SeenLateBelow)
                {
                    leadIn.Kind = FightKind.Boss;
                    _fight = leadIn;
                }
            }
            _fight?.Add(evt);
            return;
        }
        // A boss is there, but its fight's start wasn't seen (switched on in the middle of it) or is about to come.
        _bossUntil = evt.Timestamp;
        DropRun();
    }

    public void On(BattleAnalysisRead evt)
    {
        ArgumentNullException.ThrowIfNull(evt);
        Advance(evt.Timestamp);
        var last = _last;
        var reset = last is not null && IsRestarted(last, evt);
        if (last is not null && !reset && evt.TotalDamage < last.TotalDamage)
        {
            return; // a total only falls when the analysis is started again: this one is wrong
        }
        _last = evt;
        var moved = last is not null && evt.Duration > last.Duration;

        if (_byHand)
        {
            _fight!.Add(evt, reset);
            return;
        }
        if (_bossOn)
        {
            _spent = evt.Duration > TimeSpan.Zero && (_spent || moved || reset || last is null);
            _fight?.Add(evt, reset);
            _leadIn?.Add(evt, reset);
            return;
        }

        if (last is null || reset)
        {
            FinishRun();
            // Its own timer says it was already going while the boss was there.
            _spent = _bossUntil is { } until && evt.Timestamp - evt.Duration < until && evt.Duration > TimeSpan.Zero;
            return;
        }
        if (moved && last.Timestamp <= _bossUntil)
        {
            _spent = true; // it went on some time between a reading during the fight and now
        }
        if (_spent || (_fight is null && !moved))
        {
            return;
        }
        if (_fight is null)
        {
            var from = evt.Timestamp - last.Timestamp <= JustBefore ? last : evt;
            _fight = new Recording(FightKind.Run, from.Timestamp, from.TotalDamage);
            _fight.Add(from, reset: false);
            AddRecentMarks(_fight);
            started?.Invoke(FightKind.Run);
            if (ReferenceEquals(from, evt))
            {
                return;
            }
        }
        _fight.Add(evt, reset: false);
        if (moved)
        {
            _fight.LastMove = evt.Timestamp;
        }
    }

    // Either the duration went back, or the new analysis stayed unseen until it was longer than the old one: then the total
    // fell and the analysis began later. A larger total can't be told from an analysis that was stopped and went on.
    private static bool IsRestarted(BattleAnalysisRead last, BattleAnalysisRead now) =>
        now.Duration < last.Duration
        || (now.Duration > last.Duration && now.TotalDamage < last.TotalDamage && StartOf(now) - StartOf(last) >= StartMoved);

    private static TimeSpan StartOf(BattleAnalysisRead read) => read.Timestamp - read.Duration;

    public void On(SkillUsed evt)
    {
        ArgumentNullException.ThrowIfNull(evt);
        _up.Remove(evt.SkillId);
        MarkUse(evt.Timestamp, evt.SkillId);
    }

    /// <summary>
    /// Also kept as the moment the skill came ready, after the use it tells of; not where it was only seen ready
    /// (<see cref="SkillReady.Missed"/>), as that moment isn't known.
    /// </summary>
    public void On(SkillReady evt)
    {
        ArgumentNullException.ThrowIfNull(evt);
        if (!_up.Add(evt.SkillId) && !evt.Missed)
        {
            MarkUse(evt.Timestamp, evt.SkillId);
        }
        if (!evt.Missed && countsUse?.Invoke(evt.SkillId) != false)
        {
            if (evt.Skipped)
            {
                Mark(evt.Timestamp, FightMarkTypes.CooldownSkipped, evt.SkillId);
            }
            Mark(evt.Timestamp, FightMarkTypes.SkillReady, evt.SkillId);
        }
    }

    /// <summary>
    /// A skill used the moment it came ready may give no other sign than its number going up. If its use was seen since
    /// the lower number, this is that use.
    /// </summary>
    public void On(CooldownRestarted evt)
    {
        ArgumentNullException.ThrowIfNull(evt);
        if (_used.TryGetValue(evt.SkillId, out var used) && used >= evt.LastSeen && used <= evt.Timestamp + SameUse)
        {
            return;
        }
        _up.Remove(evt.SkillId);
        MarkUse(evt.Timestamp, evt.SkillId);
        _restarted[evt.SkillId] = evt.Timestamp;
    }

    public void On(ChargeUsed evt)
    {
        ArgumentNullException.ThrowIfNull(evt);
        Mark(evt.Timestamp, FightMarkTypes.SkillUsed, evt.Id);
    }

    public void On(SkillSeenReady evt)
    {
        ArgumentNullException.ThrowIfNull(evt);
        _up.Add(evt.SkillId);
    }

    /// <summary>The bar went or detection paused: a skill may be used unseen, so none is known to be ready.</summary>
    public void QuickslotsUnseen()
    {
        _up.Clear();
        if (_recent is not [.., { Type: FightMarkTypes.SkillsUnseen }]) // once until something else is marked
        {
            Mark(_clock.Now, FightMarkTypes.SkillsUnseen, null);
        }
    }

    public void On(CooldownRead evt)
    {
        ArgumentNullException.ThrowIfNull(evt);
        if (evt.SkillId != BurstCooldowns.BurstId)
        {
            return;
        }
        if (_fight is null)
        {
            _burstNumbers.RemoveAll(n => evt.Timestamp - n.At > JustBefore + BurstCooldowns.NumberWait);
        }
        _burstNumbers.Add((evt.Timestamp, evt.Remaining));
    }

    public void On(BuffAppeared evt) => MarkBuff(evt.Timestamp, FightMarkTypes.BuffAppeared, evt.BuffId);

    public void On(BuffDisappeared evt) => MarkBuff(evt.Timestamp, FightMarkTypes.BuffDisappeared, evt.BuffId);

    private void MarkBuff(TimeSpan at, string type, string id)
    {
        if (countsBuff?.Invoke(id) != false)
        {
            Mark(at, type, id);
        }
    }

    public void On(BossBindAppeared evt) => Mark(evt.Timestamp, FightMarkTypes.BindAppeared, null);

    public void On(BossBindEnded evt) => Mark(evt.Timestamp, FightMarkTypes.BindEnded, null);

    /// <summary>Time went by: closes a boss fight or run that has had nothing new for too long.</summary>
    public void Advance(TimeSpan now)
    {
        if (_fight is not { } fight)
        {
            return;
        }
        if (_byHand)
        {
            // Forgotten, with the game closed for one.
            if (now - (fight.LastReading ?? fight.Start) >= CloseAfter)
            {
                FinishByHand(fight.LastReading ?? fight.Start);
            }
        }
        else if (fight.Kind == FightKind.Boss)
        {
            if (now - (fight.LastReading ?? fight.Start) >= CloseAfter)
            {
                Finish(fight.LastReading);
            }
        }
        else if (now - fight.LastMove >= RunEndsAfter)
        {
            FinishRun();
        }
    }

    /// <summary>Recording stops: what is being recorded ends at its last reading.</summary>
    public void Stop()
    {
        if (_byHand)
        {
            FinishByHand(_fight!.LastReading ?? _fight.Start);
        }
        if (_fight?.Kind == FightKind.Boss)
        {
            Finish(_fight.LastReading);
        }
        FinishRun();
    }

    private void MarkUse(TimeSpan at, string skillId)
    {
        if (_restarted.TryGetValue(skillId, out var restarted) && at >= restarted && at - restarted <= SameUse)
        {
            return;
        }
        _used[skillId] = at;
        if (countsUse?.Invoke(skillId) != false)
        {
            Mark(at, FightMarkTypes.SkillUsed, skillId);
        }
    }

    private void Mark(TimeSpan at, string type, string? id)
    {
        Advance(at);
        if (id is not null && nameOf?.Invoke(id) is { } name)
        {
            _names[id] = name;
        }
        _recent.RemoveAll(m => at - m.At > JustBefore);
        _recent.Add((at, type, id));
        _fight?.Mark(at, type, id);
        _leadIn?.Mark(at, type, id);
    }

    private void AddRecentMarks(Recording fight)
    {
        foreach (var (at, type, id) in _recent)
        {
            fight.Mark(at, type, id);
        }
    }

    private void DropRun()
    {
        if (_fight?.Kind == FightKind.Run)
        {
            _fight = null;
            _spent = true;
        }
    }

    private void FinishRun()
    {
        if (_fight is not { Kind: FightKind.Run } run)
        {
            return;
        }
        if (run.LastMove - run.Start >= (shortest?.Invoke() ?? MinRun) && run.LastDamageDone is not null)
        {
            Finish(run.LastMove);
        }
        _fight = null;
    }

    /// <param name="end">Null when nothing was read: there is nothing to save.</param>
    private void Finish(TimeSpan? end)
    {
        var fight = _fight!;
        _fight = null;
        _leadIn = null;
        if (end is { } at && at > fight.Start && at - fight.Start >= (shortest?.Invoke() ?? TimeSpan.Zero))
        {
            Save(fight, at);
        }
    }

    private void Save(Recording fight, TimeSpan end)
    {
        var saved = fight.Save(end, _clock.UtcNow - (_clock.Now - fight.Start), _burstNumbers);
        _finished(saved with { Names = NamesIn(saved) });
    }

    // A burst's mark can have been given the other burst's id, which may not have been marked itself.
    private Dictionary<string, string> NamesIn(SavedFight fight) =>
        fight.Marks.Select(m => m.Id).OfType<string>().Distinct(StringComparer.Ordinal)
            .Select(id => (Id: id, Name: _names.GetValueOrDefault(id) ?? nameOf?.Invoke(id)))
            .Where(n => n.Name is not null)
            .ToDictionary(n => n.Id, n => n.Name!, StringComparer.Ordinal);

    /// <summary>A fight while it is being recorded.</summary>
    private sealed class Recording(FightKind kind, TimeSpan start, long? totalBefore)
    {
        private readonly List<(TimeSpan At, long Damage)> _damage = [];
        private readonly List<(TimeSpan At, double Percent)> _hp = [];
        private readonly List<(TimeSpan At, string Type, string? Id)> _marks = [];
        private long? _countFrom = totalBefore;
        private long _beforeReset;
        private long _done;
        private readonly List<TimeSpan> _hits = []; // the readings that showed new damage

        public FightKind Kind { get; set; } = kind;

        public TimeSpan Start { get; } = start;

        /// <summary>When Battle Analysis's duration was last seen to move on (a run only).</summary>
        public TimeSpan LastMove { get; set; } = start;

        public TimeSpan? LastHp => _hp.Count > 0 ? _hp[^1].At : null;

        /// <summary>The last reading that showed new damage.</summary>
        public TimeSpan? LastDamageDone => _hits.Count > 0 ? _hits[^1] : null;

        /// <summary>The last reading that showed new damage, up to <paramref name="at"/>.</summary>
        public TimeSpan? LastDamageDoneBy(TimeSpan at) => _hits.FindLastIndex(h => h <= at) is >= 0 and var i ? _hits[i] : null;

        /// <summary>The last reading of either kind.</summary>
        public TimeSpan? LastReading => (LastHp, _damage.Count > 0 ? _damage[^1].At : (TimeSpan?)null) switch
        {
            ({ } hp, { } damage) => hp > damage ? hp : damage,
            var (hp, damage) => hp ?? damage,
        };

        public void Add(BossHpRead read) => _hp.Add((read.Timestamp, read.Percent));

        public void Add(BattleAnalysisRead read, bool reset)
        {
            if (reset)
            {
                _beforeReset = _done;
                _countFrom = null;
            }
            _countFrom ??= StartOf(read) >= Start - LeadIn ? 0 : read.TotalDamage;
            var done = _beforeReset + (read.TotalDamage - _countFrom.Value);
            if (done > _done)
            {
                _hits.Add(read.Timestamp);
            }
            _done = done;
            _damage.Add((read.Timestamp, done));
        }

        public void Mark(TimeSpan at, string type, string? id) => _marks.Add((at, type, id));

        public SavedFight Save(TimeSpan end, DateTimeOffset startedUtc, IReadOnlyList<(TimeSpan At, TimeSpan Remaining)> burstNumbers)
        {
            bool During(TimeSpan at) => at >= Start && at <= end;
            double Seconds(TimeSpan at) => Math.Round((at - Start).TotalSeconds, 3);
            return new SavedFight
            {
                Kind = Kind,
                StartedUtc = startedUtc.ToUniversalTime(),
                Seconds = Seconds(end),
                Damage = [.. _damage.Where(d => During(d.At)).Select(d => new DamageReading(Seconds(d.At), d.Damage))],
                BossHp = [.. _hp.Where(h => During(h.At)).Select(h => new HpReading(Seconds(h.At), h.Percent))],
                // An event can be stamped a moment earlier than one that came before it.
                Marks = [.. TellBurstsApart([.. _marks.OrderBy(m => m.At)], burstNumbers).Where(m => During(m.At)).Select(m => new FightMark(Seconds(m.At), m.Type, m.Id))],
            };
        }

        /// <summary>
        /// Leaves one mark for each use of the burst or mini burst, by the number read on the burst's slot just after. With
        /// no number read, the marks stay as they were seen.
        /// </summary>
        private static List<(TimeSpan At, string Type, string? Id)> TellBurstsApart(
            List<(TimeSpan At, string Type, string? Id)> marks, IReadOnlyList<(TimeSpan At, TimeSpan Remaining)> burstNumbers)
        {
            for (var i = 0; i < marks.Count; i++)
            {
                if (!IsBurst(marks[i]))
                {
                    continue;
                }
                var at = marks[i].At;
                var other = marks.FindIndex(i + 1, m => IsBurst(m) && m.Id != marks[i].Id);
                if (other >= 0 && marks[other].At - at > BurstCooldowns.PairWithin)
                {
                    other = -1;
                }
                var number = burstNumbers.Where(n => n.At >= at && n.At - at <= BurstCooldowns.NumberWait)
                    .Select(n => (TimeSpan?)n.Remaining).FirstOrDefault();
                if (number is { } left)
                {
                    marks[i] = marks[i] with { Id = left >= BurstCooldowns.Burst.From ? BurstCooldowns.BurstId : BurstCooldowns.MiniBurstId };
                    if (other >= 0)
                    {
                        marks.RemoveAt(other);
                    }
                }
                else if (other >= 0)
                {
                    i = other; // one use, kind not known: both marks stay
                }
            }
            return marks;
        }

        private static bool IsBurst((TimeSpan At, string Type, string? Id) mark) =>
            mark is { Type: FightMarkTypes.SkillUsed, Id: BurstCooldowns.BurstId or BurstCooldowns.MiniBurstId };
    }
}
