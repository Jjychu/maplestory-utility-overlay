using System.Diagnostics;
using MapleOverlay.Calibration;
using MapleOverlay.Calibration.Wizard;
using MapleOverlay.Core.Calibration;
using MapleOverlay.Core.Detection;
using MapleOverlay.Vision.BuffBar;
using MapleOverlay.Vision.Quickslot;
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

    /// <summary>
    /// The quickslot ready-flash watch config for <paramref name="profile"/>: one cell per template searched in the
    /// quickslot region whose box (<c>SourceRect</c>) lies inside that region (templates boxed elsewhere, e.g. from the
    /// Skills window, don't mark a cell and are skipped). Thresholds come from <paramref name="thresholds"/>. Frames of
    /// another size than the profile's are ignored by the detector. Empty when the profile has no quickslot region.
    /// </summary>
    public static QuickslotWatchConfig QuickslotConfig(CalibrationProfile profile, QuickslotThresholds? thresholds = null)
    {
        ArgumentNullException.ThrowIfNull(profile);
        thresholds ??= QuickslotThresholds.Default;
        if (!profile.TryGetRegion(KnownRegions.Quickslots, out var region))
        {
            return QuickslotWatchConfig.Empty;
        }
        var cells = new List<WatchedQuickslotCell>();
        foreach (var template in profile.Templates)
        {
            if (!template.SearchRegionIds.Contains(KnownRegions.Quickslots))
            {
                continue;
            }
            if (!region.Contains(template.SourceRect) || !template.SourceRect.FitsInside(profile.Key.ClientSize))
            {
                Trace.TraceWarning($"Quickslot skill '{template.Id}' wasn't boxed inside the quickslots, so it isn't watched.");
                continue;
            }
            var box = new QuickslotBox(template.SourceRect.X, template.SourceRect.Y, template.SourceRect.Width, template.SourceRect.Height);
            var threshold = thresholds.For(profile.Key.FileName, template.Id);
            var effective = thresholds.ValidOverride ?? threshold ?? QuickslotWatchConfig.DefaultReadyThreshold;
            cells.Add(new WatchedQuickslotCell(template.Id, box, threshold, ReadyLevelOf(template, effective)));
        }
        return new QuickslotWatchConfig(
            cells,
            thresholds.ValidOverride,
            expectedFrameWidth: profile.Key.ClientSize.Width,
            expectedFrameHeight: profile.Key.ClientSize.Height,
            usedDropShare: thresholds.ValidUsedDropShare,
            usedFrames: thresholds.ValidUsedFrames);
    }

    /// <summary>The quickslot ready-flash detector for <paramref name="profile"/>, or null when it watches no cell.</summary>
    public static QuickslotReadyFlashDetector? CreateQuickslot(CalibrationProfile profile, QuickslotThresholds? thresholds = null)
    {
        var config = QuickslotConfig(profile, thresholds);
        return config.Cells.Count == 0 ? null : new QuickslotReadyFlashDetector(new QuickslotWatchSource(config));
    }

    /// <summary>
    /// The cell's ready level measured on its calibration template (the cell boxed while ready), so the detector can
    /// see a use from the moment of the ready flash. Only when the template is exactly the cell's size (a freely drawn,
    /// resampled box isn't the cell pixel for pixel); null when it isn't or doesn't look like an icon at rest.
    /// </summary>
    internal static double? ReadyLevelOf(IconTemplate template, double readyThreshold)
    {
        if (template.Image.Width != template.SourceRect.Width || template.Image.Height != template.SourceRect.Height)
        {
            return null;
        }
        return QuickslotBrightness.ReadyLevelOfTemplate(
            template.Image.Pixels.Span, template.Image.Width, template.Image.Height,
            readyThreshold - QuickslotWatchConfig.DefaultRearmMargin);
    }

    private static BuffSearchRegion ToRegion(CalibrationRect rect) => new(rect.X, rect.Y, rect.Width, rect.Height);
}

/// <summary>
/// Loads the saved calibration profile for the client size and the player's UI size (at 1280x720 any UI size
/// label counts, see <see cref="ProfileResolver"/>) and builds the detectors from it. With no usable profile it
/// returns no detectors, and the recalibration prompt asks the player to calibrate. Builds the buff bar detector
/// and, when the profile has quickslot skill cells, the quickslot ready-flash detector (thresholds from
/// <see cref="QuickslotThresholds"/> in the store's folder, read on every load).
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
            if (DetectorFactory.CreateQuickslot(profile, QuickslotThresholds.Load(store.RootDirectory)) is { } quickslot)
            {
                detectors.Add(quickslot);
            }
            return detectors.Count == 0
                ? new DetectorLoad([], profile.Key.FileName, regions, "The calibration has no buff bar region or quickslot skills")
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
