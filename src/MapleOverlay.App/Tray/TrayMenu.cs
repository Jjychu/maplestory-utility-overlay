using MapleOverlay.App.Overlay;

namespace MapleOverlay.App.Tray;

/// <summary>One tray menu entry. <see cref="Separator"/> draws a line; entries with children are submenus.</summary>
internal sealed record TrayMenuItem(string Text, Action? OnClick = null, bool IsChecked = false, IReadOnlyList<TrayMenuItem>? Children = null)
{
    public static TrayMenuItem Separator { get; } = new("-");

    public bool IsSeparator => ReferenceEquals(this, Separator);
}

/// <summary>The live pipeline's tray entries: detection start/stop and the debug view toggle.</summary>
/// <param name="StatusText">Shown in the detection item, e.g. "Running" or "Paused: game minimized".</param>
internal sealed record PipelineMenu(string StatusText, bool DetectionOn, Action ToggleDetection, bool DebugViewOn, Action ToggleDebugView);

/// <summary>
/// The tray menu's contents, built fresh each time it opens so checks reflect the current state.
/// Kept free of WinForms so it can be unit-tested.
/// </summary>
internal static class TrayMenu
{
    public static IReadOnlyList<TrayMenuItem> Build(OverlayController overlay, Action showSettings, Action showCalibration, Action quit, PipelineMenu? pipeline = null)
    {
        ArgumentNullException.ThrowIfNull(overlay);
        ArgumentNullException.ThrowIfNull(showSettings);
        ArgumentNullException.ThrowIfNull(showCalibration);
        ArgumentNullException.ThrowIfNull(quit);

        var modules = overlay.Modules
            .Select(m =>
            {
                var enabled = overlay.IsEnabled(m.Id);
                return new TrayMenuItem(m.DisplayName, () => overlay.SetModuleEnabled(m.Id, !enabled), enabled);
            })
            .ToList();

        var items = new List<TrayMenuItem>
        {
            new("Modules", Children: modules),
            new("Edit layout", () => overlay.SetEditLayout(!overlay.IsEditingLayout), overlay.IsEditingLayout),
        };
        if (pipeline is not null)
        {
            items.Add(new TrayMenuItem($"Detection: {pipeline.StatusText}", pipeline.ToggleDetection, pipeline.DetectionOn));
            items.Add(new TrayMenuItem("Debug view", pipeline.ToggleDebugView, pipeline.DebugViewOn));
        }
        items.Add(new TrayMenuItem("Settings...", showSettings));
        items.Add(new TrayMenuItem("Calibrate...", showCalibration));
        items.Add(TrayMenuItem.Separator);
        items.Add(new TrayMenuItem("Quit", quit));
        return items;
    }
}
