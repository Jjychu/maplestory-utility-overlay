using System.Diagnostics;
using MapleOverlay.Calibration;
using MapleOverlay.Calibration.Wizard;
using MapleOverlay.Core.Calibration;
using MapleOverlay.Core.Detection;
using MapleOverlay.Vision.BuffBar;
using CalibrationRect = MapleOverlay.Calibration.PixelRect;

namespace MapleOverlay.App.Pipeline;

/// <summary>A calibrated region in client-area pixels, for the debug view.</summary>
internal sealed record RegionBox(string Id, int X, int Y, int Width, int Height);

/// <summary>The detectors built for one client size, and what the debug view needs to describe them.</summary>
/// <param name="Detectors">Empty when there is no usable calibration.</param>
/// <param name="Profile">The profile used, e.g. <c>1280x720_default</c>; null when none.</param>
/// <param name="Regions">The profile's calibrated regions.</param>
/// <param name="Message">Why there are no detectors, or a short description.</param>
internal sealed record DetectorLoad(
    IReadOnlyList<IDetector> Detectors, string? Profile, IReadOnlyList<RegionBox> Regions, string Message)
{
    public static DetectorLoad None(string message) => new([], null, [], message);
}

/// <summary>Builds the detectors for a client size. Replaced by a fake in tests.</summary>
internal interface IDetectorLoader
{
    DetectorLoad Load(PixelSize clientSize);
}

/// <summary>Turns a calibration profile into detectors.</summary>
internal static class DetectorFactory
{
    /// <summary>
    /// The buff bar detector for <paramref name="profile"/>: the buff bar and optional favorites regions plus every
    /// template searched in them. Returns null if the profile has no buff bar region. Templates that list neither
    /// buff region (quickslot skills) are ignored by the detector itself.
    /// </summary>
    public static BuffBarDetector? CreateBuffBar(CalibrationProfile profile, BuffBarDetectorOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(profile);
        if (!profile.TryGetRegion(KnownRegions.BuffBar, out var bar))
        {
            return null;
        }
        BuffSearchRegion? favorites = profile.TryGetRegion(KnownRegions.BuffFavorites, out var fav) ? ToRegion(fav) : null;
        var templates = profile.Templates.Select(t =>
            BuffIconTemplate.FromBgra(t.Id, t.SearchRegionIds, t.Image.Width, t.Image.Height, t.Image.Pixels.Span));
        return new BuffBarDetector(
            profile.Key.ClientSize.Width, profile.Key.ClientSize.Height, ToRegion(bar), favorites, templates, options);
    }

    private static BuffSearchRegion ToRegion(CalibrationRect rect) => new(rect.X, rect.Y, rect.Width, rect.Height);
}

/// <summary>
/// Loads the saved calibration profile for the client size and the player's UI size (at 1280x720 any UI size
/// label counts, see <see cref="ProfileResolver"/>) and builds the detectors from it. With no usable profile it
/// returns no detectors, and the recalibration prompt asks the player to calibrate. T10's quickslot detector is
/// not registered here yet (T11 owns that).
/// </summary>
internal sealed class ProfileDetectorLoader(CalibrationProfileStore store, Func<string> uiScale) : IDetectorLoader
{
    public DetectorLoad Load(PixelSize clientSize)
    {
        try
        {
            var profile = ProfileResolver.Find(store, new ProfileKey(clientSize, uiScale()));
            if (profile is null)
            {
                return DetectorLoad.None($"No usable calibration for {clientSize}");
            }

            var regions = profile.Regions
                .Select(r => new RegionBox(r.Key, r.Value.X, r.Value.Y, r.Value.Width, r.Value.Height))
                .ToArray();
            var detectors = new List<IDetector>();
            if (DetectorFactory.CreateBuffBar(profile) is { } buffBar)
            {
                detectors.Add(buffBar);
            }
            return detectors.Count == 0
                ? new DetectorLoad([], profile.Key.FileName, regions, "The calibration has no buff bar region")
                : new DetectorLoad(detectors, profile.Key.FileName, regions, "Calibration loaded");
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            // A bad profile must never crash the app; the player is asked to recalibrate.
            Trace.TraceError($"Couldn't load the calibration for {clientSize}: {ex}");
            return DetectorLoad.None($"Couldn't load the calibration for {clientSize}");
        }
    }
}
