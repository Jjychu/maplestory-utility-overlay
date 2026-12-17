using MapleOverlay.Core.Calibration;

namespace MapleOverlay.Calibration.Wizard;

public enum CalibrationStatus
{
    /// <summary>A saved profile covers everything the enabled modules need.</summary>
    Ready,

    /// <summary>There is no usable profile for this resolution and UI size.</summary>
    NoProfile,

    /// <summary>There is a profile but it lacks something the enabled modules now need.</summary>
    Incomplete,
}

/// <summary>Why calibration is needed; used to word the prompt.</summary>
public enum CalibrationReason
{
    None,

    /// <summary>No profile has ever been saved.</summary>
    FirstTime,

    /// <summary>Profiles exist, but none for this client size.</summary>
    ResolutionChanged,

    /// <summary>A profile exists for this client size, but for another UI size.</summary>
    UiScaleChanged,

    /// <summary>The saved profile for this resolution can't be read.</summary>
    Corrupt,

    /// <summary>A module was enabled (or updated) and needs boxes the profile doesn't have.</summary>
    MissingItems,
}

/// <param name="Profile">The profile to use when <see cref="Status"/> is <see cref="CalibrationStatus.Ready"/> or <see cref="CalibrationStatus.Incomplete"/>; it includes icons scaled from other sizes (see <see cref="TemplateScaling"/>), so don't save it.</param>
/// <param name="Scaled">The icons in <paramref name="Profile"/> that were scaled from another size's calibration.</param>
public sealed record CalibrationCheck(
    CalibrationStatus Status,
    CalibrationReason Reason,
    ProfileKey Key,
    CalibrationProfile? Profile,
    CalibrationGaps? Gaps,
    IReadOnlyList<ScaledIcon>? Scaled = null)
{
    public bool NeedsCalibration => Status != CalibrationStatus.Ready;
}

/// <summary>Finds the saved profile for the current client size and UI size, and says whether calibration is needed.</summary>
public static class ProfileResolver
{
    /// <summary>
    /// The UI sizes the player chooses between. <c>default</c> covers the game's "Default ratio" with and without the
    /// filter: they are the same size and in the same place.
    /// </summary>
    public static readonly IReadOnlyList<string> UiScales = ["default", "ideal"];

    // The filtered option's own label, from before the two were merged; saved settings and profiles may still use it.
    private const string OldFiltered = "default-filtered";

    /// <summary>The label to use for a saved UI size: the old filtered one reads as <c>default</c>, unknown ones too.</summary>
    public static string Normalize(string? uiScale) => uiScale is not null && UiScales.Contains(uiScale) ? uiScale : UiScales[0];

    /// <summary>At this client size all the game's UI sizes render identically (confirmed in game), so they share a profile.</summary>
    public static readonly PixelSize IdenticalUiScalesSize = new(1280, 720);

    /// <summary>
    /// Looks up the profile for <paramref name="clientSize"/> and <paramref name="uiScale"/>. At 1280x720 a profile saved
    /// under any UI size label counts, so switching between them never asks to recalibrate. A profile saved as <c>default-filtered</c> counts as <c>default</c>.
    /// </summary>
    public static CalibrationCheck Resolve(
        CalibrationProfileStore store, PixelSize clientSize, string uiScale, CalibrationRequirements requirements)
    {
        ArgumentNullException.ThrowIfNull(store);
        ArgumentNullException.ThrowIfNull(requirements);
        var key = new ProfileKey(clientSize, uiScale);

        var (found, corrupt) = TryFind(store, key);
        if (found is null)
        {
            var reason = corrupt ? CalibrationReason.Corrupt
                : store.ListKeys().Count == 0 ? CalibrationReason.FirstTime
                : store.KeysForClientSize(clientSize).Count > 0 ? CalibrationReason.UiScaleChanged
                : CalibrationReason.ResolutionChanged;
            return new CalibrationCheck(CalibrationStatus.NoProfile, reason, key, null, null);
        }

        // Icons the player calibrated at another size count as present here, scaled to this size.
        var completed = Complete(store, found);
        var gaps = completed.Profile.FindGaps(requirements);
        return gaps.IsComplete
            ? new CalibrationCheck(CalibrationStatus.Ready, CalibrationReason.None, key, completed.Profile, gaps, completed.Scaled)
            : new CalibrationCheck(CalibrationStatus.Incomplete, CalibrationReason.MissingItems, key, completed.Profile, gaps, completed.Scaled);
    }

    /// <summary>The saved profile that applies to <paramref name="key"/>, or null.</summary>
    public static CalibrationProfile? Find(CalibrationProfileStore store, ProfileKey key) => TryFind(store, key).Profile;

    /// <summary>
    /// <see cref="Find"/>, plus the icons that profile lacks scaled from the player's other calibrations
    /// (<see cref="TemplateScaling.Complete"/>). For detection and for reading icons; the wizard keeps using <see cref="Find"/>,
    /// so a scaled icon is never saved as if it had been calibrated. Remembered until a profile on disk changes.
    /// </summary>
    public static CompletedProfile? FindCompleted(CalibrationProfileStore store, ProfileKey key) =>
        TryFind(store, key).Profile is { } profile ? Complete(store, profile) : null;

    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<CalibrationProfileStore, CompletionCache> Caches = [];

    private static CompletedProfile Complete(CalibrationProfileStore store, CalibrationProfile profile)
    {
        var cache = Caches.GetValue(store, _ => new CompletionCache());
        var stamp = Stamp(store);
        lock (cache)
        {
            if (cache.Stamp != stamp)
            {
                cache.Stamp = stamp;
                cache.Completed.Clear();
            }
            if (cache.Completed.TryGetValue(profile.Key.FileName, out var cached))
            {
                return cached;
            }
        }

        var others = LoadOthers(store, profile.Key.FileName);
        var completed = TemplateScaling.Complete(profile, others);
        lock (cache)
        {
            if (cache.Stamp == stamp)
            {
                cache.Completed[profile.Key.FileName] = completed;
            }
        }
        return completed;
    }

    /// <summary>
    /// The buff icons the player's other calibrations could provide at <paramref name="key"/>, scaled
    /// (<see cref="TemplateScaling.Available"/>), whether or not that size has a profile yet. For the wizard.
    /// </summary>
    public static IReadOnlyList<ScaledIcon> ScalableIcons(CalibrationProfileStore store, ProfileKey key) =>
        TemplateScaling.Available(key, LoadOthers(store, key.FileName));

    /// <summary>
    /// The icon <paramref name="iconId"/> scaled to <paramref name="key"/> from the player's other calibrations
    /// (<see cref="TemplateScaling.ScaleTo"/>), also where that size has no profile yet; null if none has it. For showing the
    /// icon (the Fatal page and widget); detection still needs the size's regions.
    /// </summary>
    public static IconTemplate? ScaledIcon(CalibrationProfileStore store, ProfileKey key, string iconId) =>
        TemplateScaling.ScaleTo(key, iconId, LoadOthers(store, key.FileName));

    private static List<CalibrationProfile> LoadOthers(CalibrationProfileStore store, string exceptFileName)
    {
        var others = new List<CalibrationProfile>();
        foreach (var other in store.ListKeys().Where(k => k.FileName != exceptFileName))
        {
            try
            {
                if (store.Load(other) is { } loaded)
                {
                    others.Add(loaded);
                }
            }
            catch (CalibrationProfileException)
            {
                // An unreadable calibration just isn't a source.
            }
        }
        return others;
    }

    /// <summary>Changes whenever a saved profile is added, replaced or deleted.</summary>
    private static string Stamp(CalibrationProfileStore store) => string.Join(';', store.ListKeys().Select(k =>
        k.FileName + "@" + File.GetLastWriteTimeUtc(Path.Combine(store.DirectoryFor(k), CalibrationProfileFiles.ProfileFileName)).Ticks));

    private sealed class CompletionCache
    {
        public string Stamp { get; set; } = "";

        public Dictionary<string, CompletedProfile> Completed { get; } = [];
    }

    private static (CalibrationProfile? Profile, bool Corrupt) TryFind(CalibrationProfileStore store, ProfileKey key)
    {
        var candidates = new List<ProfileKey> { key };
        string[] others = !UiLayout.UiScalesDiffer(key.ClientSize) ? [.. UiScales, OldFiltered]
            : key.UiScale == UiScales[0] ? [OldFiltered]
            : [];
        candidates.AddRange(others.Where(s => s != key.UiScale).Select(s => new ProfileKey(key.ClientSize, s)));

        var corrupt = false;
        foreach (var candidate in candidates)
        {
            try
            {
                if (store.Load(candidate) is { } profile)
                {
                    return (profile, false);
                }
            }
            catch (CalibrationProfileException)
            {
                corrupt = true;
            }
        }
        return (null, corrupt);
    }
}
