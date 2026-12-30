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
    /// <param name="recording">Called when a fight or run begins to be recorded.</param>
    /// <param name="started">Called for each start of a boss fight, with whether one was already being recorded.</param>
    /// <param name="ended">Called after each end of a boss fight, whether or not it was worth saving.</param>
    public FightRecording(
        IEventSubscriber events, IClock clock, FightSources sources, Action<SavedFight> finished, Func<TimeSpan> shortest,
        Action<FightKind>? recording = null, Action<bool>? started = null, Action? ended = null)
    {
        ArgumentNullException.ThrowIfNull(events);
        ArgumentNullException.ThrowIfNull(sources);
        var uses = new UseSources(sources.Skills, sources.Others, sources.Buffs);
        var recorder = _recorder = new FightRecorder(clock, finished, uses.Counts, uses.NameOf, uses.CountsBuff, shortest, recording);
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
        On<BattleAnalysisRead>(recorder.On);
        On<SkillUsed>(recorder.On);
        On<CooldownRead>(recorder.On);
        On<CooldownRestarted>(recorder.On);
        On<SkillReady>(recorder.On);
        On<SkillSeenReady>(recorder.On);
        On<ChargeUsed>(recorder.On);
        var counted = new CountedUses(id => uses.Counts(id) ? uses.OnElsewhere(id) : null, recorder.On);
        On<ChargeCountRead>(counted.On);
        // DetectionPaused doesn't end a fight: a pause is a gap in the readings.
        On<QuickslotBarHidden>(_ => Unseen());
        On<DetectionPaused>(_ => Unseen());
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

    /// <inheritdoc cref="FightRecorder.IsByHand"/>
    public bool IsByHand => _recorder.IsByHand;

    /// <inheritdoc cref="FightRecorder.StartByHand"/>
    public bool StartByHand(TimeSpan now) => _recorder.StartByHand(now);

    /// <inheritdoc cref="FightRecorder.StopByHand"/>
    public bool StopByHand(TimeSpan now) => _recorder.StopByHand(now);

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
