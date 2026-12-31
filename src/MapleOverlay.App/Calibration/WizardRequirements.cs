using MapleOverlay.Calibration;
using MapleOverlay.Calibration.Wizard;
using MapleOverlay.Core;
using MapleOverlay.Core.Calibration;

namespace MapleOverlay.App.Calibration;

/// <summary>What the wizard offers, from the features' needs.</summary>
internal static class WizardRequirements
{
    /// <summary>
    /// The enabled features' needs, plus the icons and areas of the features that are off, labelled as such and optional,
    /// so a feature can be calibrated before it is switched on. <paramref name="requestedIconId"/> is the icon a calibrate
    /// button asked for: it gets a step even when nothing uses it now (a switched-off item of a feature).
    /// </summary>
    public static CalibrationRequirements For(
        IReadOnlyList<IFeatureModule> modules, Func<string, bool> isEnabled, string? requestedIconId = null)
    {
        var enabled = CalibrationRequirementsCollector.Collect(modules.Where(m => isEnabled(m.Id)));
        var everything = CalibrationRequirementsCollector.Collect(modules);
        var enabledRegions = enabled.Regions.Select(r => r.RegionId).ToHashSet(StringComparer.Ordinal);
        var enabledIcons = enabled.Icons.Select(i => i.IconId).ToHashSet(StringComparer.Ordinal);
        var offered = new CalibrationRequirements(
            everything.Regions.Select(r => enabledRegions.Contains(r.RegionId) ? r : r with { IsOptional = true }),
            everything.Icons.Select(i => enabledIcons.Contains(i.IconId) ? i : Off(i)));
        if (requestedIconId is null || offered.Icons.Any(i => i.IconId == requestedIconId))
        {
            return offered;
        }
        foreach (var module in modules)
        {
            var all = module.RequestableCalibration;
            if (all.Icons.FirstOrDefault(i => i.IconId == requestedIconId) is not { } icon)
            {
                continue;
            }
            var on = isEnabled(module.Id);
            var regions = all.Regions
                .Where(r => icon.SearchRegionIds.Contains(r.RegionId) && offered.Regions.All(o => o.RegionId != r.RegionId))
                .Select(r => on ? r : r with { IsOptional = true });
            return new CalibrationRequirements(
                [.. offered.Regions, .. regions], [.. offered.Icons, on ? icon : Off(icon)]);
        }
        return offered;
    }

    private static IconRequirement Off(IconRequirement icon) =>
        icon with { DisplayName = icon.DisplayName + CalibrationSession.FeatureOffLabel, IsOptional = true };
}
