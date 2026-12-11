namespace MapleOverlay.Core.Events;

/// <summary>Where modules subscribe to detector events. Handlers always run on the UI thread.</summary>
public interface IEventSubscriber
{
    /// <summary>
    /// Calls <paramref name="handler"/> for every published event whose runtime type is exactly
    /// <typeparamref name="TEvent"/>. Dispose the result to unsubscribe; events still queued are then skipped.
    /// </summary>
    IDisposable Subscribe<TEvent>(Action<TEvent> handler) where TEvent : IOverlayEvent;
}

/// <summary>Where detectors publish events. Safe to call from any thread.</summary>
public interface IEventPublisher
{
    void Publish(IOverlayEvent evt);
}

public interface IEventBus : IEventSubscriber, IEventPublisher
{
}
