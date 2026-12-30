using MapleOverlay.Core;
using MapleOverlay.Core.Calibration;
using MapleOverlay.Core.Detection;
using MapleOverlay.Core.Events;

namespace MapleOverlay.Vision.BattleAnalysis;

/// <summary>
/// Finds the game's Battle Analysis panel (<see cref="BattleAnalysisPanelFinder"/>) and publishes its total damage and
/// duration as <see cref="BattleAnalysisRead"/> (<see cref="BattleAnalysisTextReader"/>). Needs no calibration. It asks for
/// the whole frame only for the one it searches; then for the panel alone, also for where one was last seen, or for nothing
/// until the next search. Every
/// frame is read on its own: a total that fell is published as read.
/// </summary>
public sealed class BattleAnalysisDetector : IDetector, IMovingRegions
{
    public const string DetectorId = "battle-analysis";

    /// <summary>The time between two searches of the whole frame while no panel is found.</summary>
    public static readonly TimeSpan SearchEvery = TimeSpan.FromSeconds(5);

    /// <summary>The same for <see cref="SeenLately"/> after a panel was last seen, in case it comes back elsewhere.</summary>
    public static readonly TimeSpan SearchSoon = TimeSpan.FromSeconds(2);

    /// <summary>Long enough to open the panel in one map and go on to the boss's.</summary>
    public static readonly TimeSpan SeenLately = TimeSpan.FromMinutes(1);

    /// <summary>A label gone this long (a cutscene, a window over it, the panel moved or closed) is searched for again.</summary>
    public static readonly TimeSpan LostAfter = TimeSpan.FromSeconds(3);

    /// <summary>The time between two looks at a known panel. The game changes it about once a second.</summary>
    public static readonly TimeSpan ReadEvery = TimeSpan.FromMilliseconds(250);

    // An unchanged reading is published again at the first look after this long. Less than a second by more than the time
    // between two looks (up to about 330 ms at low capture rates), so at least one goes out every second.
    private static readonly TimeSpan RepeatAfter = TimeSpan.FromMilliseconds(650);

    /// <summary>
    /// In a video every frame is looked at, and a reading counts at the second one in a row: compression that makes one digit
    /// look like another seldom does so twice, and a wrong total that is too high would hide the right ones after it.
    /// </summary>
    private static readonly TimeSpan ReadEveryInVideo = TimeSpan.FromMilliseconds(30);

    private static readonly IReadOnlyList<ClientRect> Nothing = [];

    private readonly int _width;
    private readonly int _height;
    private readonly int _scale; // of the picture that is read: 1 if the game's blending is undone first
    private readonly EnlargedUi? _enlarged;
    private volatile IReadOnlyList<ClientRect>? _regions; // null: the whole frame, to search it
    private PanelOrigin? _panel;
    private PanelOrigin? _lastPlace; // of a panel that went: it mostly comes back there, as after a loading screen
    private TimeSpan _lastSeen;
    private TimeSpan _nextSearch;
    private TimeSpan _lastLook;
    private TimeSpan? _goneSince;
    private BattleAnalysisReading? _published;
    private TimeSpan _publishedAt;
    private BattleAnalysisReading? _seenInVideo;

    /// <param name="scale">The game's UI scale; 1 to 8.</param>
    public BattleAnalysisDetector(int clientWidth, int clientHeight, double scale)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(clientWidth);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(clientHeight);
        if (!IsSupported(scale))
        {
            throw new ArgumentOutOfRangeException(nameof(scale), scale, "The UI scale must be between 1 and 8.");
        }
        _width = clientWidth;
        _height = clientHeight;
        _enlarged = EnlargedUi.IsNeeded(scale) ? new EnlargedUi(clientWidth, clientHeight, scale) : null;
        _scale = _enlarged is null ? (int)scale : 1;
    }

    /// <summary>
    /// Any scale the game uses. The text is matched pixel by pixel, so at one like 1.5 the game's blending is undone first
    /// (<see cref="EnlargedUi"/>).
    /// </summary>
    public static bool IsSupported(double scale) => scale is >= 1 and <= 8;

    public string Id => DetectorId;

    public CalibrationRequirements CalibrationRequirements => CalibrationRequirements.None;

    public IReadOnlyList<ClientRect>? RegionsOfInterest => _regions;

    public event EventHandler? RegionsChanged;

    public void Process(CapturedFrame frame, IEventPublisher events)
    {
        ArgumentNullException.ThrowIfNull(frame);
        ArgumentNullException.ThrowIfNull(events);
        if (frame.Width != _width || frame.Height != _height)
        {
            return;
        }
        if (_panel is { } panel)
        {
            Look(frame, panel, events);
        }
        else if (_regions is null)
        {
            Search(frame, events);
        }
        else if (frame.Timestamp >= _nextSearch)
        {
            ChangeRegions(null);
        }
        else if (_lastPlace is { } place)
        {
            LookAgain(frame, place, events);
        }
    }

    // On the picture that is read.
    private ClientRect Area(PanelOrigin panel) =>
        BattleAnalysisTextReader.Area(panel, _scale, _enlarged?.Width ?? _width, _enlarged?.Height ?? _height);

    private void Search(CapturedFrame frame, IEventPublisher events)
    {
        if (frame.ReadRegions is not null)
        {
            return; // read before the whole frame was asked for
        }
        frame = _enlarged?.Restore(frame, new ClientRect(0, 0, _enlarged.Width, _enlarged.Height)) ?? frame;
        _panel = frame.IsVideo ? VideoPanelReader.Find(frame, _scale) : BattleAnalysisPanelFinder.Find(frame, _scale);
        if (_panel is not { } panel)
        {
            var lately = _lastPlace is not null && frame.Timestamp - _lastSeen < SeenLately;
            _nextSearch = frame.Timestamp + (lately ? SearchSoon : SearchEvery);
            ChangeRegions(_lastPlace is { } place ? RegionsOf(place) : Nothing);
            return;
        }
        Seen(frame, panel, events);
        ChangeRegions(RegionsOf(panel));
    }

    private ClientRect[] RegionsOf(PanelOrigin panel) => [_enlarged?.Needed(Area(panel)) ?? Area(panel)];

    private void Seen(CapturedFrame frame, PanelOrigin panel, IEventPublisher events)
    {
        (_panel, _lastPlace, _lastSeen, _goneSince) = (panel, panel, frame.Timestamp, null);
        Read(frame, panel, events);
    }

    // Too soon after the last look, or read before this part of the frame was asked for.
    private bool IsNoLook(CapturedFrame frame)
    {
        var sinceLast = frame.Timestamp - _lastLook;
        return (sinceLast >= TimeSpan.Zero && sinceLast < (frame.IsVideo ? ReadEveryInVideo : ReadEvery))
            || (frame.ReadRegions is { } read && !ReadRegions.Covers(read, _regions![0]));
    }

    private bool IsLabelAt(CapturedFrame frame, PanelOrigin panel) =>
        frame.IsVideo ? VideoPanelReader.IsLabelAt(frame, panel, _scale) : BattleAnalysisPanelFinder.IsLabelAt(frame, panel, _scale);

    private void LookAgain(CapturedFrame frame, PanelOrigin place, IEventPublisher events)
    {
        if (IsNoLook(frame))
        {
            return;
        }
        _lastLook = frame.Timestamp;
        frame = _enlarged?.Restore(frame, Area(place)) ?? frame;
        if (IsLabelAt(frame, place))
        {
            Seen(frame, place, events);
        }
    }

    private void Look(CapturedFrame frame, PanelOrigin panel, IEventPublisher events)
    {
        if (IsNoLook(frame))
        {
            return;
        }
        frame = _enlarged?.Restore(frame, Area(panel)) ?? frame;
        if (IsLabelAt(frame, panel))
        {
            Seen(frame, panel, events);
            return;
        }
        _lastLook = frame.Timestamp;
        _goneSince ??= frame.Timestamp;
        if (frame.Timestamp - _goneSince >= LostAfter)
        {
            _panel = null;
            ChangeRegions(null);
        }
    }

    private void Read(CapturedFrame frame, PanelOrigin panel, IEventPublisher events)
    {
        _lastLook = frame.Timestamp;
        if (frame.IsVideo)
        {
            var before = _seenInVideo;
            _seenInVideo = VideoPanelReader.Read(frame, panel, _scale);
            if (_seenInVideo is not { } seen || seen != before)
            {
                return;
            }
            Publish(frame, seen, events);
        }
        else if (BattleAnalysisTextReader.TryRead(frame, panel, _scale, out var reading))
        {
            Publish(frame, reading, events);
        }
    }

    private void Publish(CapturedFrame frame, BattleAnalysisReading reading, IEventPublisher events)
    {
        var sincePublished = frame.Timestamp - _publishedAt;
        if (reading == _published && sincePublished >= TimeSpan.Zero && sincePublished < RepeatAfter)
        {
            return;
        }
        _published = reading;
        _publishedAt = frame.Timestamp;
        events.Publish(new BattleAnalysisRead(reading.TotalDamage, reading.Duration, frame.Timestamp));
    }

    private void ChangeRegions(IReadOnlyList<ClientRect>? regions)
    {
        _regions = regions;
        RegionsChanged?.Invoke(this, EventArgs.Empty);
    }
}
