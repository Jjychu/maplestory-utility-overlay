using System.Collections.Concurrent;
using MapleOverlay.Core.Threading;

namespace MapleOverlay.TestSupport;

/// <summary>
/// Stands in for the UI thread: posted work waits in a queue until the test calls <see cref="RunPending"/>.
/// </summary>
public sealed class ManualUiDispatcher : IUiDispatcher
{
    private readonly ConcurrentQueue<Action> _queue = new();

    public int PendingCount => _queue.Count;

    public void Post(Action action)
    {
        ArgumentNullException.ThrowIfNull(action);
        _queue.Enqueue(action);
    }

    /// <summary>Runs queued work (including work queued while running) on the calling thread.</summary>
    public int RunPending()
    {
        var count = 0;
        while (_queue.TryDequeue(out var action))
        {
            action();
            count++;
        }
        return count;
    }
}
