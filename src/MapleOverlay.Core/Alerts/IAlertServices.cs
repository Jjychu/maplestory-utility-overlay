namespace MapleOverlay.Core.Alerts;

/// <summary>
/// The shared alert services a module can use: a banner, a glow around a box on screen and a sound. Each can be
/// used alone or together. All are non-blocking, never take focus from the game and are safe to call from
/// the UI thread; how they look and sound comes from the user's alert settings, not the caller.
/// </summary>
public interface IAlertServices
{
    IBannerService Banner { get; }

    IFlashService Flash { get; }

    ISoundService Sound { get; }
}

/// <summary>A banner styled like the in-game notifier, shown for a few seconds at the configured place.</summary>
public interface IBannerService
{
    /// <summary>Shows <paramref name="text"/>. A new banner replaces the one on screen.</summary>
    void Show(string text);
}

/// <summary>
/// A brief, click-through coloured glow around one box of the game's screen, e.g. a watched skill's quickslot
/// cell (like the Kanna skip effect). Not a full-screen flash. Length and strength come from the alert settings.
/// </summary>
public interface IFlashService
{
    /// <summary>
    /// Glows around <paramref name="target"/> (client-area pixels) in <paramref name="color"/>, in
    /// <paramref name="style"/> (null: the player's choice on the Alerts page). A new glow on the same box restarts
    /// it; glows on different boxes show side by side. An empty box shows nothing.
    /// </summary>
    void Flash(ClientRect target, AlertColor color, GlowStyle? style);
}

/// <summary>The alert sound: the bundled default or the user's own file, at the configured volume.</summary>
public interface ISoundService
{
    void Play();
}
