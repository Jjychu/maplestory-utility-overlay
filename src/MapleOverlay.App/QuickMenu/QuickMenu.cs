using MapleOverlay.App.Overlay;
using MapleOverlay.App.Tray;

namespace MapleOverlay.App.QuickMenu;

/// <summary>One button of the quick menu.</summary>
/// <param name="Shortcut">The number key that picks it (the first nine characters); null for none.</param>
/// <param name="ReturnsToGame">True when the game should get focus back; false when a window of ours opens.</param>
internal sealed record QuickMenuEntry(
    string Group, string Text, char? Shortcut, Action Run, bool IsChecked = false, bool ReturnsToGame = true);

/// <summary>The quick menu's contents, built fresh each time it opens. Kept free of WPF so it can be unit-tested.</summary>
internal static class QuickMenuContents
{
    public const string Characters = "Character";
    public const string Toggles = "Turn on and off";
    public const string Open = "Open";

    public static IReadOnlyList<QuickMenuEntry> Build(
        CharacterMenu characters, OverlayController overlay, PipelineMenu pipeline,
        Action characterSkills, Action settings, Action barSetup, Action calibrate)
    {
        var entries = characters.Characters
            .Select((c, i) => new QuickMenuEntry(
                Characters, c.Name, i < 9 ? (char)('1' + i) : null, () => characters.Select(c.Id), c.Id == characters.ActiveId))
            .ToList();

        foreach (var module in overlay.Modules)
        {
            var enabled = overlay.IsEnabled(module.Id);
            entries.Add(new QuickMenuEntry(
                Toggles, module.DisplayName, null,
                () => overlay.SetModuleEnabled(module.Id, !enabled), enabled));
        }
        entries.Add(new QuickMenuEntry(Toggles, "Detection", null, pipeline.ToggleDetection, pipeline.DetectionOn));
        entries.Add(new QuickMenuEntry(
            Toggles, "Edit layout", null, () => overlay.SetEditLayout(!overlay.IsEditingLayout), overlay.IsEditingLayout));

        var active = characters.Characters.FirstOrDefault(c => c.Id == characters.ActiveId).Name;
        entries.Add(new QuickMenuEntry(Open, $"Skills of {active}", null, characterSkills, ReturnsToGame: false));
        entries.Add(new QuickMenuEntry(Open, "Settings", null, settings, ReturnsToGame: false));
        entries.Add(new QuickMenuEntry(Open, "Quickslot bar setup", null, barSetup, ReturnsToGame: false));
        entries.Add(new QuickMenuEntry(Open, "Calibrate", null, calibrate, ReturnsToGame: false));
        return entries;
    }
}
