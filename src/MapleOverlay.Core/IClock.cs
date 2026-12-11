using System.Diagnostics;

namespace MapleOverlay.Core;

/// <summary>
/// Replaceable time source. Modules use it for timers (e.g. Fatal's 30 s) so tests can control time.
/// </summary>
public interface IClock
{
    /// <summary>
    /// Monotonic time since an arbitrary fixed start. Use it for durations, timers and event timestamps;
    /// it never jumps when the system clock changes.
    /// </summary>
    TimeSpan Now { get; }

    /// <summary>Wall-clock time, for display or logging only.</summary>
    DateTimeOffset UtcNow { get; }
}

/// <summary>The real clock.</summary>
public sealed class SystemClock : IClock
{
    private readonly long _start = Stopwatch.GetTimestamp();

    public TimeSpan Now => Stopwatch.GetElapsedTime(_start);

    public DateTimeOffset UtcNow => DateTimeOffset.UtcNow;
}
