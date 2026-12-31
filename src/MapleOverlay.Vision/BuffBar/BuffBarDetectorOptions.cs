using MapleOverlay.Core.Detection;

namespace MapleOverlay.Vision.BuffBar;

/// <summary>Tuning for <see cref="BuffBarDetector"/>. The defaults were measured on the golden screenshots.</summary>
public sealed record BuffBarDetectorOptions
{
    /// <summary>
    /// Match score (zero-mean normalized cross-correlation of grayscale pixels, -1 to 1) a buff that isn't
    /// showing needs to count as appeared. On the golden screenshots the best place in a region without
    /// the icon scores at most about 0.5, a fresh icon 0.98-1.0, the part-darkened Fatal icon 0.93 and an
    /// icon with a quarter covered 0.72-0.91.
    /// </summary>
    public float AppearThreshold { get; init; } = 0.75f;

    /// <summary>
    /// Lower score that keeps a buff that is already showing counted as present (hysteresis), so an icon
    /// that is darkening (Fatal) or partly covered doesn't flicker. Must not exceed <see cref="AppearThreshold"/>.
    /// </summary>
    public float StayThreshold { get; init; } = 0.6f;

    /// <summary>The icons, by template id, whose matches are sent as <c>BuffIconPictured</c>. Null pictures none.</summary>
    public Func<string, bool>? Pictured { get; init; }

    /// <summary>Consecutive frames with a match before <c>BuffAppeared</c> is published (stamped with the first one).</summary>
    public int FramesToAppear { get; init; } = 1;

    /// <summary>
    /// Consecutive frames without a match before <c>BuffDisappeared</c> is published (stamped with the first
    /// missed frame), so a single missed frame doesn't flicker.
    /// </summary>
    public int FramesToDisappear { get; init; } = 3;

    /// <summary>
    /// Consecutive frames an icon's countdown must read the same before <c>BuffTimerRead</c> is published
    /// (stamped with the first of them). At 15 fps a value stays on screen for about 15 frames.
    /// </summary>
    public int FramesToConfirmCountdown { get; init; } = 2;

    /// <summary>
    /// A buff that isn't showing is searched for in the whole region only on every this-many-th frame (each
    /// buff on its own turn, so the work is spread). Looking for something that isn't there is by far the
    /// costliest part of a frame; once it is found it is followed at its place on every frame. 1 searches on
    /// every frame; a buff then appears up to this many frames later minus one.
    /// </summary>
    public int AbsentSearchEveryFrames { get; init; } = 1;

    /// <summary>
    /// <see cref="AbsentSearchEveryFrames"/> for single icons, by template id, e.g. a buff whose first sighting starts a
    /// timer (Fatal) searched for more often than the rest. Icons not listed use <see cref="AbsentSearchEveryFrames"/>.
    /// </summary>
    public IReadOnlyDictionary<string, int> AbsentSearchEveryFramesById { get; init; } = new Dictionary<string, int>();

    /// <summary>
    /// The app's read rate. <see cref="FramesToDisappear"/> and the search intervals are counts tuned at 15 fps for a span of
    /// time (an icon blinking out of the match; a search throttle that spares CPU), so they are scaled to this rate. Null
    /// counts them as they are. <see cref="FramesToAppear"/> and <see cref="FramesToConfirmCountdown"/> stay in frames.
    /// </summary>
    public ReadRate? Rate { get; init; }

    /// <summary>
    /// The player's own search interval for an icon, as frames at 15 fps (a time: 15 divided by the searches a second),
    /// read at every frame so a change applies at once. Null, or null for an icon, uses the counts above.
    /// </summary>
    public Func<string, double?>? SearchEveryFramesAt15 { get; init; }

    /// <summary>The player's own wait before an icon counts as gone, as frames at 15 fps; read at every frame. Null uses <see cref="FramesToDisappear"/>.</summary>
    public Func<double?>? DisappearFramesAt15 { get; init; }

    /// <summary>The search interval of the icon with this template id, in frames at the current rate.</summary>
    internal int AbsentSearchEveryFramesFor(string id) =>
        ReadRate.Scale(Rate, SearchEveryFramesAt15?.Invoke(id)
            ?? (AbsentSearchEveryFramesById.TryGetValue(id, out var every) ? every : AbsentSearchEveryFrames));

    /// <summary><see cref="FramesToDisappear"/> in frames at the current rate.</summary>
    internal int FramesToDisappearNow => ReadRate.Scale(Rate, DisappearFramesAt15?.Invoke() ?? FramesToDisappear);

    internal void Validate()
    {
        if (!(AppearThreshold is > 0 and <= 1))
        {
            throw new ArgumentOutOfRangeException(nameof(AppearThreshold), AppearThreshold, "Must be in (0, 1].");
        }
        if (!(StayThreshold > 0 && StayThreshold <= AppearThreshold))
        {
            throw new ArgumentOutOfRangeException(nameof(StayThreshold), StayThreshold, "Must be in (0, AppearThreshold].");
        }
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(FramesToAppear, nameof(FramesToAppear));
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(FramesToDisappear, nameof(FramesToDisappear));
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(FramesToConfirmCountdown, nameof(FramesToConfirmCountdown));
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(AbsentSearchEveryFrames, nameof(AbsentSearchEveryFrames));
        ArgumentNullException.ThrowIfNull(AbsentSearchEveryFramesById, nameof(AbsentSearchEveryFramesById));
        foreach (var (id, every) in AbsentSearchEveryFramesById)
        {
            ArgumentOutOfRangeException.ThrowIfNegativeOrZero(every, $"{nameof(AbsentSearchEveryFramesById)}[{id}]");
        }
    }
}
