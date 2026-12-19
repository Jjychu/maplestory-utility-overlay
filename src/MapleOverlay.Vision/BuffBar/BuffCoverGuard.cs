namespace MapleOverlay.Vision.BuffBar;

/// <summary>
/// Tells when a large part of one buff area is covered. Buffs move as others come and go, so it counts the icon
/// frames in the area (<see cref="IconOutline"/>) and compares with the count from the last moments a watched buff
/// showed there. Covered means at least half of them, and at least <see cref="MinGone"/>, vanished together.
/// </summary>
internal sealed class BuffCoverGuard
{
    /// <summary>Fewer icons than this going at once is ordinary (buffs running out).</summary>
    public const int MinGone = 3;

    /// <summary>A cover lasting this long is taken as real, so buffs that all ended are still reported.</summary>
    public static readonly TimeSpan GiveUpAfter = TimeSpan.FromSeconds(30);

    private static readonly TimeSpan SampleEvery = TimeSpan.FromSeconds(0.5);

    private readonly IconOutline.Scratch _scratch = new();
    private int _count;
    private TimeSpan? _sampled;
    private TimeSpan? _coveredSince;
    private (TimeSpan At, int Size)? _countedFor;
    private int _counted;

    /// <summary>Counts the icons now, at most every half second. Keeps the old count while covered.</summary>
    public void Sample(ReadOnlySpan<byte> bgra, int stride, BuffSearchRegion area, int iconSize, TimeSpan now)
    {
        if (now - _sampled < SampleEvery)
        {
            return;
        }
        _sampled = now;
        var shown = Count(bgra, stride, area, iconSize, now);
        if (_coveredSince is not null)
        {
            if (IsCovered(shown))
            {
                return; // keep the count from before the cover
            }
            _coveredSince = null;
        }
        _count = shown;
    }

    /// <summary>Call when a watched buff is missing from the area: true if the area is covered.</summary>
    public bool Check(ReadOnlySpan<byte> bgra, int stride, BuffSearchRegion area, int iconSize, TimeSpan now)
    {
        if (_count < MinGone)
        {
            return false;
        }
        var shown = Count(bgra, stride, area, iconSize, now);
        if (!IsCovered(shown))
        {
            _coveredSince = null;
            return false;
        }
        _coveredSince ??= now;
        if (now - _coveredSince < GiveUpAfter)
        {
            return true;
        }
        _coveredSince = null;
        _count = shown;
        return false;
    }

    private bool IsCovered(int shown) => shown <= _count / 2 && _count - shown >= MinGone;

    /// <summary>
    /// The icons in the area on the frame at <paramref name="now"/>, counted once per frame: every buff missing from
    /// the area asks, and a count over a whole bar at 1440p takes several milliseconds.
    /// </summary>
    private int Count(ReadOnlySpan<byte> bgra, int stride, BuffSearchRegion area, int iconSize, TimeSpan now)
    {
        if (_countedFor != (now, iconSize))
        {
            _counted = IconOutline.Count(bgra, stride, area.X, area.Y, area.Width, area.Height, iconSize, _scratch);
            _countedFor = (now, iconSize);
        }
        return _counted;
    }
}
