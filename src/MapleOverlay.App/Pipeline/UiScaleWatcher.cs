using MapleOverlay.Calibration;
using MapleOverlay.Core;
using MapleOverlay.Core.Detection;

namespace MapleOverlay.App.Pipeline;

/// <summary>The part of a frame the watcher looks at, where it was in the client area and the client's size.</summary>
internal sealed record WatchSample(TemplateImage Image, PixelRect Area, PixelSize Client);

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

    /// <summary>
    /// The area of the client where a bar can be, <see cref="UiLayout.QuickslotSearchArea"/>, at this client size. It is
    /// what the watcher needs read from the screen; ask capture for it (<see cref="DetectionPipeline.ExtraRegions"/>).
    /// </summary>
    public static ClientRect? Area(PixelSize client) =>
        UiLayout.UiScalesDiffer(client) && UiLayout.QuickslotSearchArea(client) is { } a
            ? new ClientRect(a.X, a.Y, a.Width, a.Height)
            : null;

    /// <summary>
    /// A copy of that area of the frame when one is due to be looked at, else null (also for a frame that wasn't read
    /// there, which doesn't use up the turn). Capture thread.
    /// </summary>
    public WatchSample? Sample(CapturedFrame frame)
    {
        ArgumentNullException.ThrowIfNull(frame);
        var size = new PixelSize(frame.Width, frame.Height);
        if ((_last is { } last && frame.Timestamp - last < Every) || Area(size) is not { } area
            || (frame.ReadRegions is { } read && !ReadRegions.Covers(read, area)))
        {
            return null;
        }
        _last = frame.Timestamp;
        var rect = new PixelRect(area.X, area.Y, area.Width, area.Height);
        return new WatchSample(TemplateImage.FromFrame(frame, rect), rect, size);
    }

    /// <summary>The UI size the game has switched to, or null. UI thread.</summary>
    /// <param name="current">The UI size in use at this resolution.</param>
    /// <param name="bar">The confirmed quickslot bar.</param>
    public string? Look(TemplateImage frame, string current, QuickslotBarSetup bar) =>
        Observe(frame.Size, QuickslotDetection.Detect(frame, current), current, bar);

    /// <summary>The same for a <see cref="Sample"/>.</summary>
    public string? Look(WatchSample sample, string current, QuickslotBarSetup bar) =>
        Observe(sample.Client, QuickslotDetection.Detect(sample.Image, sample.Area, sample.Client, current), current, bar);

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
}
