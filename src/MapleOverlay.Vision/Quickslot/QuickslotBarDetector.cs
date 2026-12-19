using MapleOverlay.Core;
using MapleOverlay.Core.Calibration;
using MapleOverlay.Core.Detection;
using MapleOverlay.Core.Events;

namespace MapleOverlay.Vision.Quickslot;

/// <summary>
/// Tells whether the game's quickslot bar is on screen at all, and publishes <see cref="QuickslotBarHidden"/> and
/// <see cref="QuickslotBarShown"/> when that changes. The bar shows when at least <see cref="MinIcons"/> of its cells
/// show the frame the game draws round every icon (<see cref="IconOutline"/>). Unlike <see cref="QuickslotCoverGuard"/>,
/// which compares with the icons seen before and gives up after 30 s, this needs no history, so it holds at the login
/// screen, character select and the cash shop however long they last, and straight after the detectors were rebuilt for
/// a new resolution. On the golden screenshots a showing bar has 14 to 29 cells with a frame, and frames with no HUD
/// (a cutscene) or a grid at the wrong place none or one.
/// The bar is called gone once it has been missing for <see cref="GoneAfter"/> (so a screen flash doesn't toggle it) and
/// back after <see cref="SettleFrames"/> frames in a row; the quickslot detectors hold every frame on which it isn't
/// plainly there (<see cref="IsShowing"/>). The state lives in a <see cref="QuickslotBarTracker"/> kept across rebuilt
/// detectors, so the events are raised once per change. With no cells (no quickslot bar set up) the bar always counts as
/// showing.
/// </summary>
public sealed class QuickslotBarDetector : IDetector
{
    public const string DetectorId = "quickslot-bar";

    /// <summary>Cells with an icon frame needed to call the bar there. Frames without the HUD show at most one.</summary>
    public const int MinIcons = 3;

    /// <summary>Frames in a row with the bar there needed to call it back (as the cover guard settles).</summary>
    public const int SettleFrames = QuickslotCoverGuard.SettleFrames;

    /// <summary>How long the bar must be missing before it is called gone.</summary>
    public static readonly TimeSpan GoneAfter = TimeSpan.FromSeconds(0.5);

    private readonly ReadRate? _rate;
    private readonly QuickslotBox[] _cells;
    private readonly int _width;
    private readonly int _height;
    private readonly IReadOnlyList<ClientRect>? _regions;
    private CapturedFrame? _lastFrame;
    private TimeSpan _lastTimestamp;
    private bool _showingNow = true;
    private TimeSpan? _goneSince;
    private int _shownFrames;
    private bool _published;
    private volatile int _lastCount = -1;

    /// <param name="clientWidth">The game area's width the cells are for; frames of another size change nothing.</param>
    /// <param name="clientHeight">The game area's height.</param>
    /// <param name="barCells">Every cell of the quickslot bar; none to always count the bar as showing.</param>
    /// <param name="tracker">The app's bar state, kept across rebuilt detectors; a new one if null.</param>
    /// <param name="rate">The read rate, which <see cref="SettleFrames"/> follows (a span of time); null: 15 fps.</param>
    public QuickslotBarDetector(int clientWidth, int clientHeight, IEnumerable<QuickslotBox>? barCells, QuickslotBarTracker? tracker = null,
        ReadRate? rate = null)
    {
        _rate = rate;
        _width = clientWidth;
        _height = clientHeight;
        _cells = [.. barCells ?? []];
        Tracker = tracker ?? new QuickslotBarTracker();
        _published = Tracker.Visible;
        if (_cells.Length > 0)
        {
            // The outline is looked for at each cell's box and a pixel around it.
            var left = Math.Max(0, _cells.Min(c => c.X) - 1);
            var top = Math.Max(0, _cells.Min(c => c.Y) - 1);
            var right = _cells.Max(c => c.X + c.Width) + 1;
            var bottom = _cells.Max(c => c.Y + c.Height) + 1;
            _regions = [new ClientRect(left, top, right - left, bottom - top)];
        }
        else
        {
            _regions = [];
        }
    }

    public string Id => DetectorId;

    public CalibrationRequirements CalibrationRequirements => CalibrationRequirements.None;

    public IReadOnlyList<ClientRect>? RegionsOfInterest => _regions;

    /// <summary>The bar's state, shared with the quickslot detectors and kept across rebuilds.</summary>
    public QuickslotBarTracker Tracker { get; }

    /// <summary>Cells with an icon frame on the last frame looked at (counting stops at <see cref="MinIcons"/>); -1 before any.</summary>
    public int LastCount => _lastCount;

    /// <summary>
    /// True if the bar is plainly there on <paramref name="frame"/> and has been called back: the quickslot detectors use
    /// nothing from a frame where this is false. Worked out once per frame, whichever detector asks first.
    /// </summary>
    public bool IsShowing(CapturedFrame frame)
    {
        ArgumentNullException.ThrowIfNull(frame);
        if (!ReferenceEquals(frame, _lastFrame) || frame.Timestamp != _lastTimestamp)
        {
            _lastFrame = frame;
            _lastTimestamp = frame.Timestamp;
            Look(frame);
        }
        return _showingNow;
    }

    public void Process(CapturedFrame frame, IEventPublisher events)
    {
        ArgumentNullException.ThrowIfNull(frame);
        ArgumentNullException.ThrowIfNull(events);
        IsShowing(frame);
        var visible = Tracker.Visible;
        if (visible == _published)
        {
            return;
        }
        _published = visible;
        events.Publish(visible ? new QuickslotBarShown(frame.Timestamp) : new QuickslotBarHidden(frame.Timestamp));
    }

    private void Look(CapturedFrame frame)
    {
        if (_cells.Length == 0)
        {
            Tracker.SetVisible(true);
            _showingNow = true;
            return;
        }
        if (frame.Width != _width || frame.Height != _height)
        {
            _showingNow = false; // the cells don't point at the bar; detectors built for this size ignore it anyway
            return;
        }

        var count = Count(frame);
        _lastCount = count;
        if (count >= MinIcons)
        {
            _goneSince = null;
            if (!Tracker.Visible && ++_shownFrames >= ReadRate.Scale(_rate, SettleFrames))
            {
                Tracker.SetVisible(true);
            }
        }
        else
        {
            _shownFrames = 0;
            _goneSince ??= frame.Timestamp;
            if (Tracker.Visible && frame.Timestamp - _goneSince >= GoneAfter)
            {
                Tracker.SetVisible(false);
            }
        }
        _showingNow = count >= MinIcons && Tracker.Visible;
    }

    private int Count(CapturedFrame frame)
    {
        var pixels = frame.Pixels.Span;
        var count = 0;
        foreach (var box in _cells)
        {
            if (box.FitsInside(frame.Width, frame.Height)
                && IconOutline.IsNear(pixels, frame.Stride, frame.Width, frame.Height, box.X, box.Y, Math.Min(box.Width, box.Height))
                && ++count >= MinIcons)
            {
                break;
            }
        }
        return count;
    }
}
