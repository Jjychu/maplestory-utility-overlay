using MapleOverlay.Core.Calibration;

namespace MapleOverlay.Calibration;

/// <summary>
/// Everything calibration captured for one resolution + UI scale: the screen regions the player boxed
/// (keyed by region id, e.g. <see cref="KnownRegions.BuffBar"/>), the icon size, and the icon templates.
/// All rectangles are relative to the game's client area. Immutable and always valid once constructed.
/// </summary>
public sealed class CalibrationProfile
{
    private readonly Dictionary<string, PixelRect> _regions;
    private readonly Dictionary<string, IconTemplate> _templatesById;

    public CalibrationProfile(
        ProfileKey key,
        PixelSize iconSize,
        IReadOnlyDictionary<string, PixelRect> regions,
        IEnumerable<IconTemplate> templates)
    {
        ArgumentNullException.ThrowIfNull(key);
        ArgumentNullException.ThrowIfNull(regions);
        ArgumentNullException.ThrowIfNull(templates);
        if (!iconSize.IsPositive)
        {
            throw new CalibrationProfileException($"Icon size {iconSize} must be positive.");
        }

        _regions = new Dictionary<string, PixelRect>(StringComparer.Ordinal);
        foreach (var (regionId, rect) in regions)
        {
            if (string.IsNullOrWhiteSpace(regionId))
            {
                throw new CalibrationProfileException("Region id must not be empty.");
            }
            if (!rect.FitsInside(key.ClientSize))
            {
                throw new CalibrationProfileException(
                    $"Region '{regionId}' {rect} must have a positive size and lie inside the {key.ClientSize} client area.");
            }
            _regions.Add(regionId, rect);
        }

        Templates = [.. templates];
        _templatesById = new Dictionary<string, IconTemplate>(StringComparer.Ordinal);
        foreach (var template in Templates)
        {
            ArgumentNullException.ThrowIfNull(template, nameof(templates));
            if (!_templatesById.TryAdd(template.Id, template))
            {
                throw new CalibrationProfileException($"Template '{template.Id}' is listed twice.");
            }
            if (!template.SourceRect.FitsInside(key.ClientSize))
            {
                throw new CalibrationProfileException(
                    $"Template '{template.Id}' source {template.SourceRect} must lie inside the {key.ClientSize} client area.");
            }
            foreach (var regionId in template.SearchRegionIds)
            {
                if (!_regions.ContainsKey(regionId))
                {
                    throw new CalibrationProfileException(
                        $"Template '{template.Id}' is searched in region '{regionId}', which the profile doesn't have.");
                }
            }
        }

        Key = key;
        IconSize = iconSize;
    }

    public ProfileKey Key { get; }

    /// <summary>Size of one buff/quickslot icon, from the icon-size box.</summary>
    public PixelSize IconSize { get; }

    /// <summary>Calibrated regions by id. Optional regions the player skipped are absent.</summary>
    public IReadOnlyDictionary<string, PixelRect> Regions => _regions;

    public IReadOnlyList<IconTemplate> Templates { get; }

    public bool TryGetRegion(string regionId, out PixelRect rect) => _regions.TryGetValue(regionId, out rect);

    public IconTemplate? FindTemplate(string iconId) => _templatesById.GetValueOrDefault(iconId);

    /// <summary>
    /// What <paramref name="requirements"/> asks for that this profile lacks: required regions and icons.
    /// Skipped optional regions and icons are not gaps.
    /// </summary>
    public CalibrationGaps FindGaps(CalibrationRequirements requirements)
    {
        ArgumentNullException.ThrowIfNull(requirements);
        var missingRegions = requirements.Regions
            .Where(r => !r.IsOptional && !_regions.ContainsKey(r.RegionId))
            .ToArray();
        var missingIcons = requirements.Icons
            .Where(i => !i.IsOptional && !_templatesById.ContainsKey(i.IconId))
            .ToArray();
        return new CalibrationGaps(missingRegions, missingIcons);
    }
}

/// <summary>Required regions and icons a profile is missing; see <see cref="CalibrationProfile.FindGaps"/>.</summary>
public sealed record CalibrationGaps(IReadOnlyList<RegionRequirement> MissingRegions, IReadOnlyList<IconRequirement> MissingIcons)
{
    /// <summary>True if the profile covers every requirement.</summary>
    public bool IsComplete => MissingRegions.Count == 0 && MissingIcons.Count == 0;
}
