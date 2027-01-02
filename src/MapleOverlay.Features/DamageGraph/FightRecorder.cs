using System.Diagnostics;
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
/// <param name="started">Called when a fight or run begins to be recorded; not when a run turns into the boss fight it was the beginning of.</param>
/// <param name="tooShort">Called when a fight or run ended that isn't saved because it is shorter than <paramref name="shortest"/>.</param>
/// <param name="recordsBosses">False where a boss's bar alone doesn't begin a recording. Null: it does.</param>
/// <param name="recordsAnalysis">
/// False where Battle Analysis moving on doesn't begin a recording: no runs, and no boss fight that
/// <paramref name="recordsBosses"/> leaves out. Null: it does.
/// </param>
/// <param name="notBefore">
/// Nothing done before this counts, also not in an analysis that was started shortly before: only a section of a video is
/// read, and this is its start. Null: no such limit.
/// </param>
/// <param name="endAfter">
/// How long the boss's HP must be off the screen with Battle Analysis missing or standing still, the quickslot bar in view,
/// before a recorded boss fight ends once the app counts the boss as gone: <see cref="BossFightEnded"/> alone doesn't end it,
/// as the app's own wait can be shorter than a transition. Null: that event ends it.
/// </param>
public sealed class FightRecorder(
    IClock clock, Action<SavedFight> finished, Func<string, bool>? countsUse = null, Func<string, string?>? nameOf = null,
    Func<string, bool>? countsBuff = null, Func<TimeSpan>? shortest = null, Action<FightKind>? started = null, Func<bool>? recordsBosses = null, Func<bool>? recordsAnalysis = null,
    Action? tooShort = null, TimeSpan? notBefore = null, Func<TimeSpan>? endAfter = null, Func<bool>? handIgnoresShortest = null)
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

    // The panel's timer shows one number for a second; a little more, as it isn't read all the time.
    private static readonly TimeSpan SameSecond = TimeSpan.FromSeconds(1.5);

    private readonly IClock _clock = clock ?? throw new ArgumentNullException(nameof(clock));
    private readonly Action<SavedFight> _finished = finished ?? throw new ArgumentNullException(nameof(finished));

    // Marks of the last seconds: a run is only recognised at its second reading, and can have begun up to LeadIn before.
    private readonly List<(TimeSpan At, string Type, string? Id)> _recent = [];

    // The numbers read on the burst's slot, which tell a burst from a mini burst. Kept while a fight is recorded.
    private readonly List<(TimeSpan At, TimeSpan Remaining)> _burstNumbers = [];
    private readonly List<(TimeSpan At, int Minutes)> _burstMinutes = [];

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

    // The first reading of the analysis now in the panel. It can be seconds old by then: the panel has to be found first.
    private BattleAnalysisRead? _firstRead;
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

    // A boss is there whose bar alone didn't begin a recording: it begins once Battle Analysis moves on.
    private bool _awaitsAnalysis;

    // The boss fight now recorded began with its bar alone, so only the newest of its kind are kept.
    private bool _byBar;

    // The player stopped recording while this boss was there: until it is gone or the analysis is started again, only they
    // begin again.
    private TimeSpan? _stoppedAt;

    // After a stop by hand, an analysis that is only opened or started again begins nothing: it has to count damage.
    private bool _needsHit;

    // The app counts the boss fight as over, and the recording waits to see whether it was a transition.
    private TimeSpan? _endedAt;

    // How long nothing has gone on: no HP read and Battle Analysis not moving. Time with the quickslot bar out of view is
    // left out, and doesn't start it over.
    private TimeSpan _still, _countedTo;
    private bool _barHidden;

    // When a boss's HP was last read, or Battle Analysis seen to move on.
    private TimeSpan _busy;

    /// <summary>True while the player records by hand.</summary>
    public bool IsByHand => _byHand;

    /// <summary>
    /// How long neither a boss's HP was read nor Battle Analysis moved on in what is being recorded; null if nothing is, or
    /// only a run, which ends by itself soon.
    /// </summary>
    public TimeSpan? QuietFor(TimeSpan now) => _fight is { } fight && (_byHand || fight.Kind == FightKind.Boss)
        ? now - (_busy > fight.Start ? _busy : fight.Start) : null;

    /// <summary>True while a boss's bar is up, recorded or not.</summary>
    public bool IsBossOn => _bossOn;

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
            _fight = new Recording(FightKind.Run, now, _last is { } last && now - last.Timestamp <= JustBefore ? last.TotalDamage : null, CountsFrom(now));
            (_byHand, _awaitsAnalysis) = (true, false);
        }
        return true;
    }

    /// <summary>
    /// The player says stop: ends what is being recorded, however it began. What is left of that boss fight or Battle Analysis
    /// run isn't recorded by itself again.
    /// </summary>
    public StopResult StopByHand(TimeSpan now)
    {
        Advance(now);
        if (_fight is not { } fight)
        {
            return StopResult.NothingRead;
        }
        (_stoppedAt, _needsHit) = (_bossOn ? now : null, true);
        if (_byHand)
        {
            return FinishByHand(now);
        }
        if (fight.Kind == FightKind.Run)
        {
            _spent = true;
            return FinishRun();
        }
        // With the bar gone the boss may be dead: the fight then ends as it would have by itself.
        return Finish(fight.LastReading is null ? null : fight.LastHp is { } hp && now - hp > JustBefore ? EndOf(fight) : now);
    }

    private StopResult FinishByHand(TimeSpan end)
    {
        var fight = _fight!;
        (_fight, _byHand) = (null, false);
        _spent = true; // the analysis goes on: what is left of it is no run of its own
        if (fight.LastReading is null || end <= fight.Start)
        {
            return StopResult.NothingRead;
        }
        if (handIgnoresShortest?.Invoke() != true && end - fight.Start < (shortest?.Invoke() ?? TimeSpan.Zero))
        {
            return TooShort();
        }
        if (fight.LastHp is not null || fight.BossSeen)
        {
            fight.Kind = FightKind.Boss;
        }
        Save(fight, end);
        return StopResult.Saved;
    }

    /// <summary>True while a boss fight is recorded.</summary>
    internal bool IsInBossFight => _fight?.Kind == FightKind.Boss;

    public void On(BossFightStarted evt)
    {
        ArgumentNullException.ThrowIfNull(evt);
        Advance(evt.Timestamp);
        // The same boss, unless nothing went on for so long that its end was missed.
        var stopped = _bossOn && _stoppedAt is { } at && evt.Timestamp - (_busy > at ? _busy : at) < CloseAfter;
        _bossOn = true;
        _bossUntil = evt.Timestamp;
        _endedAt = null;
        _still = TimeSpan.Zero;
        if (_byHand)
        {
            _fight!.BossSeen = true;
        }
        if (_byHand || stopped || _fight?.Kind == FightKind.Boss)
        {
            return;
        }
        (_stoppedAt, _needsHit) = (null, false);
        _byBar = recordsBosses?.Invoke() != false;
        if (_fight is { } waiting && LeadsInto(waiting, evt.Timestamp))
        {
            waiting.Kind = FightKind.Boss;
            return;
        }
        var run = _fight;
        DropRun();
        if (!_byBar && run is null)
        {
            _awaitsAnalysis = true;
            return;
        }
        _leadIn = run;
        _fight = new Recording(FightKind.Boss, evt.Timestamp, _last?.TotalDamage, CountsFrom(evt.Timestamp));
        AddRecentMarks(_fight);
        started?.Invoke(FightKind.Boss);
    }

    public void On(BossFightEnded evt)
    {
        ArgumentNullException.ThrowIfNull(evt);
        Advance(evt.Timestamp);
        (_bossOn, _awaitsAnalysis, _stoppedAt) = (false, false, null);
        _bossUntil = evt.Timestamp;
        if (_fight is { Kind: FightKind.Boss })
        {
            _endedAt = evt.Timestamp;
            Advance(evt.Timestamp);
        }
    }

    // The bar is known to be gone only some time after (15 s by default). Where the HP can't be read, the last damage is the
    // nearest thing to the boss's end.
    private static TimeSpan? EndOf(Recording fight) =>
        fight.LastHp is { } lastHp ? fight.LastDamageDoneBy(lastHp + LastHits) is { } hit && hit > lastHp ? hit : lastHp : fight.LastDamageDone;

    public void On(BossHpRead evt)
    {
        ArgumentNullException.ThrowIfNull(evt);
        Advance(evt.Timestamp);
        _busy = evt.Timestamp;
        _still = TimeSpan.Zero;
        if (_byHand)
        {
            _bossUntil = evt.Timestamp;
            _fight!.Add(evt);
            return;
        }
        if (_bossOn || _endedAt is not null)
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
        if (_fight is { } run && LeadsInto(run, evt.Timestamp))
        {
            run.Add(evt);
            return;
        }
        DropRun();
    }

    /// <summary>The boss is there, though its HP can't be read: what is being recorded is a boss fight all the same.</summary>
    public void On(BossHpUnreadable evt)
    {
        ArgumentNullException.ThrowIfNull(evt);
        Advance(evt.Timestamp);
        _busy = evt.Timestamp;
        _still = TimeSpan.Zero;
        if (_byHand)
        {
            _bossUntil = evt.Timestamp;
        }
        if (_fight is { } fight)
        {
            fight.BossSeen = true;
        }
    }

    // The analysis was started for this boss: nothing was hit until just before its bar came. Otherwise it was a warm-up.
    private static bool LeadsInto(Recording run, TimeSpan boss) => run.FirstDamageDone is not { } hit || hit >= boss - LeadIn;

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
        if (last is null || reset)
        {
            _firstRead = evt;
        }
        var moved = last is not null && evt.Duration > last.Duration;
        if (moved || reset)
        {
            _still = TimeSpan.Zero;
            _busy = evt.Timestamp;
        }

        if (_byHand)
        {
            _fight!.Add(evt, reset);
            return;
        }
        var held = _needsHit && !(moved && evt.TotalDamage > (reset ? 0 : last!.TotalDamage));
        if (_bossOn || _endedAt is not null)
        {
            // Stopped by the player, and now the analysis was started again: a new try, though the app still has the boss up.
            if (_stoppedAt is not null && reset)
            {
                (_stoppedAt, _awaitsAnalysis) = (null, true);
            }
            _spent = evt.Duration > TimeSpan.Zero && (_spent || moved || reset || last is null);
            if (_awaitsAnalysis && (moved || reset) && !held && recordsAnalysis?.Invoke() != false)
            {
                (_awaitsAnalysis, _needsHit) = (false, false);
                var first = moved && !reset && evt.Timestamp - last!.Timestamp <= JustBefore ? last : evt;
                var start = StartFor(first) ?? first.Timestamp;
                _fight = new Recording(FightKind.Boss, start, null, CountsFrom(start));
                AddRecentMarks(_fight);
                if (!ReferenceEquals(first, evt))
                {
                    _fight.Add(first, reset: false);
                }
                started?.Invoke(FightKind.Boss);
            }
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
        if (_spent || (_fight is null && (!moved || held || recordsAnalysis?.Invoke() == false)))
        {
            return;
        }
        if (_fight is null)
        {
            var from = evt.Timestamp - last.Timestamp <= JustBefore ? last : evt;
            var began = StartFor(from);
            var start = began ?? from.Timestamp;
            _fight = new Recording(FightKind.Run, start, began is null ? from.TotalDamage : 0, CountsFrom(start));
            _fight.Add(from, reset: false);
            _needsHit = false;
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

    // When the analysis was started, by its own timer, if it was already going when it was first read a moment ago.
    private TimeSpan? StartFor(BattleAnalysisRead from) =>
        _firstRead is { } first && from.Duration == first.Duration && from.Timestamp - first.Timestamp <= SameSecond
        && from.Duration > TimeSpan.Zero && from.Duration <= LeadIn && !(StartOf(from) < notBefore)
            ? StartOf(from) : null;

    // All damage of an analysis started from here on belongs to a fight that starts at this moment.
    private TimeSpan CountsFrom(TimeSpan start) => notBefore is { } limit && limit > start - LeadIn ? limit : start - LeadIn;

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
        _barHidden = true;
        _up.Clear();
        if (_recent is not [.., { Type: FightMarkTypes.SkillsUnseen }]) // once until something else is marked
        {
            Mark(_clock.Now, FightMarkTypes.SkillsUnseen, null);
        }
    }

    /// <summary>The quickslot bar is in view again.</summary>
    public void QuickslotsSeen() => _barHidden = false;

    public void On(CooldownRead evt)
    {
        ArgumentNullException.ThrowIfNull(evt);
        if (evt.SkillId != BurstCooldowns.BurstId)
        {
            return;
        }
        if (_fight is null)
        {
            _burstNumbers.RemoveAll(n => evt.Timestamp - n.At > LeadIn + JustBefore + BurstCooldowns.NumberWait);
        }
        _burstNumbers.Add((evt.Timestamp, evt.Remaining));
    }

    public void On(CooldownMinutesRead evt)
    {
        ArgumentNullException.ThrowIfNull(evt);
        if (evt.SkillId != BurstCooldowns.BurstId)
        {
            return;
        }
        if (_fight is null)
        {
            _burstMinutes.RemoveAll(n => evt.Timestamp - n.At > LeadIn + JustBefore + BurstCooldowns.NumberWait);
        }
        _burstMinutes.Add((evt.Timestamp, evt.Minutes));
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
        if (now > _countedTo)
        {
            if (!_barHidden && now - _busy > SameSecond)
            {
                _still += now - _countedTo;
            }
            _countedTo = now;
        }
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
            if (_endedAt is not null && _still >= (endAfter?.Invoke() ?? TimeSpan.Zero))
            {
                Finish(EndOf(fight));
            }
            else if (now - (fight.LastReading ?? fight.Start) >= CloseAfter)
            {
                Finish(fight.LastReading);
            }
        }
        else if (now - fight.LastMove >= RunEndsAfter)
        {
            FinishRun();
        }
    }

    /// <summary>What is being recorded; null between fights.</summary>
    public FightProgress? Progress(TimeSpan now)
    {
        if (_fight is not { } fight)
        {
            return null;
        }
        var readAt = _last is { } last && last.Timestamp > fight.Start ? last.Timestamp : fight.Start;
        var hp = fight.LastHp is { } at && now - at <= JustBefore ? fight.LastHpPercent : null;
        return new(fight.Kind, now - fight.Start, hp, now - readAt);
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
            Finish(_endedAt is null ? _fight.LastReading : EndOf(_fight));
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
        _recent.RemoveAll(m => at - m.At > LeadIn + JustBefore);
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

    private StopResult FinishRun()
    {
        if (_fight is not { Kind: FightKind.Run } run)
        {
            return StopResult.NothingRead;
        }
        if (run.BossSeen)
        {
            // The fight's start was missed (switched on in the middle of it) and its HP never read.
            (run.Kind, _byBar) = (FightKind.Boss, false);
        }
        var result = run.LastDamageDone is null ? StopResult.NothingRead
            : run.LastMove - run.Start < (shortest?.Invoke() ?? MinRun) ? TooShort()
            : Finish(run.LastMove);
        _fight = null;
        return result;
    }

    private StopResult TooShort()
    {
        tooShort?.Invoke();
        return StopResult.TooShort;
    }

    /// <param name="end">Null when nothing was read: there is nothing to save.</param>
    private StopResult Finish(TimeSpan? end)
    {
        var fight = _fight!;
        _fight = null;
        _leadIn = null;
        _endedAt = null;
        _still = TimeSpan.Zero;
        if (end is not { } at || at <= fight.Start)
        {
            return StopResult.NothingRead;
        }
        if (at - fight.Start < (shortest?.Invoke() ?? TimeSpan.Zero))
        {
            return TooShort();
        }
        Save(fight, at, temporary: fight.Kind == FightKind.Boss && _byBar);
        return StopResult.Saved;
    }

    private void Save(Recording fight, TimeSpan end, bool temporary = false)
    {
        var saved = fight.Save(end, _clock.UtcNow - (_clock.Now - fight.Start), _burstNumbers, _burstMinutes);
        _finished(saved with { Names = NamesIn(saved), Temporary = temporary });
    }

    // A burst's mark can have been given the other burst's id, which may not have been marked itself.
    private Dictionary<string, string> NamesIn(SavedFight fight) =>
        fight.Marks.Select(m => m.Id).OfType<string>().Distinct(StringComparer.Ordinal)
            .Select(id => (Id: id, Name: _names.GetValueOrDefault(id) ?? nameOf?.Invoke(id)))
            .Where(n => n.Name is not null)
            .ToDictionary(n => n.Id, n => n.Name!, StringComparer.Ordinal);

    /// <summary>A fight while it is being recorded.</summary>
    private sealed class Recording(FightKind kind, TimeSpan start, long? totalBefore, TimeSpan countsFrom)
    {
        private readonly List<(TimeSpan At, long Damage)> _damage = [];
        private readonly List<(TimeSpan At, double Percent)> _hp = [];
        private readonly List<(TimeSpan At, string Type, string? Id)> _marks = [];
        private long? _countFrom = totalBefore;
        private long _beforeReset;
        private long _done;
        private readonly List<TimeSpan> _hits = []; // the readings that showed new damage

        public FightKind Kind { get; set; } = kind;

        /// <summary>A boss's bar was on the screen meanwhile, whether or not its HP could be read.</summary>
        public bool BossSeen { get; set; }

        public TimeSpan Start { get; } = start;

        /// <summary>When Battle Analysis's duration was last seen to move on (a run only).</summary>
        public TimeSpan LastMove { get; set; } = start;

        public TimeSpan? LastHp => _hp.Count > 0 ? _hp[^1].At : null;

        public double? LastHpPercent => _hp.Count > 0 ? _hp[^1].Percent : null;

        /// <summary>The first reading that showed new damage.</summary>
        public TimeSpan? FirstDamageDone => _hits.Count > 0 ? _hits[0] : null;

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
                if (_done > 0)
                {
                    _marks.Add((read.Timestamp, FightMarkTypes.AnalysisRestarted, null));
                }
                _beforeReset = _done;
                _countFrom = null;
            }
            _countFrom ??= StartOf(read) >= countsFrom ? 0 : read.TotalDamage;
            var done = _beforeReset + (read.TotalDamage - _countFrom.Value);
            if (done > _done)
            {
                _hits.Add(read.Timestamp);
            }
            _done = done;
            _damage.Add((read.Timestamp, done));
        }

        public void Mark(TimeSpan at, string type, string? id) => _marks.Add((at, type, id));

        public SavedFight Save(
            TimeSpan end, DateTimeOffset startedUtc, IReadOnlyList<(TimeSpan At, TimeSpan Remaining)> burstNumbers,
            IReadOnlyList<(TimeSpan At, int Minutes)> burstMinutes)
        {
            bool During(TimeSpan at) => at >= Start && at <= end;
            double Seconds(TimeSpan at) => Math.Round((at - Start).TotalSeconds, 3);
            return new SavedFight
            {
                Kind = Kind,
                RestartsRecorded = true,
                StartedUtc = startedUtc.ToUniversalTime(),
                Seconds = Seconds(end),
                Damage = [.. _damage.Where(d => During(d.At)).Select(d => new DamageReading(Seconds(d.At), d.Damage))],
                BossHp = [.. _hp.Where(h => During(h.At)).Select(h => new HpReading(Seconds(h.At), h.Percent))],
                // An event can be stamped a moment earlier than one that came before it.
                Marks = [.. TellBurstsApart([.. _marks.OrderBy(m => m.At)], burstNumbers, burstMinutes).Where(m => During(m.At)).Select(m => new FightMark(Seconds(m.At), m.Type, m.Id))],
            };
        }

        /// <summary>
        /// Leaves one mark for each use of the burst or mini burst, by the number read on the burst's slot just after or,
        /// with none then, by what showed there later (<see cref="ByLater"/>). With nothing read, the marks stay as they were seen.
        /// </summary>
        private static List<(TimeSpan At, string Type, string? Id)> TellBurstsApart(
            List<(TimeSpan At, string Type, string? Id)> marks, IReadOnlyList<(TimeSpan At, TimeSpan Remaining)> burstNumbers,
            IReadOnlyList<(TimeSpan At, int Minutes)> burstMinutes)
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
                var number = NumberAfter(at, burstNumbers);
                var next = marks.FindIndex((other >= 0 ? other : i) + 1, IsBurst);
                var id = number is { } left
                    ? left >= BurstCooldowns.Burst.From ? BurstCooldowns.BurstId : BurstCooldowns.MiniBurstId
                    : ByLater(at, next >= 0 ? marks[next].At : TimeSpan.MaxValue, burstNumbers, burstMinutes);
                LogVerdict(at, other >= 0 ? "both buttons" : marks[i].Id!, id, next >= 0 ? marks[next].At : TimeSpan.MaxValue, burstNumbers, burstMinutes);
                if (id is not null)
                {
                    if (other >= 0 && id == BurstCooldowns.BurstId && marks[other].Id == id)
                    {
                        // The burst's own slot went dark last: that was its use, and it may have come ready in between.
                        marks.RemoveAt(i);
                        i = other - 1;
                        continue;
                    }
                    marks[i] = marks[i] with { Id = id };
                    if (other >= 0)
                    {
                        marks.RemoveAt(other);
                    }
                }
                else if (other >= 0)
                {
                    i = other; // one use, kind not known: both marks stay
                }
                else if (marks[i].Id == BurstCooldowns.MiniBurstId && next >= 0 && marks[next].Id == BurstCooldowns.BurstId
                    && marks[next].At - at < BurstCooldowns.MiniBurst.From - BurstCooldowns.Slack)
                {
                    marks.RemoveAt(i); // a mini burst would have put the burst's button on cooldown, and it was still up
                    i--;
                }
            }
            AddRestarted(marks, burstNumbers);
            AddRestartedInMinutes(marks, burstNumbers, burstMinutes);
            return marks;
        }

        // The first number soon after the use, or the burst's own where it took the place of the mini burst's at once.
        private static TimeSpan? NumberAfter(TimeSpan at, IReadOnlyList<(TimeSpan At, TimeSpan Remaining)> burstNumbers)
        {
            var read = burstNumbers.Where(n => n.At >= at).ToList();
            if (read.Count == 0 || read[0].At - at > BurstCooldowns.NumberWait)
            {
                return null;
            }
            for (var i = 1; i < read.Count && read[i].At - read[0].At <= BurstCooldowns.MiniShownFirst; i++)
            {
                // Counting down from there, or the fight ended: else it was misread.
                if (read[i].Remaining >= BurstCooldowns.Burst.From
                    && (i + 1 == read.Count || (read[i + 1].Remaining < read[i].Remaining && read[i].Remaining - read[i + 1].Remaining <= RestartSeenWithin)))
                {
                    return read[i].Remaining;
                }
            }
            return read[0].Remaining;
        }

        // What was read isn't saved with the fight, so the log has what a wrong verdict came from.
        private static void LogVerdict(
            TimeSpan at, string seen, string? verdict, TimeSpan next, IReadOnlyList<(TimeSpan At, TimeSpan Remaining)> burstNumbers, IReadOnlyList<(TimeSpan At, int Minutes)> burstMinutes)
        {
            static string Listed(IEnumerable<string> read) => string.Join(", ", read.Take(6)) is { Length: > 0 } some ? some : "none";
            var numbers = Listed(burstNumbers.Where(n => n.At >= at && n.At < next).Select(n => FormattableString.Invariant($"{n.Remaining.TotalSeconds:0} after {(n.At - at).TotalSeconds:0.0} s")));
            var minutes = Listed(burstMinutes.Where(m => m.At >= at && m.At < next).Select(m => FormattableString.Invariant($"{m.Minutes} after {(m.At - at).TotalSeconds:0.0} s")));
            Trace.TraceInformation(FormattableString.Invariant(
                $"Damage graph: use at {at.TotalSeconds:0.00} s seen on {seen}, taken as {verdict ?? "unknown"}; on the burst's slot, numbers: {numbers}; minutes: {minutes}"));
        }

        /// <summary>
        /// Which burst was used at <paramref name="at"/>, by the first number read on the burst's slot before the next use, or
        /// by whole minutes that stayed there soon after the use and before any number. Null when neither tells.
        /// </summary>
        private static string? ByLater(
            TimeSpan at, TimeSpan next, IReadOnlyList<(TimeSpan At, TimeSpan Remaining)> burstNumbers, IReadOnlyList<(TimeSpan At, int Minutes)> burstMinutes)
        {
            var numbers = burstNumbers.Where(n => n.At >= at && n.At < next).Take(1).ToList();
            var until = numbers.Count > 0 ? numbers[0].At : next;
            // Seen first after a longer time, they can be those of a burst pressed after this one.
            if (burstMinutes.Any(m => m.At >= at && m.At < until && m.At - at <= MinutesSeenWithin && BurstCooldowns.OnlyBurst(m.Minutes, m.At - at)))
            {
                return BurstCooldowns.BurstId;
            }
            return numbers.Count > 0 ? BurstCooldowns.IdByLaterNumber(numbers[0].Remaining, numbers[0].At - at) : null;
        }

        private static readonly TimeSpan MinutesSeenWithin = TimeSpan.FromSeconds(10);

        /// <summary>
        /// A burst pressed a moment too early uses the mini burst, and pressed again the burst. Both slots are dark by then,
        /// so only the number on the burst's tells: it goes up to the burst's own cooldown.
        /// </summary>
        private static void AddRestarted(
            List<(TimeSpan At, string Type, string? Id)> marks, IReadOnlyList<(TimeSpan At, TimeSpan Remaining)> burstNumbers)
        {
            for (var i = 1; i < burstNumbers.Count - 1; i++)
            {
                var (before, now, next) = (burstNumbers[i - 1], burstNumbers[i], burstNumbers[i + 1]);
                // Counting down from there, so it wasn't misread; and seen just before, so the moment is known.
                if (now.Remaining < BurstCooldowns.Burst.From || now.Remaining <= before.Remaining || now.At - before.At > RestartSeenWithin
                    || next.At - now.At > RestartSeenWithin || next.Remaining >= now.Remaining || now.Remaining - next.Remaining > RestartSeenWithin
                    || marks.Exists(m => IsBurst(m) && m.At >= before.At && m.At <= now.At))
                {
                    continue;
                }
                PutBurst(marks, now.At);
            }
        }

        /// <summary>The same where the game shows whole minutes: seconds that turn into minutes that stay.</summary>
        private static void AddRestartedInMinutes(
            List<(TimeSpan At, string Type, string? Id)> marks, IReadOnlyList<(TimeSpan At, TimeSpan Remaining)> burstNumbers,
            IReadOnlyList<(TimeSpan At, int Minutes)> burstMinutes)
        {
            foreach (var before in burstNumbers.Where(n => n.Remaining < TimeSpan.FromMinutes(1)))
            {
                // The minutes up to the next number, if they began just after this one.
                var next = burstNumbers.FirstOrDefault(n => n.At > before.At, (At: TimeSpan.MaxValue, Remaining: default)).At;
                var shown = burstMinutes.Where(m => m.At > before.At && m.At < next).ToList();
                if (shown.Count < 2 || shown[0].At - before.At > RestartSeenWithin)
                {
                    continue;
                }
                var at = shown[0].At;
                if (!shown.Skip(1).Any(m => m.At - at <= RestartSeenWithin && BurstCooldowns.OnlyBurst(m.Minutes, m.At - at))
                    || marks.Exists(m => IsBurst(m) && m.At >= before.At && m.At <= at))
                {
                    continue;
                }
                PutBurst(marks, at);
            }
        }

        /// <summary>A burst at this time: in place of the mini burst pressed just before it, or a use of its own.</summary>
        private static void PutBurst(List<(TimeSpan At, string Type, string? Id)> marks, TimeSpan at)
        {
            var burst = (at, FightMarkTypes.SkillUsed, (string?)BurstCooldowns.BurstId);
            if (marks.FindLastIndex(m => IsBurst(m) && m.At <= at && at - m.At <= BurstCooldowns.PairWithin) is >= 0 and var pressed)
            {
                marks[pressed] = burst;
            }
            else
            {
                var after = marks.FindIndex(m => m.At > at);
                marks.Insert(after < 0 ? marks.Count : after, burst);
            }
        }

        private static readonly TimeSpan RestartSeenWithin = BurstCooldowns.RestartSeenWithin;

        private static bool IsBurst((TimeSpan At, string Type, string? Id) mark) =>
            mark is { Type: FightMarkTypes.SkillUsed, Id: BurstCooldowns.BurstId or BurstCooldowns.MiniBurstId };
    }
}

/// <summary>What became of a recording that the player stopped.</summary>
public enum StopResult
{
    Saved,
    NothingRead,

    /// <summary>It began by itself, and is shorter than the player wants saved.</summary>
    TooShort,
}
