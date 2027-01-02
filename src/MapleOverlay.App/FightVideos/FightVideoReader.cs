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
/// <param name="CutAtStart">The first fight was already going where the section starts.</param>
/// <param name="CutAtEnd">The last fight was still going where the section ends.</param>
/// <param name="NoIcons">There were buffs to look for, but no icons of them for the game's size.</param>
internal sealed record FightVideoResult(
    IReadOnlyList<SavedFight> Fights, bool SawBossBar, bool SawDamage, bool CutAtStart = false, bool CutAtEnd = false, bool NoIcons = false);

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

    // A boss's bar that is there at the section's start tells of a fight after this long at most, and Battle Analysis moving
    // on of a run: its panel is searched for every few seconds only.
    private static readonly TimeSpan BossSeenWithin = TimeSpan.FromSeconds(2), RunSeenWithin = TimeSpan.FromSeconds(7);

    // Battle Analysis's timer shows whole seconds.
    private static readonly TimeSpan TimerStep = TimeSpan.FromSeconds(1);

    // Where to look for the quickslot bar, as shares of the section. It may be hidden in some: a loading screen, a cutscene.
    private static readonly double[] Places = [0.5, 0.3, 0.7, 0.15, 0.85, 0.05, 0.95];

    // Of these, how many are looked at to tell whether the recorder enlarged the game.
    private const int PicturesCompared = 3;

    /// <summary>
    /// Works out the UI size and the quickslot bar from a few pictures of the section; null if the bar isn't seen in any.
    /// <paramref name="picture"/> is the one it was seen in.
    /// </summary>
    public static FightVideoLayout? Detect(
        IVideoSource video, VideoSection section, string preferredUiScale, out TemplateImage? picture, CancellationToken cancel = default)
    {
        ArgumentNullException.ThrowIfNull(video);
        ArgumentNullException.ThrowIfNull(section);
        foreach (var place in Places)
        {
            cancel.ThrowIfCancellationRequested();
            picture = PictureAt(video, section, place, cancel)?.Image;
            if (picture is not null && QuickslotDetection.Detect(picture, preferredUiScale) is { } found)
            {
                return new FightVideoLayout(found.UiScale, found.Bar);
            }
        }
        picture = null;
        return null;
    }

    // The whole picture at a share of the section's length; null if there is none.
    private static (TemplateImage Image, byte[] Luma)? PictureAt(IVideoSource video, VideoSection section, double place, CancellationToken cancel)
    {
        if (!video.GoTo(section.At(place, video.Duration ?? section.From)))
        {
            return null;
        }
        (TemplateImage, byte[])? found = null;
        video.Read(picture =>
        {
            if (picture.Time < section.From)
            {
                return true; // a jump can land somewhat before
            }
            if (!section.Holds(picture.Time))
            {
                return false;
            }
            var bgra = new byte[picture.Width * picture.Height * CapturedFrame.BytesPerPixel];
            var luma = new byte[picture.Width * picture.Height];
            new VideoPixels(picture.IsBt601, picture.IsFullRange).Fill(
                picture.Data, picture.Stride, picture.Rows, picture.Left, picture.Top, picture.Width, bgra, luma,
                new ClientRect(0, 0, picture.Width, picture.Height));
            found = (new TemplateImage(picture.Width, picture.Height, bgra), luma);
            return false;
        }, PerSecond, cancel);
        return found;
    }

    // A game played at 1366x768 and enlarged by the recorder has the same quickslot bar, in the same place, as one that enlarges
    // itself to the video's size, so the layout found is right for either.
    internal static RecorderEnlargement? FindEnlargement(IVideoSource video, VideoSection section, string uiScale, CancellationToken cancel)
    {
        if (uiScale == UiLayout.IdealUi || !RecorderEnlargement.IsPossible(video.Width, video.Height))
        {
            return null;
        }
        var pictures = new List<byte[]>();
        foreach (var place in Places.Take(PicturesCompared))
        {
            cancel.ThrowIfCancellationRequested();
            if (PictureAt(video, section, place, cancel) is { } picture && picture.Luma.Length == video.Width * video.Height)
            {
                pictures.Add(picture.Luma);
            }
        }
        return RecorderEnlargement.Find(pictures, video.Width, video.Height);
    }

    /// <summary>Goes through a section of the video; nothing outside it counts. Throws <see cref="OperationCanceledException"/> when cancelled.</summary>
    /// <param name="began">When the recording of the video began.</param>
    /// <param name="progress">Told the place in the video about once a second of it.</param>
    /// <exception cref="VideoException">The section can't be read to its end.</exception>
    public FightVideoResult Read(
        IVideoSource video, VideoSection section, FightVideoSetup setup, FightVideoLayout layout, DateTimeOffset began, IProgress<TimeSpan>? progress = null,
        CancellationToken cancel = default)
    {
        ArgumentNullException.ThrowIfNull(video);
        ArgumentNullException.ThrowIfNull(section);
        ArgumentNullException.ThrowIfNull(setup);
        ArgumentNullException.ThrowIfNull(layout);
        var size = new PixelSize(video.Width, video.Height);
        var enlarged = FindEnlargement(video, section, layout.UiScale, cancel);
        // The size the detectors see: the game's own.
        var game = enlarged is null ? size : new PixelSize(RecorderEnlargement.GameWidth, RecorderEnlargement.GameHeight);
        var clock = new VideoClock(began);
        var events = new EventBus(Inline.Instance);
        var fights = new List<SavedFight>();
        var (sawBossBar, sawDamage) = (false, false);
        using var bossBar = events.Subscribe<BossFightStarted>(_ => sawBossBar = true);
        BattleAnalysisRead? firstRead = null, lastRead = null;
        TimeSpan? lastMove = null;
        using var damage = events.Subscribe<BattleAnalysisRead>(read =>
        {
            sawDamage = true;
            firstRead ??= read;
            if (lastRead is not null && read.Duration > lastRead.Duration)
            {
                lastMove = read.Timestamp;
            }
            lastRead = read;
        });
        var boss = new BossFightTracker { EndAfter = endAfter };
        var pipeline = new DetectionPipeline(events);
        var load = Loader(setup, layout, boss).Load(game);
        if (load.Detectors.Count == 0)
        {
            throw new InvalidOperationException(load.Message);
        }
        pipeline.SetDetectors(load.Detectors, game);
        var recording = new FightRecording(
            events, clock, new FightSources(() => setup.Skills, () => setup.Buffs, () => setup.Features),
            fight => fights.Add(fight with { Character = setup.Character, Pictures = setup.PicturesIn(fight) }), () => shortest,
            notBefore: section.From > TimeSpan.Zero ? section.From : null);

        var bgra = new byte[size.Width * size.Height * CapturedFrame.BytesPerPixel];
        var luma = new byte[size.Width * size.Height];
        IReadOnlyList<ClientRect> whole = [new ClientRect(0, 0, size.Width, size.Height)];
        VideoPixels? pixels = null;
        var kind = (Bt601: false, Full: false);
        var nextTick = TimeSpan.Zero;
        if (!video.GoTo(section.From))
        {
            _ = video.GoTo(TimeSpan.Zero); // then the pictures up to the section are passed over
        }
        video.Read(picture =>
        {
            if (picture.Time < section.From)
            {
                return true;
            }
            if (!section.Holds(picture.Time))
            {
                return false;
            }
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
            foreach (var part in enlarged is null || regions is null ? regions ?? whole : [.. regions.Select(enlarged.Needed)])
            {
                pixels.Fill(picture.Data, picture.Stride, picture.Rows, picture.Left, picture.Top, size.Width, bgra, luma, part);
            }
            clock.Now = picture.Time;
            var frame = new CapturedFrame(size.Width, size.Height, size.Width * CapturedFrame.BytesPerPixel, bgra, picture.Time, regions, luma);
            pipeline.OnFrame(enlarged?.Restore(frame, regions) ?? frame);
            if (picture.Time >= nextTick)
            {
                nextTick = picture.Time + Tick;
                recording.Advance(picture.Time);
                progress?.Report(picture.Time);
            }
            return true;
        }, PerSecond, cancel);
        cancel.ThrowIfCancellationRequested();
        var going = boss.InFight ? boss.Missing < TimerStep : clock.Now - lastMove < RunSeenWithin / 2;
        var ended = fights.Count;
        recording.Stop();
        return new FightVideoResult(
            fights, sawBossBar, sawDamage,
            CutAtStart: section.From > TimeSpan.Zero && fights.Count > 0 && WasGoing(fights[0], fights[0].StartedUtc - began - section.From),
            CutAtEnd: section.To is not null && going && fights.Count > ended,
            NoIcons: setup.HasBuffs && load.Profile is null);

        bool WasGoing(SavedFight first, TimeSpan after) => first.Kind == FightKind.Boss
            ? after <= BossSeenWithin
            : after <= RunSeenWithin && firstRead is { } read && read.Timestamp - read.Duration < section.From - TimerStep;
    }

    private ProfileDetectorLoader Loader(FightVideoSetup setup, FightVideoLayout layout, BossFightTracker boss) => new(
        profiles, () => layout.UiScale, () => layout.Bar, () => setup.Quickslots, countdowns: () => setup.Countdowns,
        bossFight: boss, quickslotBar: new QuickslotBarTracker(), charges: () => setup.Charges,
        ownsChargeIcon: setup.OwnsCharge, fightReadings: () => true, usesIcons: setup.UsesIcons, character: () => setup.Character,
        ownIcons: setup.Icons);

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
