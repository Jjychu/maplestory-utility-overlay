using MapleOverlay.Core;
using MapleOverlay.Core.Events;
using MapleOverlay.Vision.BossBar;

namespace MapleOverlay.App.Pipeline;

/// <summary>
/// Lets the "Fight ends after" time run on while the game is minimized or closed, when there are no frames to tell it. On the
/// thread that starts and stops capture, so it never meets a frame.
/// </summary>
internal sealed class UnseenFight(BossFightTracker tracker, IClock clock, IEventPublisher events)
{
    public static readonly TimeSpan Every = TimeSpan.FromSeconds(0.5);

    public void Check(PipelineStatus status)
    {
        if (status is PipelineStatus.Minimized or PipelineStatus.WaitingForGame && tracker.Unseen(clock.Now) == BossFightChange.Ended)
        {
            events.Publish(new BossFightEnded(clock.Now));
        }
    }
}
