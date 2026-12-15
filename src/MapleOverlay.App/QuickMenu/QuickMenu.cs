using MapleOverlay.App.Overlay;
using MapleOverlay.App.Tray;

namespace MapleOverlay.App.QuickMenu;

/// <summary>One button of the quick menu.</summary>
/// <param name="Shortcut">The number key that picks it (the first nine characters); null for none.</param>
/// <param name="ReturnsToGame">True when the game should get focus back; false when a window of ours opens.</param>
internal sealed record QuickMenuEntry(
    string Group, string Text, char? Shortcut, Action Run, bool IsChecked = false, bool ReturnsToGame = true)
{
    /// <summary>Drawn with an on/off switch rather than a tick.</summary>
    public bool IsSwitch { get; init; }

    /// <summary>Something needs the player: drawn in amber.</summary>
    public bool IsWarning { get; init; }

    /// <summary>Picking it leaves the menu open (and redraws it).</summary>
    public bool KeepsOpen { get; init; }

    /// <summary>What the S key opens on this row (a feature's settings page); null for rows without one.</summary>
    public Action? OpenSettings { get; init; }
}

/// <summary>The quick menu's contents, built fresh each time it opens. Kept free of WPF so it can be unit-tested.</summary>
internal static class QuickMenuContents
{
    public const string Attention = "";
    public const string Characters = "Character";
    public const string Toggles = "Toggle";
    public const string Open = "Open";

    /// <param name="calibrate">Null unless calibration is needed (then shown in amber at the top instead of the plain "Calibrate").</param>
    /// <param name="saveScreenshot">Null unless the debug view is on.</param>
    public static IReadOnlyList<QuickMenuEntry> Build(
        CharacterMenu characters, OverlayController overlay, PipelineMenu pipeline,
        Action editLayout, Action openCalibration, Action openApp,
        Action? calibrate = null, Action? saveScreenshot = null, bool closeAfterCharacter = true,
        Action<string>? openSettings = null)
    {
        var entries = new List<QuickMenuEntry>();
        if (calibrate is not null)
        {
            entries.Add(new QuickMenuEntry(Attention, "Calibrate (needed)", null, calibrate, ReturnsToGame: false) { IsWarning = true });
        }
        entries.AddRange(characters.Characters.Select((c, i) => new QuickMenuEntry(
            Characters, c.Name, i < 9 ? (char)('1' + i) : null, () => characters.Select(c.Id), c.Id == characters.ActiveId)
        {
            KeepsOpen = !closeAfterCharacter,
        }));

        entries.Add(new QuickMenuEntry(Toggles, "Detection", null, pipeline.ToggleDetection, pipeline.DetectionOn) { IsSwitch = true, KeepsOpen = true });
        foreach (var module in overlay.Modules)
        {
            var enabled = overlay.IsEnabled(module.Id);
            entries.Add(new QuickMenuEntry(
                Toggles, module.DisplayName, null,
                () => overlay.SetModuleEnabled(module.Id, !enabled), enabled)
            {
                IsSwitch = true,
                KeepsOpen = true,
                OpenSettings = openSettings is null ? null : () => openSettings(module.DisplayName),
            });
        }

        entries.Add(new QuickMenuEntry(Open, "Edit layout", null, editLayout));
        if (calibrate is null)
        {
            // When calibration is needed, the amber row at the top is the way in.
            entries.Add(new QuickMenuEntry(Open, "Calibrate", null, openCalibration, ReturnsToGame: false));
        }
        entries.Add(new QuickMenuEntry(Open, "Open MapleOverlay", null, openApp, ReturnsToGame: false));
        if (saveScreenshot is not null)
        {
            entries.Add(new QuickMenuEntry(Open, "Save debug screenshot", null, saveScreenshot));
        }
        return entries;
    }
}
