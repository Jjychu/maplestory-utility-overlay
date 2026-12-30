using MapleOverlay.App.Pipeline;
using MapleOverlay.Calibration;
using MapleOverlay.Capture.Video;
using MapleOverlay.Core;
using MapleOverlay.Core.Detection;
using MapleOverlay.Core.Events;
using MapleOverlay.Core.Threading;
using MapleOverlay.Features.DamageGraph;
using MapleOverlay.Vision;
using MapleOverlay.Vision.BossBar;
using MapleOverlay.Vision.Quickslot;

namespace MapleOverlay.App.FightVideos;

/// <summary>What a video gave.</summary>
/// <param name="Fights">In the order they were fought.</param>
/// <param name="SawBossBar">Whether a boss's HP bar was seen at all.</param>
/// <param name="SawDamage">Whether Battle Analysis could be read at all.</param>
internal sealed record FightVideoResult(IReadOnlyList<SavedFight> Fights, bool SawBossBar, bool SawDamage);

/// <summary>
/// Goes through a video of the game with the detectors that read the screen in play (<see cref="ProfileDetectorLoader"/>)
/// and records its fights (<see cref="FightRecording"/>), on a clock that runs with the video. It has its own detectors,
/// trackers and events, so it neither hears nor disturbs what the app does with the game meanwhile. Any one thread.
/// </summary>
/// <param name="profiles">The player's calibrated icons.</param>
/// <param name="endAfter">How long a boss's bar must be gone for the fight to be over.</param>
/// <param name="shortest">A fight or run shorter than this is left out.</param>
internal sealed class FightVideoReader(CalibrationProfileStore profiles, TimeSpan endAfter, TimeSpan shortest)
{
    /// <summary>Pictures looked at of each second: the rate the detectors are made for.</summary>
    internal const double PerSecond = ReadRate.Default;

    private static readonly TimeSpan Tick = TimeSpan.FromSeconds(1);

    // Where to look for the quickslot bar, as shares of the video. It may be hidden in some: a loading screen, a cutscene.
    private static readonly double[] Places = [0.5, 0.3, 0.7, 0.15, 0.85, 0.05, 0.95];

    /// <summary>Whether the numbers can be read at a UI size.</summary>
    public static bool CanRead(PixelSize size, string uiScale) =>
        UiLayout.Scale(size, uiScale) is { } scale && Vision.BattleAnalysis.BattleAnalysisDetector.IsSupported(scale);

    /// <summary>
    /// Works out the UI size and the quickslot bar from a few pictures of the video; null if the bar isn't seen in any.
    /// <paramref name="picture"/> is the one it was seen in.
    /// </summary>
    public static FightVideoLayout? Detect(IVideoSource video, string preferredUiScale, out TemplateImage? picture, CancellationToken cancel = default)
    {
        foreach (var place in Places)
        {
            cancel.ThrowIfCancellationRequested();
            picture = PictureAt(video, place, cancel);
            if (picture is not null && QuickslotDetection.Detect(picture, preferredUiScale) is { } found)
            {
                return new FightVideoLayout(found.UiScale, found.Bar);
            }
        }
        picture = null;
        return null;
    }

    /// <summary>The whole picture at a share of the video's length; null if there is none.</summary>
    public static TemplateImage? PictureAt(IVideoSource video, double place, CancellationToken cancel = default)
    {
        ArgumentNullException.ThrowIfNull(video);
        if (!video.GoTo((video.Duration ?? TimeSpan.Zero) * place))
        {
            return null;
        }
        TemplateImage? found = null;
        video.Read(picture =>
        {
            var bgra = new byte[picture.Width * picture.Height * CapturedFrame.BytesPerPixel];
            new VideoPixels(picture.IsBt601, picture.IsFullRange).Fill(
                picture.Data, picture.Stride, picture.Rows, picture.Left, picture.Top, picture.Width, bgra, new byte[picture.Width * picture.Height],
                new ClientRect(0, 0, picture.Width, picture.Height));
            found = new TemplateImage(picture.Width, picture.Height, bgra);
            return false;
        }, PerSecond, cancel);
        return found;
    }

    /// <summary>Goes through the whole video. Throws <see cref="OperationCanceledException"/> when cancelled.</summary>
    /// <param name="began">When the recording of the video began.</param>
    /// <param name="progress">Told the place in the video about once a second of it.</param>
    /// <exception cref="VideoException">The video can't be read to its end.</exception>
    public FightVideoResult Read(
        IVideoSource video, FightVideoSetup setup, FightVideoLayout layout, DateTimeOffset began, IProgress<TimeSpan>? progress = null,
        CancellationToken cancel = default)
    {
        ArgumentNullException.ThrowIfNull(video);
        ArgumentNullException.ThrowIfNull(setup);
        ArgumentNullException.ThrowIfNull(layout);
        var size = new PixelSize(video.Width, video.Height);
        var clock = new VideoClock(began);
        var events = new EventBus(Inline.Instance);
        var fights = new List<SavedFight>();
        var (sawBossBar, sawDamage) = (false, false);
        using var bossBar = events.Subscribe<BossFightStarted>(_ => sawBossBar = true);
        using var damage = events.Subscribe<BattleAnalysisRead>(_ => sawDamage = true);
        var pipeline = new DetectionPipeline(events);
        var load = Loader(setup, layout).Load(size);
        if (load.Detectors.Count == 0)
        {
            throw new InvalidOperationException(load.Message);
        }
        pipeline.SetDetectors(load.Detectors, size);
        var recording = new FightRecording(
            events, clock, new FightSources(() => setup.Skills, () => setup.Buffs, () => setup.Features),
            fight => fights.Add(fight with { Character = setup.Character }), () => shortest);

        var bgra = new byte[size.Width * size.Height * CapturedFrame.BytesPerPixel];
        var luma = new byte[size.Width * size.Height];
        IReadOnlyList<ClientRect> whole = [new ClientRect(0, 0, size.Width, size.Height)];
        VideoPixels? pixels = null;
        var kind = (Bt601: false, Full: false);
        var nextTick = TimeSpan.Zero;
        _ = video.GoTo(TimeSpan.Zero);
        video.Read(picture =>
        {
            if (picture.Width != size.Width || picture.Height != size.Height)
            {
                return true; // the recording was resized: nothing is where it was
            }
            if (pixels is null || kind != (picture.IsBt601, picture.IsFullRange))
            {
                kind = (picture.IsBt601, picture.IsFullRange);
                pixels = new VideoPixels(kind.Bt601, kind.Full);
            }
            // Only what the detectors look at is made into pixels, as capture does.
            var regions = pipeline.Regions;
            foreach (var part in regions ?? whole)
            {
                pixels.Fill(picture.Data, picture.Stride, picture.Rows, picture.Left, picture.Top, size.Width, bgra, luma, part);
            }
            clock.Now = picture.Time;
            pipeline.OnFrame(new CapturedFrame(size.Width, size.Height, size.Width * CapturedFrame.BytesPerPixel, bgra, picture.Time, regions, luma));
            if (picture.Time >= nextTick)
            {
                nextTick = picture.Time + Tick;
                recording.Advance(picture.Time);
                progress?.Report(picture.Time);
            }
            return true;
        }, PerSecond, cancel);
        cancel.ThrowIfCancellationRequested();
        recording.Stop();
        return new FightVideoResult(fights, sawBossBar, sawDamage);
    }

    private ProfileDetectorLoader Loader(FightVideoSetup setup, FightVideoLayout layout) => new(
        profiles, () => layout.UiScale, () => layout.Bar, () => setup.Quickslots, countdowns: () => setup.Countdowns,
        bossFight: new BossFightTracker { EndAfter = endAfter }, quickslotBar: new QuickslotBarTracker(), charges: () => setup.Charges,
        ownsChargeIcon: setup.OwnsCharge, fightReadings: () => true, usesIcons: setup.UsesIcons);

    private sealed class VideoClock(DateTimeOffset began) : IClock
    {
        public TimeSpan Now { get; set; }

        public DateTimeOffset UtcNow => began.ToUniversalTime() + Now;
    }

    /// <summary>Events are handled where they are published: nothing here has to be on the UI thread.</summary>
    private sealed class Inline : IUiDispatcher
    {
        public static readonly Inline Instance = new();

        public void Post(Action action) => action();
    }
}
