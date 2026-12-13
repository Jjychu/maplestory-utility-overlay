using MapleOverlay.Calibration;
using MapleOverlay.Core.Detection;

namespace MapleOverlay.App.Pipeline;

/// <summary>
/// Notices that the player switched the game's UI size without changing the resolution, which nothing else shows: it
/// looks for the confirmed quickslot bar on a captured frame every few seconds and reports a size once the bar has
/// repeatedly been found where only that size puts it. Screen-reading only.
/// </summary>
internal sealed class UiScaleWatcher
{
    internal static readonly TimeSpan Every = TimeSpan.FromSeconds(3);

    /// <summary>Looks in a row that must agree: one odd frame (an effect over the bar) changes nothing.</summary>
    internal const int Agreeing = 3;

    // Empty slots at the end of a bar can cost a column or two.
    private const int ColumnSlack = 2;

    private TimeSpan? _last;
    private (PixelSize Size, string UiScale)? _candidate;
    private int _count;

    /// <summary>A copy of the frame when one is due to be looked at, else null. Capture thread.</summary>
    public TemplateImage? Sample(CapturedFrame frame)
    {
        ArgumentNullException.ThrowIfNull(frame);
        var size = new PixelSize(frame.Width, frame.Height);
        if ((_last is { } last && frame.Timestamp - last < Every) || !ScalesDiffer(size))
        {
            return null;
        }
        _last = frame.Timestamp;
        return TemplateImage.FromFrame(frame, new PixelRect(0, 0, frame.Width, frame.Height));
    }

    /// <summary>The UI size the game has switched to, or null. UI thread.</summary>
    /// <param name="current">The UI size in use at this resolution.</param>
    /// <param name="bar">The confirmed quickslot bar.</param>
    public string? Look(TemplateImage frame, string current, QuickslotBarSetup bar) =>
        Observe(frame.Size, QuickslotDetection.Detect(frame, current), current, bar);

    internal string? Observe(PixelSize size, (string UiScale, QuickslotBarSetup Bar)? found, string current, QuickslotBarSetup bar)
    {
        if (found is not { } seen
            || UiLayout.Scale(size, seen.UiScale) == UiLayout.Scale(size, current)
            || seen.Bar.Alignment != bar.Alignment
            || Math.Abs(seen.Bar.Columns - bar.Columns) > ColumnSlack)
        {
            _candidate = null;
            return null;
        }
        _count = _candidate == (size, seen.UiScale) ? _count + 1 : 1;
        _candidate = (size, seen.UiScale);
        if (_count < Agreeing)
        {
            return null;
        }
        _candidate = null;
        return seen.UiScale;
    }

    /// <summary>Whether the UI sizes look different at all here (they don't at, say, 1280x720 or 1366x768).</summary>
    internal static bool ScalesDiffer(PixelSize size) =>
        UiLayout.Scale(size, UiLayout.DefaultUi) != UiLayout.Scale(size, UiLayout.IdealUi);
}
