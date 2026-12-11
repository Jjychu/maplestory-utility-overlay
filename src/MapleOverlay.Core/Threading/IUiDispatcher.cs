namespace MapleOverlay.Core.Threading;

/// <summary>Runs work on the UI thread. The event bus uses it so modules can touch widgets directly.</summary>
public interface IUiDispatcher
{
    /// <summary>Queues <paramref name="action"/> to run on the UI thread. Safe to call from any thread.</summary>
    void Post(Action action);
}

/// <summary>
/// Posts to a <see cref="SynchronizationContext"/>. In the WPF app, create it on the UI thread
/// (where <see cref="SynchronizationContext.Current"/> is WPF's dispatcher context).
/// </summary>
public sealed class SynchronizationContextUiDispatcher : IUiDispatcher
{
    private readonly SynchronizationContext _context;

    public SynchronizationContextUiDispatcher(SynchronizationContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        _context = context;
    }

    /// <summary>Uses the calling thread's context; throws if it has none.</summary>
    public static SynchronizationContextUiDispatcher FromCurrent() =>
        new(SynchronizationContext.Current
            ?? throw new InvalidOperationException("No SynchronizationContext on this thread; create the dispatcher on the UI thread."));

    public void Post(Action action)
    {
        ArgumentNullException.ThrowIfNull(action);
        _context.Post(static state => ((Action)state!)(), action);
    }
}
