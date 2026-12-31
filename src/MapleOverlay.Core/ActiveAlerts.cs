namespace MapleOverlay.Core;

/// <summary>What an alert puts out.</summary>
[Flags]
public enum AlertKinds
{
    None = 0,
    Banner = 1,
    Sound = 2,

    /// <summary>A glow round an icon.</summary>
    Glow = 4,

    /// <summary>A glow round the screen.</summary>
    ScreenGlow = 8,
}

/// <summary>Something that has at least one alert switched on, for the Home page.</summary>
/// <param name="Name">The skill, summon or event, as the player knows it.</param>
/// <param name="Kinds">What it puts out.</param>
/// <param name="Note">When it is limited, e.g. "boss fights"; may be empty.</param>
/// <param name="Ready">False while it can't fire because something isn't set up yet (the quickslot bar, a calibration).</param>
public sealed record ActiveAlert(string Name, AlertKinds Kinds, string Note = "", bool Ready = true);

/// <summary>
/// Implemented by a module that alerts, so the App can list what is on without knowing the module. Asked only while the
/// module is switched on, about once a second while the list shows, on the UI thread, so the answer has to be quick.
/// Items with every alert off are left out.
/// </summary>
public interface IActiveAlertSource
{
    /// <summary>What is on now, for the active character.</summary>
    IReadOnlyList<ActiveAlert> ActiveAlerts { get; }
}
