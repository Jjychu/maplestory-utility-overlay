using MapleOverlay.Core;
using MapleOverlay.Core.Calibration;
using MapleOverlay.Core.Detection;
using MapleOverlay.Core.Events;
using MapleOverlay.Vision.BuffBar;

namespace MapleOverlay.Vision.BossBar;

/// <summary>
/// Watches for the bind debuff's icon under the left side of the boss HP bar and publishes <see cref="BossBindAppeared"/>,
/// <see cref="BossBindTimerRead"/> (the number on the icon, read like a buff icon's) and <see cref="BossBindEnded"/>.
/// The icon is the player's own calibrated picture; it is looked for only while <see cref="BossHpBarDetector"/> sees the
/// bar (so nothing is searched outside a boss fight) and only in a box worked out from the game size and UI scale.
/// The matching, debouncing and number reading are those of <see cref="BuffBarDetector"/>, which this wraps.
/// </summary>
/// <remarks>
/// Must run after the <see cref="BossHpBarDetector"/> it is given, on the same thread. The box is a first guess from
/// the maintainer's description (under the bar's left half) and still has to be checked against real frames.
/// </remarks>
public sealed class BossBindDetector : IDetector
{
    public const string DetectorId = "boss-bind";

    /// <summary>Template id of the bind icon in the calibration profile.</summary>
    public const string IconId = KnownIcons.BossBind;

    /// <summary>A bar seen again within this long keeps a showing bind; gone longer, the bind is reported ended (<see cref="BossBindEnded.BarLost"/>).</summary>
    public static readonly TimeSpan BarLostAfter = TimeSpan.FromSeconds(2);

    // 1x measurements of the search box, from the left end of the bar's search strip.
    private const double BoxWidth = 400;
    private const double BoxBottom = 58 + 80;

    /// <summary>
    /// The icon flashes in its last second and may drop out of the match for a moment, so six frames missing at 15 fps
    /// (0.4 s) are waited out; that is a span of time and scales with the read rate, as does the search throttle.
    /// Two frames to appear stay two frames.
    /// </summary>
    private static BuffBarDetectorOptions OptionsFor(ReadRate? rate, Func<double?>? endWaitFramesAt15) => new()
    {
        FramesToAppear = 2,
        FramesToDisappear = 6,
        AbsentSearchEveryFrames = 6,
        Rate = rate,
        DisappearFramesAt15 = endWaitFramesAt15,
    };

    private readonly BossHpBarDetector _boss;
    private readonly Func<BuffBarDetector> _create;
    private readonly Translator _translator = new();
    private BuffBarDetector _inner;
    private TimeSpan _barSeenAt;
    private bool _barEverSeen;

    /// <param name="boss">The boss bar detector run just before this one.</param>
    /// <param name="clientWidth">The game area's width; frames of another size are ignored.</param>
    /// <param name="clientHeight">The game area's height.</param>
    /// <param name="scale">The game's UI scale, as for the boss bar detector.</param>
    /// <param name="iconWidth">The calibrated bind icon's size.</param>
    /// <param name="iconHeight">The calibrated bind icon's size.</param>
    /// <param name="iconBgra">The calibrated bind icon, 32-bit BGRA, tightly packed.</param>
    /// <param name="rate">The rate this detector sees frames at; null counts frames as at 15 fps.</param>
    /// <param name="endWaitFramesAt15">The player's wait before the icon counts as gone, in frames at 15 fps, read at every frame; null: 6.</param>
    public BossBindDetector(
        BossHpBarDetector boss, int clientWidth, int clientHeight, double scale, int iconWidth, int iconHeight, ReadOnlySpan<byte> iconBgra,
        ReadRate? rate = null, Func<double?>? endWaitFramesAt15 = null)
    {
        ArgumentNullException.ThrowIfNull(boss);
        _boss = boss;
        Box = SearchBox(clientWidth, clientHeight, scale);
        var template = BuffIconTemplate.FromBgra(IconId, [KnownRegions.BuffBar], iconWidth, iconHeight, iconBgra, hasCountdown: true, countdownLayout: CountdownLayout.BottomLeft);
        var options = OptionsFor(rate, endWaitFramesAt15);
        var box = new BuffSearchRegion(Box.X, Box.Y, Box.Width, Box.Height);
        _create = () => new BuffBarDetector(clientWidth, clientHeight, box, null, [template], options);
        _inner = _create();
    }

    public string Id => DetectorId;

    public CalibrationRequirements CalibrationRequirements => CalibrationRequirements.None;

    /// <summary>Where the icon is looked for, in client-area pixels; for the debug view.</summary>
    public ClientRect Box { get; }

    public IReadOnlyList<ClientRect>? RegionsOfInterest => _inner.RegionsOfInterest;

    /// <summary>The matcher's last result for the icon (its score is what <c>ScaledMatchWatcher</c> judges a scaled icon by).</summary>
    public IReadOnlyList<BuffMatch> LastMatches => _inner.LastMatches;

    /// <summary>True while the bind icon counts as showing.</summary>
    public bool BindShowing => _translator.Showing;

    /// <summary>The search box for a game area of this size at this UI scale.</summary>
    public static ClientRect SearchBox(int clientWidth, int clientHeight, double scale)
    {
        var strip = BossBarFinder.SearchArea(clientWidth, clientHeight, scale);
        var width = Math.Min(strip.Width, (int)Math.Ceiling(BoxWidth * scale));
        var height = Math.Min(clientHeight, (int)Math.Ceiling(BoxBottom * scale));
        return new ClientRect(strip.X, 0, width, height);
    }

    public void Process(CapturedFrame frame, IEventPublisher events)
    {
        ArgumentNullException.ThrowIfNull(frame);
        ArgumentNullException.ThrowIfNull(events);
        _translator.Target = events;
        if (_boss.LastSighting is not null)
        {
            _barSeenAt = frame.Timestamp;
            _barEverSeen = true;
            _inner.Process(frame, _translator);
            return;
        }
        // The bar flickers behind skill effects: a short gap changes nothing, a long one means the fight moved on.
        if (_translator.Showing && _barEverSeen && frame.Timestamp - _barSeenAt >= BarLostAfter)
        {
            _translator.Showing = false;
            events.Publish(new BossBindEnded(frame.Timestamp, BarLost: true));
            _inner = _create();
        }
    }

    // Turns the buff events of the wrapped detector into the bind's own, and remembers whether the icon shows.
    private sealed class Translator : IEventPublisher
    {
        public IEventPublisher? Target { get; set; }

        public bool Showing { get; set; }

        public void Publish(IOverlayEvent evt)
        {
            switch (evt)
            {
                case BuffAppeared appeared:
                    Showing = true;
                    Target?.Publish(new BossBindAppeared(appeared.Timestamp));
                    break;
                case BuffDisappeared gone:
                    Showing = false;
                    Target?.Publish(new BossBindEnded(gone.Timestamp));
                    break;
                case BuffTimerRead read:
                    Target?.Publish(new BossBindTimerRead(read.Remaining, read.Timestamp));
                    break;
            }
        }
    }
}
