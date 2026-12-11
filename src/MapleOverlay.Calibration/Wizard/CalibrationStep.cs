using MapleOverlay.Core.Calibration;

namespace MapleOverlay.Calibration.Wizard;

public enum CalibrationStepKind
{
    /// <summary>Box a screen region (buff bar, quickslots, ...).</summary>
    Region,

    /// <summary>Box one buff/quickslot icon to measure the icon size.</summary>
    IconSize,

    /// <summary>Box one icon to capture as a template.</summary>
    Icon,
}

/// <summary>One screen of the calibration wizard: a box the player draws.</summary>
/// <param name="Id">The region id, the icon id, or <see cref="CalibrationSteps.IconSizeId"/>.</param>
/// <param name="SearchRegionIds">For icon steps, the regions the icon is searched in.</param>
public sealed record CalibrationStep(
    CalibrationStepKind Kind,
    string Id,
    string Title,
    string Instructions,
    bool IsOptional,
    IReadOnlyList<string> SearchRegionIds);

/// <summary>Builds the wizard's steps from what enabled modules require.</summary>
public static class CalibrationSteps
{
    public const string IconSizeId = "icon-size";

    /// <summary>Text shown on every icon step: templates must come from an icon in its normal, fresh state.</summary>
    public const string FreshIconAdvice =
        "Use a fresh, undarkened icon: one that has just appeared or is in its normal ready state, "
        + "not partway through darkening and not on cooldown. If it isn't visible in this screenshot, "
        + "cancel, make it appear in the game, and capture again.";

    /// <summary>Shown on the icon-size step: how to measure one icon exactly.</summary>
    public const string IconSizeAdvice =
        "Measure one single buff icon exactly (a quickslot icon is the same size). Draw a box around it, zoom in with the "
        + "magnifier, then nudge each edge with the arrow keys (Shift = 5 px; choose the edge under \"Arrow keys move\") "
        + "until the box sits on the icon's outer edge, no more and no less. Or type the size. Icons are square, so keep "
        + "\"Keep square\" on. The width and height become the icon size for every icon.";

    /// <summary>Shown on icon steps that use the fixed-size box.</summary>
    public const string FixedBoxAdvice =
        "The box is exactly the icon size. Click to place it, then drag it or use the arrow keys (Shift = 5 px) while "
        + "watching the magnifier, until it is centered on the icon and none of the neighbouring icon shows.";

    /// <summary>Shown on the Fatal step: the box must not catch the neighbour.</summary>
    public const string FatalCenterHint =
        "The Fatal widget shows exactly what is in the box, so center it on the icon: no part of the icon next to it "
        + "may show, and none of Fatal's own edge may be cut off.";

    /// <summary>Shown when an icon step is switched to free drawing.</summary>
    public const string FreeDrawNote =
        "Free drawing: drag any box. If it isn't the icon size from the icon-size step, the saved template is resized to that size.";

    /// <summary>Shown when an icon step is set to take its box from another part of the screen.</summary>
    public const string ElsewhereNote =
        "Icons in the Skills window can look slightly different from the buff icon (frame, size), so detection may be "
        + "less reliable. Capturing from the buff bar is better whenever you can. The box is resized to the icon size "
        + "from the icon-size step, and the icon is still looked for in the regions above. "
        + "In game, a Fatal template taken from the Skills tab matched the buff-bar icon poorly (about 0.37 against a 0.75 "
        + "threshold), so for Fatal and other buff icons use \"Record\" below instead; this option suits icons that look the "
        + "same everywhere, such as quickslot skills.";

    /// <summary>Shown on the Fatal step: how to use the recorder to catch a short-lived icon.</summary>
    public const string FatalRecordHint =
        "Fatal is only on screen for about 2 seconds, too short to screenshot. Press \"Record\" here, then trigger Fatal in "
        + "the game, then press \"Stop\". Slide back through the recording and pick the first frame where the icon "
        + "appears (before it starts to darken from the bottom up), then place the box on that frame.";

    /// <summary>The icon id of the Fatal buff, which gets <see cref="FatalRecordHint"/>.</summary>
    public const string FatalIconId = "fatal";

    /// <summary>
    /// Steps in order: every region, then the icon-size box, then every icon.
    /// With <paramref name="existing"/> and <paramref name="onlyMissing"/>, only what that profile lacks is asked
    /// (the icon-size box is skipped, since the profile already has one).
    /// </summary>
    public static IReadOnlyList<CalibrationStep> Build(
        CalibrationRequirements requirements, CalibrationProfile? existing = null, bool onlyMissing = false)
    {
        ArgumentNullException.ThrowIfNull(requirements);
        var gaps = existing is not null && onlyMissing ? existing.FindGaps(requirements) : null;
        var regionNames = requirements.Regions.ToDictionary(r => r.RegionId, r => r.DisplayName, StringComparer.Ordinal);

        var steps = new List<CalibrationStep>();
        foreach (var region in requirements.Regions)
        {
            if (gaps is not null && !gaps.MissingRegions.Any(r => r.RegionId == region.RegionId))
            {
                continue; // already calibrated, or optional and skipped before: only a full run asks again
            }
            steps.Add(new CalibrationStep(
                CalibrationStepKind.Region,
                region.RegionId,
                region.DisplayName,
                region.IsOptional
                    ? $"Draw a box around the {region.DisplayName}. Only needed if you use it; otherwise press Skip."
                    : $"Draw a box around the whole {region.DisplayName}.",
                region.IsOptional,
                []));
        }

        // The icon size only matters if something is calibrated at all.
        if (gaps is null && (requirements.Regions.Count > 0 || requirements.Icons.Count > 0))
        {
            steps.Add(new CalibrationStep(
                CalibrationStepKind.IconSize,
                IconSizeId,
                "Icon size",
                IconSizeAdvice,
                IsOptional: false,
                []));
        }

        foreach (var icon in requirements.Icons)
        {
            if (gaps is not null && !gaps.MissingIcons.Any(i => i.IconId == icon.IconId))
            {
                continue;
            }
            var places = string.Join(" or ", icon.SearchRegionIds.Select(id => regionNames.GetValueOrDefault(id, id)));
            steps.Add(new CalibrationStep(
                CalibrationStepKind.Icon,
                icon.IconId,
                icon.DisplayName,
                $"Place the box on the {icon.DisplayName} icon, inside the {places}. {FixedBoxAdvice} {FreshIconAdvice}"
                + (icon.IconId == FatalIconId ? " " + FatalCenterHint + " " + FatalRecordHint : ""),
                IsOptional: false,
                icon.SearchRegionIds));
        }
        return steps;
    }
}
