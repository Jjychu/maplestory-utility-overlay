namespace MapleOverlay.Core.Alerts;

/// <summary>
/// The shared alert services a module can use: a banner, a full-screen flash and a sound. Each can be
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

/// <summary>A brief, click-through, full-screen flash (like the Kanna skip effect).</summary>
public interface IFlashService
{
    void Flash();
}

/// <summary>The alert sound: the bundled default or the user's own file, at the configured volume.</summary>
public interface ISoundService
{
    void Play();
}
