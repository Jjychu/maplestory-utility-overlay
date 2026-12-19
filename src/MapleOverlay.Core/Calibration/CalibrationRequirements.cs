namespace MapleOverlay.Core.Calibration;

/// <summary>Well-known ids for the shared screen regions. Features may declare their own ids too.</summary>
public static class KnownRegions
{
    public const string BuffBar = "buff-bar";
    public const string BuffFavorites = "buff-favorites";
    public const string Quickslots = "quickslots";

    /// <summary>A tight box around all quickslot cells, for sizes where the computed grid doesn't line up.</summary>
    public const string QuickslotGrid = "quickslot-grid";
    public const string BossHpBar = "boss-hp-bar";
}

/// <summary>Well-known ids for icon templates that more than one project has to agree on.</summary>
public static class KnownIcons
{
    /// <summary>The boss bind icon under the boss HP bar. It has no search region (the detector works out its own box), but scales with the UI like a buff icon.</summary>
    public const string BossBind = "boss-bind";
}

/// <summary>A screen region the player must box during calibration.</summary>
/// <param name="RegionId">e.g. <see cref="KnownRegions.BuffBar"/>.</param>
/// <param name="DisplayName">Shown in the calibration wizard.</param>
/// <param name="IsOptional">True if the player may skip it (e.g. buff favorites, for players who don't use it).</param>
public sealed record RegionRequirement(string RegionId, string DisplayName, bool IsOptional = false);

/// <summary>An icon the player must box during calibration, captured as a template.</summary>
/// <param name="IconId">Template id, also used as the buff/skill id in events, e.g. <c>fatal</c>.</param>
/// <param name="DisplayName">Shown in the calibration wizard.</param>
/// <param name="SearchRegionIds">Regions the icon is searched in; each must be declared in the same requirements.</param>
/// <param name="Hint">Extra words for the wizard's one-line instruction, or null.</param>
/// <param name="Tips">Extra advice the wizard shows on request, or null.</param>
/// <param name="Anywhere">
/// A picture that is only shown, never searched for: it may be boxed anywhere on the screen, so it needs no search
/// region (and recording keeps the whole screen).
/// </param>
/// <param name="IsOptional">
/// True if the player may skip it: a missing one is never a reason to ask for calibration (e.g. a picture only shown
/// in a banner, which falls back to text without it).
/// </param>
public sealed record IconRequirement(
    string IconId, string DisplayName, IReadOnlyList<string> SearchRegionIds, string? Hint = null, string? Tips = null,
    bool Anywhere = false, bool IsOptional = false);

/// <summary>
/// What a module or detector needs from calibration. The wizard (T12) builds its steps from the
/// requirements of enabled modules, so new features never edit the wizard.
/// </summary>
public sealed class CalibrationRequirements
{
    public CalibrationRequirements(IEnumerable<RegionRequirement> regions, IEnumerable<IconRequirement> icons)
    {
        ArgumentNullException.ThrowIfNull(regions);
        ArgumentNullException.ThrowIfNull(icons);
        Regions = [.. regions];
        Icons = [.. icons];

        var regionIds = new HashSet<string>(StringComparer.Ordinal);
        foreach (var region in Regions)
        {
            if (string.IsNullOrWhiteSpace(region.RegionId))
            {
                throw new ArgumentException("Region id must not be empty.", nameof(regions));
            }
            if (!regionIds.Add(region.RegionId))
            {
                throw new ArgumentException($"Region '{region.RegionId}' is declared twice.", nameof(regions));
            }
        }

        var iconIds = new HashSet<string>(StringComparer.Ordinal);
        foreach (var icon in Icons)
        {
            if (string.IsNullOrWhiteSpace(icon.IconId))
            {
                throw new ArgumentException("Icon id must not be empty.", nameof(icons));
            }
            if (!iconIds.Add(icon.IconId))
            {
                throw new ArgumentException($"Icon '{icon.IconId}' is declared twice.", nameof(icons));
            }
            if (icon.SearchRegionIds is null || (icon.SearchRegionIds.Count == 0 && !icon.Anywhere))
            {
                throw new ArgumentException($"Icon '{icon.IconId}' must name at least one search region.", nameof(icons));
            }
            foreach (var regionId in icon.SearchRegionIds)
            {
                if (!regionIds.Contains(regionId))
                {
                    throw new ArgumentException(
                        $"Icon '{icon.IconId}' is searched in region '{regionId}', which is not declared.", nameof(icons));
                }
            }
        }
    }

    /// <summary>Needs nothing calibrated.</summary>
    public static CalibrationRequirements None { get; } = new([], []);

    public IReadOnlyList<RegionRequirement> Regions { get; }

    public IReadOnlyList<IconRequirement> Icons { get; }
}
