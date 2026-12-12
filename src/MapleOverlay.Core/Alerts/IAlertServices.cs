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

/// <summary>
/// A banner styled like the in-game notifier (a dark rounded panel, optionally with an icon on the left), shown for
/// a few seconds at the configured place. Several banners stack there.
/// </summary>
public interface IBannerService
{
    /// <summary>Shows a text-only banner. It replaces the previous banner shown this way (untagged); tagged banners stay.</summary>
    void Show(string text) => Show(text, icon: null, key: null);

    /// <summary>
    /// Shows <paramref name="text"/> with <paramref name="icon"/> in a small frame on its left (null: text only).
    /// A banner with the same <paramref name="key"/> (e.g. the skill id) replaces that banner in place and restarts its
    /// time; banners with different keys stack. A null key is shared by all untagged banners.
    /// </summary>
    void Show(string text, TemplateImageData? icon, string? key);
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
    /// it; glows on different boxes show side by side. An empty box shows nothing. <paramref name="skillId"/> tags the
    /// glow (e.g. with the skill it is for) so <see cref="Cancel"/> can end it early; null leaves it untagged.
    /// <paramref name="length"/> is how long the glow lasts before it fades out on its own (null: the glow length on the
    /// Alerts page); a long one with a tag, ended by <see cref="Cancel"/>, makes a glow that stays until something
    /// happens, with the length as its safety limit.
    /// </summary>
    void Flash(ClientRect target, AlertColor color, GlowStyle? style, string? skillId = null, TimeSpan? length = null);

    /// <summary>
    /// Ends the glow tagged with <paramref name="skillId"/> early with a short fade (the user's fade-out time, 50 ms by default), e.g. because the
    /// skill was used. Other glows are untouched; nothing happens if that glow already ended.
    /// </summary>
    void Cancel(string skillId);
}

/// <summary>The alert sound: the bundled default or the user's own file, at the configured volume.</summary>
public interface ISoundService
{
    void Play();
}
