using MapleOverlay.App.Overlay;
using MapleOverlay.Calibration;
using MapleOverlay.Calibration.Wizard;
using MapleOverlay.Core.Calibration;

namespace MapleOverlay.App.Settings;

/// <summary>Works out what the Home page and the tray say about the game and its calibration.</summary>
internal static class HomeStatus
{
    /// <param name="uiScale">The UI size in use at the game's resolution; null leaves it out.</param>
    public static (string Text, bool Warning) Game(GameWindowState state, string? uiScale = null) => state.Status switch
    {
        GameWindowStatus.NotFound => ("Not running", true),
        _ when !state.CanOverlay => ("Minimized", false),
        _ => ($"Found, {state.ClientBounds.Width}×{state.ClientBounds.Height}{Ratio(new PixelSize(state.ClientBounds.Width, state.ClientBounds.Height), uiScale)}", false),
    };

    private static string Ratio(PixelSize size, string? uiScale) => uiScale is null || !UiLayout.UiScalesDiffer(size) ? ""
        : uiScale == ProfileResolver.UiScales[0] ? ", Default ratio" : ", Ideal ratio";

    /// <param name="requirements">What the features that are on need.</param>
    public static (string Text, bool Warning, IReadOnlyList<CalibrationItem> Items) Calibration(
        CalibrationProfileStore store, GameWindowState state, string uiScale, CalibrationRequirements requirements)
    {
        if (requirements.Regions.Count == 0 && requirements.Icons.Count == 0)
        {
            return ("Not needed", false, []);
        }
        if (!state.CanOverlay)
        {
            return ("Start the game to check", false, []);
        }
        var check = ProfileResolver.Resolve(
            store, new PixelSize(state.ClientBounds.Width, state.ClientBounds.Height), uiScale, requirements);
        var profile = check.Profile;
        // Icons the player's other calibrations provide here, scaled: with a profile at this size they are already in it;
        // without one they will be once its regions are saved.
        var scaled = (check.Scaled ?? []).Select(i => i.IconId).ToHashSet(StringComparer.Ordinal);
        if (profile is null)
        {
            scaled.UnionWith(ProfileResolver.ScalableIcons(store, check.Key).Select(i => i.IconId));
        }
        var items = requirements.Regions
            // Only ever drawn where the computed quickslot grid doesn't line up: not worth listing.
            .Where(r => r.RegionId != KnownRegions.QuickslotGrid)
            .Select(r => new CalibrationItem(Short(r.DisplayName), profile?.Regions.ContainsKey(r.RegionId) == true, r.IsOptional))
            .Concat(requirements.Icons.Select(i => new CalibrationItem(Short(i.DisplayName), profile?.FindTemplate(i.IconId) is not null, i.IsOptional,
                scaled.Contains(i.IconId))))
            .ToList();
        if (!check.NeedsCalibration)
        {
            return ("Ready", false, items);
        }
        var missing = items.Where(i => !i.Found && !i.Optional && !i.Scaled).Select(i => i.Name).ToList();
        return (missing.Count == 0 ? "Needed" : $"{missing.Count} missing", true, items);
    }

    // The wizard's names carry advice in brackets.
    private static string Short(string name) => name.IndexOf(" (", StringComparison.Ordinal) is > 0 and var at ? name[..at] : name;
}
