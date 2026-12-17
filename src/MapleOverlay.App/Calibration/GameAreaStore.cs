using MapleOverlay.Core;
using MapleOverlay.Core.Settings;

namespace MapleOverlay.App.Calibration;

/// <summary>The saved game area (expanded UI): the global <c>gamearea</c> settings section. Nothing saved means the whole window.</summary>
public sealed class GameAreaSettings
{
    public const string SectionKey = "gamearea";

    public bool Enabled { get; set; }

    public int Left { get; set; }

    public int Width { get; set; }

    public int Height { get; set; }
}

/// <summary>
/// Keeps the saved game area in memory, because the capture thread asks for it on every frame (reading the settings
/// section each time would parse JSON 60 times a second). <see cref="Set"/> writes it through to the section.
/// </summary>
public sealed class GameAreaStore
{
    private readonly ISettingsSection _section;
    private volatile object? _current; // a boxed GameArea: a reference, so one read or write is atomic across threads

    public GameAreaStore(ISettingsSection section)
    {
        ArgumentNullException.ThrowIfNull(section);
        _section = section;
        var saved = section.Get<GameAreaSettings>();
        _current = saved.Enabled && saved.Width > 0 && saved.Height > 0 ? new GameArea(saved.Left, saved.Width, saved.Height) : null;
    }

    /// <summary>Readable from any thread.</summary>
    public GameArea? Current => _current is GameArea area ? area : null;

    /// <summary>Saves a new area, or null to use the whole window again. The tracker picks it up on its next poll.</summary>
    public void Set(GameArea? area)
    {
        _section.Set(area is { } a
            ? new GameAreaSettings { Enabled = true, Left = a.Left, Width = a.Width, Height = a.Height }
            : new GameAreaSettings());
        _current = area is { } a2 ? a2 : null;
    }
}
