using MapleOverlay.Core.Detection;

namespace MapleOverlay.Vision.Quickslot;

/// <summary>
/// Tells when a large part of the quickslot bar is covered (a game window, a cutscene, a screen flash). It remembers
/// which cells have shown an icon frame (<see cref="IconOutline"/>), so empty slots don't count, and calls the bar
/// covered while <see cref="CoveredShare"/> of them have lost it.
/// </summary>
/// <param name="giveUpAfter">How long a cover lasts at most; <see cref="GiveUpAfter"/> if null.</param>
/// <param name="rate">The read rate; <see cref="SettleFrames"/> is a span of time (a fading window) and scales with it. Null: 15 fps.</param>
internal sealed class QuickslotCoverGuard(TimeSpan? giveUpAfter = null, ReadRate? rate = null)
{
    /// <summary>Share of the icons that must be gone. Skills flashing ready together lose their frames too, so not low.</summary>
    public const double CoveredShare = 0.4;

    /// <summary>With fewer icons than this seen, a couple of ready flashes would look like a cover, so nothing is held.</summary>
    public const int MinIcons = 8;

    /// <summary>Clear frames needed after a cover, so a window fading out isn't read as skills being used.</summary>
    public const int SettleFrames = 5;

    /// <summary>A bar covered this long is taken as it now is (e.g. its skills were moved).</summary>
    public static readonly TimeSpan GiveUpAfter = TimeSpan.FromSeconds(30);

    private readonly TimeSpan _giveUpAfter = giveUpAfter ?? GiveUpAfter;
    private readonly HashSet<QuickslotBox> _icons = [];
    private TimeSpan? _coveredSince;
    private int _settle;

    /// <summary>True if this frame must not be used.</summary>
    public bool Check(CapturedFrame frame, IReadOnlyList<QuickslotBox> cells)
    {
        var pixels = frame.Pixels.Span;
        var shown = new List<QuickslotBox>(cells.Count);
        var missing = 0;
        foreach (var box in cells)
        {
            if (box.FitsInside(frame.Width, frame.Height)
                && IconOutline.IsNear(
                    pixels, frame.Stride, frame.Width, frame.Height, box.X, box.Y, Math.Min(box.Width, box.Height)))
            {
                shown.Add(box);
            }
            else if (_icons.Contains(box))
            {
                missing++;
            }
        }

        if (_icons.Count >= MinIcons && missing >= _icons.Count * CoveredShare)
        {
            _coveredSince ??= frame.Timestamp;
            if (frame.Timestamp - _coveredSince < _giveUpAfter)
            {
                _settle = ReadRate.Scale(rate, SettleFrames);
                return true;
            }
            _icons.Clear();
            _settle = 0;
        }

        _coveredSince = null;
        _icons.UnionWith(shown);
        if (_settle > 0)
        {
            _settle--;
            return true;
        }
        return false;
    }

    public void Reset()
    {
        _icons.Clear();
        _coveredSince = null;
        _settle = 0;
    }
}
