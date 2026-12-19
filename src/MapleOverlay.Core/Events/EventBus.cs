using System.Diagnostics;
using MapleOverlay.Core.Diagnostics;
using MapleOverlay.Core.Threading;

namespace MapleOverlay.Core.Events;

/// <summary>
/// Detectors publish from the capture thread; handlers run on the UI thread via <see cref="IUiDispatcher"/>.
/// A handler that throws is reported to the error callback and does not stop other handlers.
/// </summary>
public sealed class EventBus : IEventBus
{
    private readonly IUiDispatcher _dispatcher;
    private readonly Action<Exception> _onHandlerError;
    private readonly object _gate = new();
    private readonly Dictionary<Type, List<Subscription>> _subscriptions = [];

    public EventBus(IUiDispatcher dispatcher, Action<Exception>? onHandlerError = null)
    {
        ArgumentNullException.ThrowIfNull(dispatcher);
        _dispatcher = dispatcher;
        _onHandlerError = onHandlerError ?? (ex => Trace.TraceError("Event handler failed: {0}", ex));
    }

    public IDisposable Subscribe<TEvent>(Action<TEvent> handler) where TEvent : IOverlayEvent
    {
        ArgumentNullException.ThrowIfNull(handler);
        var subscription = new Subscription(this, typeof(TEvent), evt => handler((TEvent)evt));
        lock (_gate)
        {
            if (!_subscriptions.TryGetValue(typeof(TEvent), out var list))
            {
                list = [];
                _subscriptions[typeof(TEvent)] = list;
            }
            list.Add(subscription);
        }
        return subscription;
    }

    public void Publish(IOverlayEvent evt)
    {
        ArgumentNullException.ThrowIfNull(evt);
        var posted = PerfProbe.Start();
        _dispatcher.Post(() => Deliver(evt, posted));
    }

    private void Deliver(IOverlayEvent evt, long posted)
    {
        // How long the event waited for the UI thread, then how long its handlers took.
        PerfProbe.Stop("ui.event-wait", posted);
        var handlersStart = PerfProbe.Start();
        try
        {
            DeliverToHandlers(evt);
        }
        finally
        {
            if (handlersStart != 0)
            {
                PerfProbe.Stop("ui.event " + evt.GetType().Name, handlersStart);
            }
        }
    }

    private void DeliverToHandlers(IOverlayEvent evt)
    {
        Subscription[] targets;
        lock (_gate)
        {
            if (!_subscriptions.TryGetValue(evt.GetType(), out var list) || list.Count == 0)
            {
                return;
            }
            targets = [.. list];
        }

        foreach (var subscription in targets)
        {
            if (!subscription.IsActive)
            {
                continue;
            }
            try
            {
                subscription.Handler(evt);
            }
            catch (Exception ex)
            {
                _onHandlerError(ex);
            }
        }
    }

    private void Remove(Subscription subscription)
    {
        lock (_gate)
        {
            if (_subscriptions.TryGetValue(subscription.EventType, out var list))
            {
                list.Remove(subscription);
            }
        }
    }

    private sealed class Subscription(EventBus owner, Type eventType, Action<IOverlayEvent> handler) : IDisposable
    {
        private int _disposed;

        public Type EventType { get; } = eventType;

        public Action<IOverlayEvent> Handler { get; } = handler;

        public bool IsActive => Volatile.Read(ref _disposed) == 0;

        public void Dispose()
        {
            if (Interlocked.Exchange(ref _disposed, 1) == 0)
            {
                owner.Remove(this);
            }
        }
    }
}
