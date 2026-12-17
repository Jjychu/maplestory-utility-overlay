namespace MapleOverlay.App.Overlay;

/// <summary>Overlay options, saved in the global <see cref="SectionKey"/> section.</summary>
internal sealed class OverlaySettings
{
    public const string SectionKey = "overlay";

    /// <summary>Hide the widgets (and the debug view) while another program has focus. Alerts are unaffected.</summary>
    public bool HideWhenGameNotFocused { get; set; } = true;

    /// <summary>Open the settings window when the app starts, so it is plain that it started. The tray still opens it.</summary>
    public bool OpenSettingsAtLaunch { get; set; } = true;
}
