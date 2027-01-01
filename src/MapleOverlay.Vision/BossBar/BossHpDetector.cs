using MapleOverlay.Core;
using MapleOverlay.Core.Calibration;
using MapleOverlay.Core.Detection;
using MapleOverlay.Core.Events;

namespace MapleOverlay.Vision.BossBar;

/// <summary>
/// Reads the HP % under the boss's portrait (<see cref="BossHpReader"/>) and publishes <see cref="BossHpRead"/> when it
/// changes and at least once a second. It looks only while <see cref="BossHpBarDetector"/> sees the boss bar, about four
/// times a second. Every look stands on its own: a number that can't be read for certain (a window over it, a fade)
/// publishes no number, only <see cref="BossHpUnreadable"/> about once a second once the fight has started. Needs no calibration.
/// </summary>
/// <remarks>Must run after the <see cref="BossHpBarDetector"/> it is given, on the same thread.</remarks>
public sealed class BossHpDetector : IDetector
{
    public const string DetectorId = "boss-hp";

    /// <summary>The time between two looks, by the frames' timestamps.</summary>
    public static readonly TimeSpan LookEvery = TimeSpan.FromMilliseconds(250);

    /// <summary>
    /// An unchanged number is published again at the first look this long after the last time. The look after that may
    /// be up to 400 ms later (a look and a frame at 7 fps), so waiting for the full second would miss it.
    /// </summary>
    public static readonly TimeSpan RepeatAfter = TimeSpan.FromMilliseconds(600);

    private readonly BossHpBarDetector _boss;
    private readonly BossHpReader _reader;
    private readonly EnlargedUi? _enlarged;
    private readonly (int Width, int Height) _size;
    private readonly IReadOnlyList<ClientRect> _regions;
    private TimeSpan? _lookedAt;
    private TimeSpan _publishedAt;
    private int? _published; // in tenths of a percent
    private TimeSpan? _unreadableAt;

    /// <param name="boss">Its last sighting says whether a boss bar is on the frame.</param>
    /// <param name="scale">The game's UI scale; 1 to 8.</param>
    public BossHpDetector(BossHpBarDetector boss, int clientWidth, int clientHeight, double scale)
    {
        ArgumentNullException.ThrowIfNull(boss);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(clientWidth);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(clientHeight);
        if (!IsSupported(scale))
        {
            throw new ArgumentOutOfRangeException(nameof(scale), scale, "The UI scale must be between 1 and 8.");
        }
        _boss = boss;
        _size = (clientWidth, clientHeight);
        _enlarged = EnlargedUi.IsNeeded(scale) ? new EnlargedUi(clientWidth, clientHeight, scale) : null;
        _reader = _enlarged is null ? new BossHpReader(clientWidth, clientHeight, (int)scale) : new BossHpReader(_enlarged.Width, _enlarged.Height, 1);
        _regions = _reader.Area.IsEmpty ? [] : [_enlarged?.Needed(_reader.Area) ?? _reader.Area];
    }

    /// <summary>
    /// Any scale the game uses. The text is matched pixel by pixel, so at one like 1.5 the game's blending is undone first
    /// (<see cref="EnlargedUi"/>).
    /// </summary>
    public static bool IsSupported(double scale) => scale is >= 1 and <= 8;

    public string Id => DetectorId;

    public CalibrationRequirements CalibrationRequirements => CalibrationRequirements.None;

    public IReadOnlyList<ClientRect>? RegionsOfInterest => _regions;

    /// <summary>How many times the box was looked at. For tests.</summary>
    internal int Looks { get; private set; }

    public void Process(CapturedFrame frame, IEventPublisher events)
    {
        ArgumentNullException.ThrowIfNull(frame);
        ArgumentNullException.ThrowIfNull(events);
        var now = frame.Timestamp;
        if (_boss.LastSighting is null || (_lookedAt is { } last && now >= last && now - last < LookEvery))
        {
            return;
        }
        _lookedAt = now;
        Looks++;
        if (_enlarged is not null)
        {
            if (_reader.Area.IsEmpty || (frame.Width, frame.Height) != _size)
            {
                return;
            }
            frame = _enlarged.Restore(frame, _reader.Area);
        }
        if (_reader.Read(frame.Pixels.Span, frame.Stride, frame.Width, frame.Height, frame.Luma.Span) is not { } tenths)
        {
            // The tracker has seen the bar for a while, so this isn't one frame mistaken for a bar.
            if (_boss.Tracker.InFight && !_reader.Area.IsEmpty && (_enlarged is not null || (frame.Width, frame.Height) == _size)
                && !(_unreadableAt is { } at && now >= at && now - at < RepeatAfter))
            {
                _unreadableAt = now;
                events.Publish(new BossHpUnreadable(now));
            }
            return;
        }
        if (tenths == _published && now >= _publishedAt && now - _publishedAt < RepeatAfter)
        {
            return;
        }
        _published = tenths;
        _publishedAt = now;
        events.Publish(new BossHpRead(tenths / 10.0, now));
    }
}
