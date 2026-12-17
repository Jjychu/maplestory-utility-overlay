using MapleOverlay.Core;
using MapleOverlay.Core.Calibration;

namespace MapleOverlay.Calibration;

/// <summary>
/// Combines what enabled modules (and detectors) need from calibration into one set, so the wizard asks
/// for each region and icon once.
/// </summary>
public static class CalibrationRequirementsCollector
{
    /// <summary>Merges the requirements of <paramref name="enabledModules"/>; pass only modules the player enabled.</summary>
    public static CalibrationRequirements Collect(IEnumerable<IFeatureModule> enabledModules)
    {
        ArgumentNullException.ThrowIfNull(enabledModules);
        return Merge(enabledModules.Select(m => m.CalibrationRequirements));
    }

    /// <summary>
    /// Merges requirement sets, keeping first-seen order. A region shared by several sets is required if
    /// any of them requires it (optional only if all say optional); its display name comes from the first.
    /// An icon shared by several sets is searched in the union of their regions, and is optional only if all say so.
    /// </summary>
    public static CalibrationRequirements Merge(IEnumerable<CalibrationRequirements> requirements)
    {
        ArgumentNullException.ThrowIfNull(requirements);

        var regions = new List<RegionRequirement>();
        var regionIndex = new Dictionary<string, int>(StringComparer.Ordinal);
        var icons = new List<(IconRequirement Icon, List<string> Regions)>();
        var iconIndex = new Dictionary<string, int>(StringComparer.Ordinal);

        foreach (var set in requirements)
        {
            if (set is null)
            {
                continue;
            }
            foreach (var region in set.Regions)
            {
                if (regionIndex.TryGetValue(region.RegionId, out var i))
                {
                    if (regions[i].IsOptional && !region.IsOptional)
                    {
                        regions[i] = regions[i] with { IsOptional = false };
                    }
                }
                else
                {
                    regionIndex.Add(region.RegionId, regions.Count);
                    regions.Add(region);
                }
            }
            foreach (var icon in set.Icons)
            {
                if (iconIndex.TryGetValue(icon.IconId, out var i))
                {
                    if (icons[i].Icon.IsOptional && !icon.IsOptional)
                    {
                        icons[i] = (icons[i].Icon with { IsOptional = false }, icons[i].Regions);
                    }
                    var merged = icons[i].Regions;
                    merged.AddRange(icon.SearchRegionIds.Where(r => !merged.Contains(r)));
                }
                else
                {
                    iconIndex.Add(icon.IconId, icons.Count);
                    icons.Add((icon, [.. icon.SearchRegionIds.Distinct(StringComparer.Ordinal)]));
                }
            }
        }

        return new CalibrationRequirements(
            regions,
            icons.Select(entry => entry.Icon with { SearchRegionIds = entry.Regions }));
    }
}
