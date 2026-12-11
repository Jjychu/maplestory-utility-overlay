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

/// <param name="Profile">The profile to use when <see cref="Status"/> is <see cref="CalibrationStatus.Ready"/> or <see cref="CalibrationStatus.Incomplete"/>.</param>
public sealed record CalibrationCheck(
    CalibrationStatus Status,
    CalibrationReason Reason,
    ProfileKey Key,
    CalibrationProfile? Profile,
    CalibrationGaps? Gaps)
{
    public bool NeedsCalibration => Status != CalibrationStatus.Ready;
}

/// <summary>Finds the saved profile for the current client size and UI size, and says whether calibration is needed.</summary>
public static class ProfileResolver
{
    /// <summary>The UI size labels the game offers.</summary>
    public static readonly IReadOnlyList<string> UiScales = ["default", "default-filtered", "ideal"];

    /// <summary>At this client size all three UI sizes render identically (confirmed in game), so they share a profile.</summary>
    public static readonly PixelSize IdenticalUiScalesSize = new(1280, 720);

    /// <summary>
    /// Looks up the profile for <paramref name="clientSize"/> and <paramref name="uiScale"/>. At 1280x720 a profile saved
    /// under any UI size label counts, so switching between the three never asks to recalibrate.
    /// </summary>
    public static CalibrationCheck Resolve(
        CalibrationProfileStore store, PixelSize clientSize, string uiScale, CalibrationRequirements requirements)
    {
        ArgumentNullException.ThrowIfNull(store);
        ArgumentNullException.ThrowIfNull(requirements);
        var key = new ProfileKey(clientSize, uiScale);

        var (profile, corrupt) = TryFind(store, key);
        if (profile is null)
        {
            var reason = corrupt ? CalibrationReason.Corrupt
                : store.ListKeys().Count == 0 ? CalibrationReason.FirstTime
                : store.KeysForClientSize(clientSize).Count > 0 ? CalibrationReason.UiScaleChanged
                : CalibrationReason.ResolutionChanged;
            return new CalibrationCheck(CalibrationStatus.NoProfile, reason, key, null, null);
        }

        var gaps = profile.FindGaps(requirements);
        return gaps.IsComplete
            ? new CalibrationCheck(CalibrationStatus.Ready, CalibrationReason.None, key, profile, gaps)
            : new CalibrationCheck(CalibrationStatus.Incomplete, CalibrationReason.MissingItems, key, profile, gaps);
    }

    /// <summary>The saved profile that applies to <paramref name="key"/>, or null.</summary>
    public static CalibrationProfile? Find(CalibrationProfileStore store, ProfileKey key) => TryFind(store, key).Profile;

    private static (CalibrationProfile? Profile, bool Corrupt) TryFind(CalibrationProfileStore store, ProfileKey key)
    {
        var candidates = new List<ProfileKey> { key };
        if (key.ClientSize == IdenticalUiScalesSize)
        {
            candidates.AddRange(UiScales.Where(s => s != key.UiScale).Select(s => new ProfileKey(key.ClientSize, s)));
        }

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
