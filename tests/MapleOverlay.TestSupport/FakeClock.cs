using MapleOverlay.Core;

namespace MapleOverlay.TestSupport;

/// <summary>A clock that only moves when the test says so.</summary>
public sealed class FakeClock : IClock
{
    private static readonly DateTimeOffset DefaultStart = new(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);
    private readonly DateTimeOffset _utcStart;

    public FakeClock(TimeSpan? start = null, DateTimeOffset? utcStart = null)
    {
        Now = start ?? TimeSpan.Zero;
        _utcStart = (utcStart ?? DefaultStart) - Now;
    }

    public TimeSpan Now { get; private set; }

    public DateTimeOffset UtcNow => _utcStart + Now;

    public void Advance(TimeSpan by)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(by, TimeSpan.Zero);
        Now += by;
    }

    public void AdvanceSeconds(double seconds) => Advance(TimeSpan.FromSeconds(seconds));
}
