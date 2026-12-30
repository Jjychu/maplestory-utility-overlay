using MapleOverlay.Core;
using MapleOverlay.Core.Calibration;
using MapleOverlay.Core.Detection;
using MapleOverlay.Core.Events;
using MapleOverlay.Vision.Quickslot;

namespace MapleOverlay.Vision.BossBar;

/// <summary>
/// Publishes <see cref="BossFightStarted"/> and <see cref="BossFightEnded"/> from the boss HP bar at the top of the game
/// area (<see cref="BossBarFinder"/>), debounced by <see cref="BossFightTracker"/>. Needs no calibration. Whether the
/// game's UI is hidden (a cutscene) is told from the quickslot bar's cells, as the quickslot detectors' cover guard
/// does; with no cells (no quickslot bar set up) the UI always counts as showing.
/// </summary>
public sealed class BossHpBarDetector : IDetector
{
    public const string DetectorId = "boss-hp-bar";

    /// <summary>The UI counts as hidden for at most this long, in case the quickslot bar was rearranged.</summary>
    public static readonly TimeSpan UiHiddenGiveUpAfter = TimeSpan.FromMinutes(2);

    private readonly BossBarFinder _finder;
    private readonly EnlargedUi? _enlarged;
    private readonly (int Width, int Height) _size;
    private readonly BossFightTracker _tracker;
    private readonly QuickslotBox[] _barCells;
    // A cutscene can be long; a bar hidden this long is taken as rearranged instead, so a fight can still end.
    private readonly QuickslotCoverGuard _guard;
    private readonly IReadOnlyList<ClientRect> _regions;
    private volatile Seen? _last;
    private volatile bool _uiHidden;

    /// <param name="clientWidth">The game area's width the detector is built for; frames of another size are ignored.</param>
    /// <param name="clientHeight">The game area's height.</param>
    /// <param name="scale">The game's UI scale (1 at 720p and 1080p Ideal, 1.41 at 1080p Default, 2 at 1440p Ideal).</param>
    /// <param name="barCells">Every cell of the quickslot bar, to tell a hidden UI; none to always count it as showing.</param>
    /// <param name="tracker">The app's fight state, kept across rebuilt detectors; a new one if null.</param>
    public BossHpBarDetector(
        int clientWidth, int clientHeight, double scale, IEnumerable<QuickslotBox>? barCells = null, BossFightTracker? tracker = null,
        ReadRate? rate = null)
    {
        _guard = new QuickslotCoverGuard(UiHiddenGiveUpAfter, rate);
        _enlarged = EnlargedUi.IsNeeded(scale) ? new EnlargedUi(clientWidth, clientHeight, scale) : null;
        _finder = _enlarged is null ? new BossBarFinder(clientWidth, clientHeight, scale) : new BossBarFinder(_enlarged.Width, _enlarged.Height, 1);
        SearchArea = _enlarged?.Needed(_finder.Area) ?? _finder.Area;
        _size = (clientWidth, clientHeight);
        _tracker = tracker ?? new BossFightTracker();
        _barCells = [.. barCells ?? []];
        var regions = new List<ClientRect> { SearchArea };
        if (_barCells.Length > 0)
        {
            // The cover guard looks at each cell's frame and a pixel around it.
            var left = _barCells.Min(c => c.X) - 1;
            var top = _barCells.Min(c => c.Y) - 1;
            var right = _barCells.Max(c => c.X + c.Width) + 1;
            var bottom = _barCells.Max(c => c.Y + c.Height) + 1;
            regions.Add(new ClientRect(left, top, right - left, bottom - top));
        }
        _regions = regions;
    }

    public string Id => DetectorId;

    public CalibrationRequirements CalibrationRequirements => CalibrationRequirements.None;

    public IReadOnlyList<ClientRect>? RegionsOfInterest => _regions;

    /// <summary>The fight state this detector updates.</summary>
    public BossFightTracker Tracker => _tracker;

    /// <summary>Where the bar was on the last frame, or null; for the debug view.</summary>
    public BossBarSighting? LastSighting => _last?.Sighting;

    /// <summary>True if the game's UI was hidden on the last frame.</summary>
    public bool UiHidden => _uiHidden;

    /// <summary>The strip searched, in client-area pixels; for the debug view.</summary>
    public ClientRect SearchArea { get; }

    public void Process(CapturedFrame frame, IEventPublisher events)
    {
        ArgumentNullException.ThrowIfNull(frame);
        ArgumentNullException.ThrowIfNull(events);
        var sighting = Find(frame);
        _last = sighting is { } seen ? new Seen(seen) : null;
        var hidden = _barCells.Length > 0 && _guard.Check(frame, _barCells);
        _uiHidden = hidden;
        switch (_tracker.Update(frame.Timestamp, sighting is not null, hidden))
        {
            case BossFightChange.Started:
                events.Publish(new BossFightStarted(frame.Timestamp));
                break;
            case BossFightChange.Ended:
                events.Publish(new BossFightEnded(frame.Timestamp));
                break;
        }
    }

    private BossBarSighting? Find(CapturedFrame frame)
    {
        if (_enlarged is null)
        {
            return _finder.Find(frame.Pixels.Span, frame.Stride, frame.Width, frame.Height, frame.Luma.Span);
        }
        if ((frame.Width, frame.Height) != _size)
        {
            return null;
        }
        var drawn = _enlarged.Restore(frame, _finder.Area);
        return _finder.Find(drawn.Pixels.Span, drawn.Stride, drawn.Width, drawn.Height, drawn.Luma.Span) is { } found
            ? found with { Box = _enlarged.OnFrame(found.Box) }
            : null;
    }

    // A reference, so the debug view on another thread never reads half of one.
    private sealed record Seen(BossBarSighting Sighting);
}
