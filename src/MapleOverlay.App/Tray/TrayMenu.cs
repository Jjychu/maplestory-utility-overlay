using MapleOverlay.App.Overlay;

namespace MapleOverlay.App.Tray;

/// <summary>One tray menu entry. <see cref="Separator"/> draws a line; entries with children are submenus.</summary>
internal sealed record TrayMenuItem(string Text, Action? OnClick = null, bool IsChecked = false, IReadOnlyList<TrayMenuItem>? Children = null)
{
    public static TrayMenuItem Separator { get; } = new("-");

    public bool IsSeparator => ReferenceEquals(this, Separator);
}

/// <summary>
/// The tray menu's contents, built fresh each time it opens so checks reflect the current state.
/// Kept free of WinForms so it can be unit-tested.
/// </summary>
internal static class TrayMenu
{
    public static IReadOnlyList<TrayMenuItem> Build(OverlayController overlay, Action showSettings, Action showCalibration, Action quit)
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

        return
        [
            new TrayMenuItem("Modules", Children: modules),
            new TrayMenuItem("Edit layout", () => overlay.SetEditLayout(!overlay.IsEditingLayout), overlay.IsEditingLayout),
            new TrayMenuItem("Settings...", showSettings),
            new TrayMenuItem("Calibrate...", showCalibration),
            TrayMenuItem.Separator,
            new TrayMenuItem("Quit", quit),
        ];
    }
}
