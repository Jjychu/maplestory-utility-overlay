namespace MapleOverlay.Core.Events;

/// <summary>Something a detector saw on screen.</summary>
public interface IOverlayEvent
{
    /// <summary>When the frame was captured, on the <see cref="IClock.Now"/> timeline.</summary>
    TimeSpan Timestamp { get; }
}
