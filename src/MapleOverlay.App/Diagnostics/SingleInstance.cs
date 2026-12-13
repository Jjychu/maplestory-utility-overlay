using System.Threading;

namespace MapleOverlay.App.Diagnostics;

/// <summary>
/// Holds a named mutex while the app runs, so a second copy can't add a second overlay, double the alerts and write
/// the same settings file. Acquire and dispose on the same thread.
/// </summary>
internal sealed class SingleInstance : IDisposable
{
    /// <summary>One per Windows session, so two signed-in users each get their own.</summary>
    public const string Name = @"Local\MapleOverlay.SingleInstance";

    /// <summary>
    /// Passed to the copy that replaces this one (restart as administrator), so it waits for this one to quit instead
    /// of giving up.
    /// </summary>
    public const string WaitArgument = "--wait-for-previous";

    private readonly Mutex _mutex;

    private SingleInstance(Mutex mutex) => _mutex = mutex;

    public static SingleInstance? TryAcquire(TimeSpan wait, string name = Name)
    {
        Mutex mutex;
        try
        {
            mutex = new Mutex(initiallyOwned: false, name);
        }
        catch (UnauthorizedAccessException)
        {
            return null; // held by a copy running as administrator, which this one may not open
        }
        try
        {
            if (!mutex.WaitOne(wait))
            {
                mutex.Dispose();
                return null;
            }
        }
        catch (AbandonedMutexException)
        {
            // The last copy was killed; the mutex is ours now.
        }
        return new SingleInstance(mutex);
    }

    public void Dispose()
    {
        _mutex.ReleaseMutex();
        _mutex.Dispose();
    }
}
