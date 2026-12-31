using MapleOverlay.Core.Calibration;

namespace MapleOverlay.Calibration.Wizard;

public enum CalibrationStepKind
{
    /// <summary>Box a screen region (buff bar, quickslots, ...).</summary>
    Region,

    /// <summary>Box one icon to capture as a template. Its box also sets the profile's icon size.</summary>
    Icon,
}

/// <summary>One item of the calibration wizard: a box the player draws.</summary>
/// <param name="Id">The region id or the icon id.</param>
/// <param name="Instructions">One line saying what to do.</param>
/// <param name="SearchRegionIds">For icon steps, the regions the icon is searched in.</param>
/// <param name="Tips">The longer advice, shown on request.</param>
/// <param name="Anywhere">An icon step for a picture that may be boxed anywhere on the screen (it has no search regions).</param>
public sealed record CalibrationStep(
    CalibrationStepKind Kind,
    string Id,
    string Title,
    string Instructions,
    bool IsOptional,
    IReadOnlyList<string> SearchRegionIds,
    string Tips = "",
    bool Anywhere = false);

/// <summary>Builds the wizard's steps from what enabled modules require.</summary>
public static class CalibrationSteps
{
    /// <summary>Templates must come from an icon in its normal, fresh state.</summary>
    public const string FreshIconAdvice =
        "Use a fresh, undarkened icon: one that has just appeared or is in its normal ready state, "
        + "not partway through darkening and not on cooldown.";

    /// <summary>How to place an icon's box.</summary>
    public const string IconBoxAdvice =
        "Click to place the box, then drag it or use the arrow keys (Shift = 5 px) while watching the magnifier, until "
        + "none of the neighbouring icon shows. If the box is bigger or smaller than the icon, change its size under "
        + "\"Fine-Tune\": it sets the icon size.";

    /// <summary>How to place a region's box.</summary>
    public const string RegionAdvice =
        "Drag with the left mouse button. The arrow keys (Shift = 5 px) nudge the box. Ctrl + mouse wheel zooms, and "
        + "dragging with the right or middle button moves the screenshot.";

    /// <summary>Shown on the Fatal step: the box must not catch the neighbour.</summary>
    public const string FatalCenterHint =
        "The Fatal widget shows exactly what is in the box, so center it on the icon: no part of the icon next to it "
        + "may show, and none of Fatal's own edge may be cut off.";

    /// <summary>Shown on the Fatal step: how to use the recorder to catch a short-lived icon.</summary>
    public const string FatalRecordHint =
        "Fatal is only on screen for about 2 seconds, too short to screenshot. Press \"Record\", trigger Fatal in the "
        + "game, then press \"Stop\". Slide back through the recording and pick the first frame where the icon appears "
        + "(before it starts to darken from the bottom up), then place the box on that frame.";

    /// <summary>The icon id of the Fatal buff, which gets <see cref="FatalRecordHint"/>.</summary>
    public const string FatalIconId = "fatal";

    /// <summary>Steps in order: every region, then every icon.</summary>
    public static IReadOnlyList<CalibrationStep> Build(CalibrationRequirements requirements)
    {
        ArgumentNullException.ThrowIfNull(requirements);
        var regionNames = requirements.Regions.ToDictionary(r => r.RegionId, r => r.DisplayName, StringComparer.Ordinal);

        var steps = new List<CalibrationStep>();
        foreach (var region in requirements.Regions)
        {
            steps.Add(new CalibrationStep(
                CalibrationStepKind.Region,
                region.RegionId,
                region.DisplayName,
                region.RegionId == KnownRegions.QuickslotGrid
                    ? "Draw a tight box around all the quickslot cells, or press Skip if the preview lined up."
                    : region.IsOptional
                    ? $"Draw a box around the {region.DisplayName}, or press Skip if you don't use it."
                    : $"Draw a box around the whole {region.DisplayName}.",
                region.IsOptional,
                [],
                RegionAdvice));
        }

        foreach (var icon in requirements.Icons)
        {
            var places = string.Join(" or ", icon.SearchRegionIds.Select(id => regionNames.GetValueOrDefault(id, id)));
            var fatal = icon.IconId == FatalIconId;
            steps.Add(new CalibrationStep(
                CalibrationStepKind.Icon,
                icon.IconId,
                icon.DisplayName,
                $"Click the {(icon.DisplayName.EndsWith(" Icon", StringComparison.OrdinalIgnoreCase) ? icon.DisplayName[..^5] : icon.DisplayName)} icon, "
                    + (icon.Anywhere ? "anywhere on the screen." : $"inside the {places}, or in the skill menu.")
                    + (fatal ? " Too quick to screenshot? Use \"Record\"." : "")
                    + (icon.Hint is { } hint ? " " + hint : "")
                    + (icon.IsOptional ? " Optional: press Skip to leave it out." : ""),
                icon.IsOptional,
                icon.SearchRegionIds,
                IconBoxAdvice + " " + FreshIconAdvice + (fatal ? " " + FatalCenterHint + " " + FatalRecordHint : "")
                    + (icon.Tips is { } tips ? " " + tips : ""),
                icon.Anywhere));
        }
        return steps;
    }
}
