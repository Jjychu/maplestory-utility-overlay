using MapleOverlay.Core.Detection;

namespace MapleOverlay.Vision.Quickslot;

/// <summary>
/// Tells when the whole quickslot bar has dimmed at once: the screen fading to black and back around a cutscene or a
/// map change. The icon frames stay plainly there while it fades, so neither <see cref="QuickslotBarDetector"/> nor
/// <see cref="QuickslotCoverGuard"/> holds those frames, and every ready skill would darken past its "used" level
/// together (seen in game: four glowing skills "used" in one frame, 0.7 s before the bar went). A use darkens one cell,
/// or a few in a burst sequence; a fade darkens most of the bar. Each cell's level (mean brightest channel) is compared
/// with a reference that follows it up at once and down slowly (<see cref="FallSeconds"/>), so a skill that has been on
/// cooldown a while doesn't count; the bar is called dimmed while <see cref="DimShare"/> of its cells are at least
/// <see cref="DropShare"/> under their reference. While dimmed the references stay put, so the fade back in is held too.
/// </summary>
internal sealed class QuickslotFadeGuard
{
    /// <summary>How much darker than its reference a cell must be to count. Half the "used" drop, so a fade is caught first.</summary>
    public const double DropShare = QuickslotWatchConfig.DefaultUsedDropShare / 2;

    /// <summary>Share of the bar's cells that must have dimmed. A burst sequence darkens well under half of a bar.</summary>
    public const double DimShare = 0.6;

    /// <summary>With fewer cells than this, one skill used would be most of the bar, so nothing is held.</summary>
    public const int MinCells = 6;

    /// <summary>How long a cell's reference takes to follow it down (time constant).</summary>
    public const double FallSeconds = 3;

    /// <summary>
    /// A bar seen dimmed this long is taken as it now is (references start over), so nothing stays held for good. Only
    /// frames this guard looked at count: the bar hidden in between (a cutscene) adds at most one step.
    /// </summary>
    public static readonly TimeSpan GiveUpAfter = TimeSpan.FromSeconds(3);

    /// <summary>The longest step the references move by in one frame, so a long gap (the bar hidden) moves them little.</summary>
    private static readonly TimeSpan MaxStep = TimeSpan.FromMilliseconds(100);

    private IReadOnlyList<QuickslotBox>? _cells;
    private double[] _reference = [];
    private TimeSpan? _last;
    private double _dimSeconds;

    /// <summary>True if the bar has dimmed as a whole on this frame, so it must not be used.</summary>
    public bool Check(CapturedFrame frame, IReadOnlyList<QuickslotBox> cells)
    {
        if (!ReferenceEquals(cells, _cells))
        {
            _cells = cells;
            _reference = new double[cells.Count];
            Array.Fill(_reference, double.NaN);
            _dimSeconds = 0;
        }
        var step = _last is { } last && frame.Timestamp >= last
            ? Math.Min((frame.Timestamp - last).TotalSeconds, MaxStep.TotalSeconds)
            : 0;
        _last = frame.Timestamp;

        var levels = new double[cells.Count];
        int counted = 0, dimmed = 0;
        for (var i = 0; i < cells.Count; i++)
        {
            if (!cells[i].FitsInside(frame.Width, frame.Height))
            {
                levels[i] = double.NaN;
                continue;
            }
            var level = levels[i] = SampledValue(frame, cells[i]);
            var reference = _reference[i];
            if (double.IsNaN(reference) || reference < QuickslotBrightness.MinReadyLevel)
            {
                continue; // not known yet, or too dark to tell (an empty slot on a dark bar)
            }
            counted++;
            if (level <= reference * (1 - DropShare))
            {
                dimmed++;
            }
        }

        var dim = counted >= MinCells && cells.Count >= MinCells && dimmed >= counted * DimShare;
        if (dim)
        {
            _dimSeconds += step;
            if (_dimSeconds < GiveUpAfter.TotalSeconds)
            {
                return true; // references stay put for the fade back in
            }
            Array.Copy(levels, _reference, levels.Length); // dimmed for good: take the bar as it now is
            _dimSeconds = 0;
            return false;
        }
        _dimSeconds = 0;
        for (var i = 0; i < levels.Length; i++)
        {
            var level = levels[i];
            if (double.IsNaN(level))
            {
                continue;
            }
            var reference = _reference[i];
            _reference[i] = double.IsNaN(reference) || level >= reference
                ? level
                : reference + (level - reference) * Math.Min(1, step / FallSeconds);
        }
        return false;
    }

    /// <summary>The mean brightest channel over every other row and column of the cell: a fade dims it all alike.</summary>
    private static double SampledValue(CapturedFrame frame, QuickslotBox box)
    {
        var pixels = frame.Pixels.Span;
        long sum = 0;
        var count = 0;
        for (var y = box.Y; y < box.Y + box.Height; y += 2)
        {
            var row = y * frame.Stride;
            for (var x = box.X; x < box.X + box.Width; x += 2)
            {
                var i = row + x * CapturedFrame.BytesPerPixel;
                sum += Math.Max(pixels[i], Math.Max(pixels[i + 1], pixels[i + 2]));
                count++;
            }
        }
        return count == 0 ? 0 : (double)sum / count;
    }

    /// <summary>Forget everything (the frame size changed).</summary>
    public void Reset()
    {
        _cells = null;
        _last = null;
        _dimSeconds = 0;
    }
}
