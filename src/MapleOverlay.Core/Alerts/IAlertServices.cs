using System.ComponentModel;
namespace MapleOverlay.Core.Alerts;

/// <summary>
/// The shared alert services a module can use: a banner, a glow around a box on screen and a sound. Each can be
/// used alone or together. All are non-blocking, never take focus from the game and are safe to call from
/// the UI thread; how they look and sound comes from the user's alert settings, not the caller.
/// </summary>
public interface IAlertServices
{
    IBannerService Banner { get; }

    /// <summary>
    /// The banner for summon warnings: looks and times like <see cref="Banner"/>, but with its own spot, moved in
    /// edit-layout mode.
    /// </summary>
    IBannerService SummonBanner => Banner;

    /// <summary>
    /// The banner for the burst and mini burst ready alerts, shared by the two: looks and times like <see cref="Banner"/>,
    /// but with its own spot, moved in edit-layout mode.
    /// </summary>
    IBannerService BurstBanner => Banner;

    /// <summary>
    /// The banner for the boss bind warning: looks like <see cref="Banner"/>, with its own spot, moved in edit-layout mode.
    /// </summary>
    IBannerService BossBindBanner => Banner;

    /// <summary>
    /// The note that a fight is being recorded: looks like <see cref="Banner"/>, with its own spot, moved in edit-layout mode.
    /// </summary>
    IBannerService FightBanner => Banner;

    IFlashService Flash { get; }

    ISoundService Sound { get; }

    /// <summary>The App's banner options as a card (a WPF element) to put on a settings page; null without one.</summary>
    object? CreateBannerSettingsView() => null;

    /// <summary>
    /// The App's glow options as a card to put on a settings page; null without one.
    /// <paramref name="skillDefaults"/> adds the caller's own defaults (colour, when to glow, how to stop) among them.
    /// <paramref name="applyToAll"/> gives each setting an "Apply to all" button, which passes the setting on so the
    /// caller can copy it to everything that keeps its own.
    /// </summary>
    object? CreateGlowSettingsView(IGlowDefaultsChoice? skillDefaults = null, Action<GlowSetting>? applyToAll = null) => null;

    /// <summary>The glow options as they are now, to go back to later; null where there are none.</summary>
    IDefaultsSnapshot? SnapshotDefaults() => null;

    /// <summary>
    /// The one-line sound controls for <paramref name="choice"/> (a WPF element) to put on a settings page: its
    /// <paramref name="name"/>, file, volume and play button; null where there are none.
    /// </summary>
    object? CreateSoundOptions(ISoundChoice choice, string name) => null;

    /// <summary>
    /// The glow colour controls for <paramref name="choice"/> (presets, the recent colours and the colour picker) to
    /// put on a settings page; null where there are none. <paramref name="presets"/> replaces the glow presets.
    /// <paramref name="icon"/> adds a bright colour from its icon to them, while it has an icon.
    /// </summary>
    object? CreateColorOptions(IGlowColorChoice choice, IRecentColors recent, IReadOnlyList<string>? presets = null, IIconSource? icon = null) => null;

    /// <summary>
    /// The screen glow controls for <paramref name="choice"/> (pattern, motion, colour, strength, max duration and fade),
    /// the same on every page that has a screen glow; null where there are none.
    /// <paramref name="icon"/> is as in <see cref="CreateColorOptions"/>.
    /// </summary>
    object? CreateScreenGlowOptions(IScreenGlowChoice choice, IRecentColors recent, IIconSource? icon = null) => null;

    /// <summary>
    /// A sample quickslot cell with a glow in <paramref name="choice"/>'s style, colour and strength, kept up to date
    /// while shown. Null where there is none.
    /// </summary>
    object? CreateGlowPreview(IGlowPreviewChoice choice) => null;

    /// <summary>The glow settings for all skills as they are now: where a skill's own settings start from.</summary>
    GlowTuning GlowDefaults => GlowTuning.From(new AlertSettings());

    /// <summary>The glow style chosen for all skills.</summary>
    GlowStyle DefaultGlowStyle => GlowStyle.SoftGlow;

    /// <summary>Opens the window that picks which effects the dropdowns offer.</summary>
    void ManageEffects()
    {
    }
}

/// <summary>One of the glow settings for all skills.</summary>
public enum GlowSetting
{
    Style,
    Length,
    Strength,
    FadeWhenUsed,
    Color,
    GlowWhen,
}

/// <summary>The banner and glow options at one moment.</summary>
public interface IDefaultsSnapshot
{
    /// <summary>Whether they differ now.</summary>
    bool Changed { get; }

    void Restore();
}

/// <summary>What a new skill's glow starts with, besides the options kept for all alerts.</summary>
public interface IGlowDefaultsChoice : IGlowColorChoice, IRecentColors
{
    bool GlowOnSkipOnly { get; set; }
}

/// <summary>How long, how strong and how fast to stop: one caller's own choice for its glow.</summary>
/// <param name="Milliseconds">Length, as <see cref="AlertSettings.FlashMilliseconds"/>.</param>
/// <param name="Intensity">Peak opacity, as <see cref="AlertSettings.FlashIntensity"/>.</param>
/// <param name="StopFadeMilliseconds">Fade when stopped early, as <see cref="AlertSettings.GlowStopFadeMilliseconds"/>.</param>
/// <param name="SpeedPercent">How fast the moving styles go, as <see cref="AlertSettings.GlowSpeedPercent"/>.</param>
public sealed record GlowTuning(int Milliseconds, double Intensity, int StopFadeMilliseconds, int SpeedPercent = AlertSettings.DefaultGlowSpeedPercent)
{
    public static GlowTuning From(AlertSettings settings) =>
        new(settings.FlashMilliseconds, settings.FlashIntensity, settings.GlowStopFadeMilliseconds, settings.GlowSpeedPercent);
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

    /// <summary>
    /// Shows a banner in the warning colour that stays until <see cref="Dismiss"/>. Calling it again while it shows does
    /// nothing; one that something else took away, such as the game losing focus, comes back with the next call.
    /// </summary>
    void Hold(string text, string key) => Show(text, icon: null, key);

    /// <summary>Takes away a banner that <see cref="Hold"/> showed.</summary>
    void Dismiss(string key)
    {
    }
}

/// <summary>Where the screen glow's colour sits.</summary>
public enum ScreenGlowPattern
{
    /// <summary>Coming in from all four edges (the game's own skip effect).</summary>
    Edges,

    /// <summary>A soft wash all round, the middle clear.</summary>
    Vignette,

    // Numbers 2 and 3 were Orbit (one and two orbs round the screen), since removed; they stay unused so saved numbers keep
    // their meaning (a saved one loads as Edges).

    /// <summary>Streaks falling down the whole screen, which takes a faint tint.</summary>
    Rain = 4,

    /// <summary>A warm glow along the bottom edge with sparks drifting up the screen. Added last so saved numbers keep their meaning.</summary>
    Embers,

    /// <summary>Slow colour bands drifting along the top and bottom edges, the hue shifting either side of the chosen colour. Added last so saved numbers keep their meaning.</summary>
    Aurora,

    /// <summary>Stars twinkling in the border band. Added last so saved numbers keep their meaning.</summary>
    SparkleEdge,

    /// <summary>A bright band sweeping down the whole screen. Added last so saved numbers keep their meaning.</summary>
    Scanline,

    // Number 9 was Searchlights and 10 was Petal drift (sides), since removed; they stay unused (a saved one loads as Edges).

    /// <summary>Petals drifting down over the whole screen. Added last so saved numbers keep their meaning.</summary>
    PetalFall = 11,

    /// <summary>Small lights wandering and glimmering round the edge of the screen. Added last so saved numbers keep their meaning.</summary>
    Fireflies = 12,

    /// <summary>Small fireworks bursting all over the screen, one after another. Added last so saved numbers keep their meaning.</summary>
    Fireworks = 13,

    /// <summary>Dark bars with a coloured edge that slide in at the top and bottom once and stay. Added last so saved numbers keep their meaning.</summary>
    CinemaBars = 14,

    // Number 15 was a Corners glow, removed before release; it stays unused.

    /// <summary>Blossoms opening in the four corners, then fading and opening again.</summary>
    CornerBlooms = 16,

    /// <summary>Sword cuts slash along the edges one after another, then stay.</summary>
    BladeCuts = 17,

    /// <summary>Stars light up and join into a chain round the screen, then stay.</summary>
    Constellation = 18,

    /// <summary>The constellation that keeps moving: stars drift and twinkle and a brighter patch travels round.</summary>
    ConstellationDrift = 19,

    // Numbers 20 and 21 were Frost and Silk ribbon, removed before release; they stay unused.

    /// <summary>Large layered flowers open in the corners, turn and breathe.</summary>
    Bloom = 22,

    /// <summary>A thin veil of blowing sand, faintest in the middle.</summary>
    Sandstorm = 23,

    /// <summary>Loose petals blow across the whole screen.</summary>
    PetalGust = 24,

    /// <summary>Soft mist rolls along the edges.</summary>
    Mist = 25,

    /// <summary>Blade cuts that never stop, flashing along each edge in turn.</summary>
    BladeFlurry = 26,

    /// <summary>Comic-book action lines burst inwards and flicker.</summary>
    SpeedLines = 27,

    /// <summary>One flat tint over the whole screen.</summary>
    WholeScreen = 28,

    /// <summary>Dark branches grow along the edges and burst into flower, then stay.</summary>
    BlossomBranch = 29,

    /// <summary>Three thorny vines twist together all the way round, then stay.</summary>
    ThornBriar = 30,

    /// <summary>Bamboo stalks shoot up both sides and leaf out at the top, then stay.</summary>
    BambooGrove = 31,

    /// <summary>Fine lines with a fan in each corner, drawn in once.</summary>
    GildedDeco = 32,

    /// <summary>Slashes tear round the edges, again and again.</summary>
    ChaosClaws = 33,

    // Number 34 was Chaos rend, removed before release; it stays unused.

    /// <summary>Six slashes pile up in the middle, then burn out.</summary>
    ChaosBurst = 35,

    /// <summary>Specks of ice drift by and catch the light.</summary>
    DiamondDust = 36,

    /// <summary>Black birds stream across and shed feathers.</summary>
    RavenFlock = 37,

    /// <summary>A crisp flat line round the screen. Added last so saved numbers keep their meaning.</summary>
    SolidFrame = 38,

    /// <summary>A thin bright line with a soft halo round the screen. Added last so saved numbers keep their meaning.</summary>
    NeonFrame = 39,

    /// <summary>An L-shaped mark in each corner. Added last so saved numbers keep their meaning.</summary>
    CornerMarks = 40,

    /// <summary>A paper talisman is painted with a star, then blows apart; again and again.</summary>
    TalismanBurst = 41,

    /// <summary>The same talisman burns through from the star, leaving a glowing ember edge.</summary>
    TalismanBurn = 42,

    /// <summary>Dust spirals into a growing star, which shrinks to a dot and explodes; again and again.</summary>
    CollapsingStar = 43,

    /// <summary>A magic circle is written rune by rune, spins up, pulls tight and goes off.</summary>
    SpellCircle = 44,

    /// <summary>A clock's hand sweeps to twelve and the face breaks into slices.</summary>
    LastSecond = 45,
}

/// <summary>How the screen glow's strength moves while it lasts.</summary>
public enum ScreenGlowMotion
{
    /// <summary>Holds steady at its strength.</summary>
    Steady,

    /// <summary>Breathes in and out.</summary>
    Pulse,

    /// <summary>Beats twice, then rests.</summary>
    Heartbeat,

    // Number 3 was Double flash, since removed; it stays unused so saved numbers keep their meaning (a saved 3 loads as Steady).

    /// <summary>Starts faint and gets stronger the longer it lasts.</summary>
    Ramp = 4,

    /// <summary>Rises slowly, then drops fast; again and again. Added last so saved numbers keep their meaning.</summary>
    Swell = 5,

    /// <summary>Drifts in strength slowly and irregularly, differently each time it starts. Added last so saved numbers keep their meaning.</summary>
    Wander = 6,

    /// <summary>Starts at full strength and gets fainter: <see cref="Ramp"/> backwards. Added last so saved numbers keep their meaning.</summary>
    RampDown = 7,
}

/// <summary>What a motion that plays in cycles a number of times does after the last one.</summary>
public enum ScreenGlowAfter
{
    /// <summary>Settles at its strength and holds there.</summary>
    Steady = 0,

    /// <summary>Settles at its strength, then gets fainter like <see cref="ScreenGlowMotion.RampDown"/>.</summary>
    RampDown = 1,
}

/// <summary>What the motions do, for the settings pages.</summary>
public static class ScreenGlowMotions
{
    /// <summary>Ramp up or ramp down, so it has a ramp time.</summary>
    public static bool IsRamp(ScreenGlowMotion motion) => motion is ScreenGlowMotion.Ramp or ScreenGlowMotion.RampDown;

    /// <summary>The motion repeats (pulse, heartbeat, swell and snap, wander), so it has a speed; steady and ramp up do not.</summary>
    public static bool Repeats(ScreenGlowMotion motion) =>
        motion is ScreenGlowMotion.Pulse or ScreenGlowMotion.Heartbeat or ScreenGlowMotion.Swell or ScreenGlowMotion.Wander;

    /// <summary>The motion has cycles that can be counted (pulse, heartbeat, swell and snap); wander never comes round.</summary>
    public static bool HasCycles(ScreenGlowMotion motion) =>
        motion is ScreenGlowMotion.Pulse or ScreenGlowMotion.Heartbeat or ScreenGlowMotion.Swell;

    /// <summary>The number of cycles to put in a look: 0, for as long as it lasts, where there are none to count.</summary>
    public static int CyclesFor(ScreenGlowMotion motion, int cycles) => HasCycles(motion) ? Math.Max(0, cycles) : 0;

    /// <summary>A ramp is part of it, as the motion itself or after its cycles, so it has a ramp time.</summary>
    public static bool HasRampTime(ScreenGlowMotion motion, int cycles, ScreenGlowAfter after) =>
        IsRamp(motion) || (CyclesFor(motion, cycles) > 0 && after == ScreenGlowAfter.RampDown);
}

/// <summary>How the screen glow looks and moves. The default is the original look: edges, fading out.</summary>
/// <param name="Pattern">Where the colour sits.</param>
/// <param name="Motion">How its strength moves while it lasts (the sweep and the rain move on their own as well).</param>
/// <param name="NoFade">Gone at once when its time is up, instead of fading away (the default).</param>
/// <param name="Hold">Stays at full strength until it is cancelled (a glow until used), the length being its safety limit.</param>
/// <param name="FadeMilliseconds">How long it takes to fade out at the end or when cancelled; 0 is gone at once; unset (the default) the original fade.</param>
/// <param name="Layer">Show it over the screen glow already showing instead of replacing it, so both are on screen (cancelling ends both).</param>
/// <param name="RampMilliseconds">For the ramp motions: how long the climb to full strength (or the drop from it) takes; unset, it runs over the whole glow.</param>
/// <param name="Speed">How fast the repeating motions go, as a multiple of their normal speed (1 is normal); the glow's length and fade are unaffected.</param>
/// <param name="Cycles">For the motions that play in cycles: how many, or 0 (the default) to keep repeating.</param>
/// <param name="After">What follows the last of the <paramref name="Cycles"/>: hold steady or ramp down (over <paramref name="RampMilliseconds"/>).</param>
/// <param name="KeepIfShowing">If a screen glow is already showing, leave it running instead of starting a new one (an early warning that goes on into the ready alert).</param>
public readonly record struct ScreenGlowLook(ScreenGlowPattern Pattern = ScreenGlowPattern.Edges, ScreenGlowMotion Motion = ScreenGlowMotion.Steady, bool Hold = false, bool NoFade = false, int? FadeMilliseconds = null, bool KeepIfShowing = false, int? RampMilliseconds = null, bool Layer = false, double Speed = 1, int? BarPercent = null, bool Repeat = false, ScreenGlowSecond? Second = null, int? FadeInMilliseconds = null, double PatternSpeed = 1, int Corners = (int)ScreenCorners.All, int? SizePercent = null, int Sides = (int)ScreenSides.All, int Cycles = 0, ScreenGlowAfter After = ScreenGlowAfter.Steady);

/// <summary>The second layer of a screen glow, shown along with the first (<see cref="ScreenGlowLimits.Combine"/>).</summary>
public sealed record ScreenGlowSecond(AlertColor Color, double Intensity, TimeSpan Length, ScreenGlowLook Look);

/// <summary>
/// A brief, click-through coloured glow around one box of the game's screen, e.g. a watched skill's quickslot
/// cell (like the Kanna skip effect). Separate from it, <see cref="FlashBorder"/> flashes the screen's edges. Length and strength come from the alert settings
/// unless the caller brings its own (<see cref="GlowTuning"/>).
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
    /// happens, with the length as its safety limit. <paramref name="tuning"/> replaces the alert settings' length,
    /// strength and fade for this glow (null: the settings).
    /// </summary>
    void Flash(ClientRect target, AlertColor color, GlowStyle? style, string? skillId = null, TimeSpan? length = null, GlowTuning? tuning = null);

    /// <summary>
    /// Like <see cref="Flash"/>, but if a glow tagged <paramref name="skillId"/> is already showing it is left running
    /// instead of starting over, so an early warning's glow goes on into the ready alert without a restart.
    /// </summary>
    void FlashOrKeep(ClientRect target, AlertColor color, GlowStyle? style, string skillId, TimeSpan? length = null, GlowTuning? tuning = null) =>
        Flash(target, color, style, skillId, length, tuning);

    /// <summary>
    /// Like <see cref="Flash"/>, but over a glow already showing on the same box instead of replacing it, so both are
    /// on screen. <see cref="Cancel"/> ends both.
    /// </summary>
    void FlashLayered(ClientRect target, AlertColor color, GlowStyle? style, string skillId, TimeSpan? length = null, GlowTuning? tuning = null) =>
        Flash(target, color, style, skillId, length, tuning);

    /// <summary>
    /// Ends the glow tagged with <paramref name="skillId"/> early with a short fade (the user's fade-out time, 50 ms by default), e.g. because the
    /// skill was used. Other glows are untouched; nothing happens if that glow already ended.
    /// </summary>
    void Cancel(string skillId);

    /// <summary>
    /// Flashes <paramref name="color"/> in from the edges of the whole game screen, leaving the middle clear: in almost
    /// at once, then fading out over <paramref name="length"/>. A new one replaces the one showing.
    /// </summary>
    /// <param name="intensity">Peak opacity, 0.1-1.</param>
    void FlashBorder(AlertColor color, double intensity, TimeSpan length);

    /// <summary>The same in the given pattern and motion (services that have only the one look ignore it).</summary>
    void FlashBorder(AlertColor color, double intensity, TimeSpan length, ScreenGlowLook look) => FlashBorder(color, intensity, length);

    /// <summary>Ends the screen border flash early with a short fade; nothing happens if none is showing.</summary>
    void CancelBorder();

    /// <summary>
    /// Keeps a glow round <paramref name="target"/> until <see cref="EndSustained"/>. Calling again with the same tag, box
    /// and look only changes its strength: nothing starts over. It is apart from the other glows, which don't replace it.
    /// </summary>
    /// <param name="strength">Opacity, 0-1.</param>
    /// <param name="speedPercent">How fast the moving styles go; null is the speed set for all glows.</param>
    void Sustain(string tag, ClientRect target, AlertColor color, GlowStyle? style, double strength, int? speedPercent = null) =>
        Flash(target, color, style, tag, TimeSpan.FromHours(1), GlowTuning.From(new AlertSettings()) with { Intensity = strength });

    /// <summary>Fades out what <see cref="Sustain"/> keeps up under this tag.</summary>
    void EndSustained(string tag) => Cancel(tag);
}

/// <summary>Alert sounds. Each thing that makes a sound keeps its own file and volume.</summary>
public interface ISoundService
{
    /// <summary>Plays <paramref name="file"/> (.wav or .mp3), or the built-in sound when it is empty or missing.</summary>
    /// <param name="volume">0 (silent) to 1.</param>
    void Play(string? file = null, double volume = SoundDefaults.Volume);

    /// <summary>Plays one tick of a countdown: <paramref name="file"/>, or the built-in tick (not the alert chime) when it is empty or missing.</summary>
    void PlayTick(string? file = null, double volume = SoundDefaults.Volume) => Play(file, volume);
}

public static class SoundDefaults
{
    /// <summary>The volume setting a sound starts at. The slider still goes to 1.</summary>
    public const double Volume = 0.5;

    /// <summary>The amplitude <see cref="Volume"/> plays at.</summary>
    public const double Amplitude = 0.15;

    private static readonly double Curve = Math.Log(Amplitude) / Math.Log(Volume);

    /// <summary>
    /// The amplitude (0-1) a volume setting plays at. Loudness is heard roughly logarithmically, so the setting isn't
    /// used as the amplitude itself: 0 and 1 are silent and full, and the curve passes through the default.
    /// </summary>
    public static double AmplitudeOf(double volume) => Math.Pow(Clamp(volume), Curve);

    /// <summary>The volume setting that plays at <paramref name="amplitude"/>.</summary>
    public static double VolumeOf(double amplitude) => Math.Pow(Math.Clamp(amplitude, 0, 1), 1 / Curve);

    /// <summary><paramref name="volume"/> in 0-1; anything that isn't a number reads as the default.</summary>
    public static double Clamp(double volume) => double.IsFinite(volume) ? Math.Clamp(volume, 0, 1) : Volume;
}

/// <summary>What a glow preview shows.</summary>
public interface IGlowPreviewChoice : INotifyPropertyChanged
{
    GlowStyle? GlowStyle { get; }

    string GlowColor { get; }

    double GlowIntensity { get; }

    /// <summary>How fast the moving styles go, as <see cref="AlertSettings.GlowSpeedPercent"/>.</summary>
    int GlowSpeedPercent { get; }
}
