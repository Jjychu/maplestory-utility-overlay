using MapleOverlay.Core;
using MapleOverlay.Core.Events;

namespace MapleOverlay.Features.DamageGraph;

/// <summary>What is recorded besides the damage and the boss's HP. Each is asked for again every time.</summary>
/// <param name="Skills">The recorder's own skills.</param>
/// <param name="Buffs">The recorder's own buffs.</param>
/// <param name="Others">What the other features have set up.</param>
public sealed record FightSources(
    Func<IReadOnlyList<RecordedSkill>> Skills, Func<IReadOnlyList<RecordedBuff>> Buffs, Func<IReadOnlyList<WatchedFeature>> Others);

/// <summary>
/// Records the fights that the detectors' events tell of (<see cref="FightRecorder"/>), from its making until
/// <see cref="Stop"/>: the game being played, or a video of it. One thread only, that of the events.
/// </summary>
public sealed class FightRecording
{
    private readonly List<IDisposable> _subscriptions = [];
    private readonly FightRecorder _recorder;

    /// <param name="finished">Called with each fight worth saving.</param>
    /// <param name="shortest">A fight or run shorter than this isn't saved.</param>
    /// <param name="recording">Called when a fight or run begins to be recorded; not where a run turns into the boss fight it was the beginning of.</param>
    /// <param name="started">Called for each start of a boss fight, with whether one was already being recorded.</param>
    /// <param name="ended">Called after each end of a boss fight, whether or not it was worth saving.</param>
    /// <param name="tooShort">Called when one ended that isn't saved because it is shorter than <paramref name="shortest"/>.</param>
    /// <param name="notBefore">Nothing done before this counts: the start of a section of a video. Null: no such limit.</param>
    /// <param name="recordsAnalysis">False where Battle Analysis moving on begins no recording.</param>
    /// <param name="recordsBosses">False where a boss's bar alone begins no recording; <paramref name="started"/> and <paramref name="ended"/> are called all the same.</param>
    public FightRecording(
        IEventSubscriber events, IClock clock, FightSources sources, Action<SavedFight> finished, Func<TimeSpan> shortest,
        Action<FightKind>? recording = null, Action<bool>? started = null, Action? ended = null, Func<bool>? recordsBosses = null, Func<bool>? recordsAnalysis = null,
        Action? tooShort = null, TimeSpan? notBefore = null, Func<TimeSpan>? endAfter = null, Func<bool>? handIgnoresShortest = null)
    {
        ArgumentNullException.ThrowIfNull(events);
        ArgumentNullException.ThrowIfNull(sources);
        var uses = new UseSources(sources.Skills, sources.Others, sources.Buffs);
        var recorder = _recorder = new FightRecorder(clock, finished, uses.Counts, uses.NameOf, uses.CountsBuff, shortest, recording, recordsBosses, recordsAnalysis, tooShort, notBefore, endAfter, handIgnoresShortest);
        On<BossFightStarted>(evt =>
        {
            var already = recorder.IsInBossFight;
            recorder.On(evt);
            started?.Invoke(already);
        });
        On<BossFightEnded>(evt =>
        {
            recorder.On(evt);
            ended?.Invoke();
        });
        On<BossHpRead>(recorder.On);
        On<BossHpUnreadable>(recorder.On);
        On<BattleAnalysisRead>(recorder.On);
        On<SkillUsed>(e => recorder.On(e with { SkillId = RecordedSkill.IdInFight(e.SkillId) }));
        On<CooldownRead>(e => recorder.On(e with { SkillId = RecordedSkill.IdInFight(e.SkillId) }));
        On<CooldownMinutesRead>(e => recorder.On(e with { SkillId = RecordedSkill.IdInFight(e.SkillId) }));
        On<CooldownRestarted>(recorder.On);
        On<SkillReady>(e => recorder.On(e with { SkillId = RecordedSkill.IdInFight(e.SkillId) }));
        On<SkillSeenReady>(e => recorder.On(e with { SkillId = RecordedSkill.IdInFight(e.SkillId) }));
        On<ChargeUsed>(recorder.On);
        var counted = new CountedUses(id => uses.Counts(id) ? uses.OnElsewhere(id) : null, recorder.On);
        On<ChargeCountRead>(counted.On);
        // DetectionPaused doesn't end a fight: a pause is a gap in the readings.
        On<QuickslotBarHidden>(_ => Unseen());
        On<DetectionPaused>(_ => Unseen());
        On<QuickslotBarShown>(_ => recorder.QuickslotsSeen());
        On<DetectionPaused>(e =>
        {
            if (e.Resumes)
            {
                recorder.QuickslotsSeen(); // the time of the pause has no readings, so it counts for nothing
            }
        });
        On<BuffAppeared>(recorder.On);
        On<BuffDisappeared>(recorder.On);
        On<BossBindAppeared>(recorder.On);
        On<BossBindEnded>(recorder.On);

        void On<T>(Action<T> handler) where T : IOverlayEvent => _subscriptions.Add(events.Subscribe(handler));

        void Unseen()
        {
            recorder.QuickslotsUnseen();
            counted.QuickslotsUnseen();
        }
    }

    /// <summary>Time went by: call about once a second, so that a fight also ends when nothing is read any more.</summary>
    public void Advance(TimeSpan now) => _recorder.Advance(now);

    /// <inheritdoc cref="FightRecorder.IsInBossFight"/>
    public bool IsInBossFight => _recorder.IsInBossFight;

    /// <inheritdoc cref="FightRecorder.IsByHand"/>
    public bool IsByHand => _recorder.IsByHand;

    /// <inheritdoc cref="FightRecorder.QuietFor"/>
    public TimeSpan? QuietFor(TimeSpan now) => _recorder.QuietFor(now);

    /// <inheritdoc cref="FightRecorder.Progress"/>
    public FightProgress? Progress(TimeSpan now) => _recorder.Progress(now);

    /// <inheritdoc cref="FightRecorder.IsBossOn"/>
    public bool IsBossOn => _recorder.IsBossOn;

    /// <inheritdoc cref="FightRecorder.StartByHand"/>
    public bool StartByHand(TimeSpan now) => _recorder.StartByHand(now);

    /// <inheritdoc cref="FightRecorder.StopByHand"/>
    public StopResult StopByHand(TimeSpan now) => _recorder.StopByHand(now);

    /// <summary>Records no more; a fight still going on ends here.</summary>
    public void Stop()
    {
        foreach (var subscription in Enumerable.Reverse(_subscriptions))
        {
            subscription.Dispose();
        }
        _subscriptions.Clear();
        _recorder.Stop();
    }
}
