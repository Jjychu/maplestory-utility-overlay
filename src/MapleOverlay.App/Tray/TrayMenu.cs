namespace MapleOverlay.App.Tray;

/// <summary>One tray menu entry. <see cref="Separator"/> draws a line; entries with children are submenus.</summary>
internal sealed record TrayMenuItem(string Text, Action? OnClick = null, bool IsChecked = false, IReadOnlyList<TrayMenuItem>? Children = null)
{
    public static TrayMenuItem Separator { get; } = new("-");

    public bool IsSeparator => ReferenceEquals(this, Separator);

    /// <summary>Drawn bold: what a single left click on the icon does.</summary>
    public bool IsDefault { get; init; }
}

/// <summary>The live pipeline's menu entries: detection start/stop and the debug view toggle.</summary>
/// <param name="StatusText">e.g. "Running" or "Paused: game minimized".</param>
internal sealed record PipelineMenu(string StatusText, bool DetectionOn, Action ToggleDetection, bool DebugViewOn, Action ToggleDebugView);

/// <summary>The characters, for the tray, the quick menu and the window.</summary>
internal sealed record CharacterMenu(
    IReadOnlyList<(string Id, string Name)> Characters, string ActiveId, Action<string> Select,
    Action New, Action Rename, Action Delete)
{
    /// <summary>Moves a character (by id) to a position in the list; only the window's picker uses it.</summary>
    public Action<string, int>? Move { get; init; }

    /// <summary>Reads the character's name from the game and switches to it; null where detection isn't offered.</summary>
    public Action? Detect { get; init; }
}

/// <summary>
/// The tray menu's contents, built fresh each time it opens so checks reflect the current state.
/// Kept free of WinForms so it can be unit-tested.
/// </summary>
internal static class TrayMenu
{
    /// <param name="status">One line on how things stand; clicking it opens the Home page, like <paramref name="open"/>.</param>
    public static IReadOnlyList<TrayMenuItem> Build(
        Action open, string status, CharacterMenu characters, PipelineMenu pipeline, Action editLayout, Action quit)
    {
        ArgumentNullException.ThrowIfNull(open);
        ArgumentNullException.ThrowIfNull(status);
        ArgumentNullException.ThrowIfNull(characters);
        ArgumentNullException.ThrowIfNull(pipeline);
        ArgumentNullException.ThrowIfNull(editLayout);
        ArgumentNullException.ThrowIfNull(quit);

        var entries = characters.Characters
            .Select(c => new TrayMenuItem(c.Name, () => characters.Select(c.Id), c.Id == characters.ActiveId))
            .ToList();
        return
        [
            new("Open MapleOverlay", open) { IsDefault = true },
            new(status, open),
            TrayMenuItem.Separator,
            new("Characters", Children: entries),
            new("Detection", pipeline.ToggleDetection, pipeline.DetectionOn),
            new("Edit layout", editLayout),
            TrayMenuItem.Separator,
            new("Quit", quit),
        ];
    }
}
