using System.Diagnostics;
using MapleOverlay.Core;

namespace MapleOverlay.Capture;

/// <summary>
/// Turns the time Windows gives a captured frame into a time on the app's <see cref="IClock.Now"/> timeline. Windows
/// uses the performance counter (as <see cref="Stopwatch"/> does) in 100 ns units.
/// </summary>
/// <param name="performanceCounter">The performance counter now, as a time; <see cref="PerformanceCounterNow"/>.</param>
internal sealed class FrameClock(IClock clock, Func<TimeSpan> performanceCounter)
{
    /// <summary>
    /// A frame that looks older than this is stamped with the time it was read: it waited while the game was minimized,
    /// or the time isn't what we think it is, which would stop every timer.
    /// </summary>
    public static readonly TimeSpan MaxAge = TimeSpan.FromSeconds(5);

    private TimeSpan? _last;

    public static TimeSpan PerformanceCounterNow()
    {
        var (seconds, rest) = Math.DivRem(Stopwatch.GetTimestamp(), Stopwatch.Frequency); // no overflow at any uptime
        return new TimeSpan(seconds * TimeSpan.TicksPerSecond + rest * TimeSpan.TicksPerSecond / Stopwatch.Frequency);
    }

    /// <summary>How long ago something was captured; zero for a time still ahead.</summary>
    public TimeSpan AgeOf(TimeSpan capturedAt)
    {
        var age = performanceCounter() - capturedAt;
        return age < TimeSpan.Zero ? TimeSpan.Zero : age;
    }

    /// <summary>The time for a frame about to be delivered: never in the future, never before an earlier frame's.</summary>
    public TimeSpan Stamp(TimeSpan capturedAt)
    {
        var age = AgeOf(capturedAt);
        var stamp = clock.Now - (age > MaxAge ? TimeSpan.Zero : age);
        if (_last is { } last && stamp < last)
        {
            stamp = last;
        }
        _last = stamp;
        return stamp;
    }
}
