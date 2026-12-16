using System.Windows;
using System.Windows.Forms;
using MapleOverlay.App.Overlay;
using MapleOverlay.Core;
using MapleOverlay.Core.Alerts;
using MapleOverlay.Core.Settings;

namespace MapleOverlay.App.Alerts;

/// <summary>The banner and glow cards' choices at one moment; other alert settings are left alone.</summary>
internal sealed class AlertSnapshot(ISettingsSection settings) : IDefaultsSnapshot
{
    private readonly Values _then = Read(settings.Get<AlertSettings>());

    public bool Changed => Read(settings.Get<AlertSettings>()) != _then;

    public void Restore()
    {
        var now = settings.Get<AlertSettings>();
        (now.BannerPlacement, now.BannerCombine, now.BannerRepeat, now.BannerSeconds) =
            (_then.Placement, _then.Combine, _then.Repeat, _then.Seconds);
        (now.GlowStyle, now.FlashMilliseconds, now.FlashIntensity, now.GlowStopFadeMilliseconds, now.GlowSpeedPercent) =
            (_then.Style, _then.Length, _then.Strength, _then.Fade, _then.Speed);
        settings.Set(now);
    }

    private static Values Read(AlertSettings s) => new(
        s.BannerPlacement, s.BannerCombine, s.BannerRepeat, s.BannerSeconds,
        s.GlowStyle, s.FlashMilliseconds, s.FlashIntensity, s.GlowStopFadeMilliseconds, s.GlowSpeedPercent);

    private sealed record Values(
        BannerPlacement Placement, BannerCombine Combine, BannerRepeat Repeat, double Seconds,
        GlowStyle Style, int Length, double Strength, int Fade, int Speed);
}

/// <summary>The App's <see cref="IAlertServices"/>, shared by every module.</summary>
internal sealed class AlertServices(IBannerService banner, IFlashService flash, ISoundService sound) : IAlertServices
{
    public IBannerService Banner { get; } = banner ?? throw new ArgumentNullException(nameof(banner));

    private IBannerService? _summonBanner;

    public IBannerService SummonBanner => _summonBanner ?? Banner;

    private IBannerService? _burstBanner;

    public IBannerService BurstBanner => _burstBanner ?? Banner;

    public IFlashService Flash { get; } = flash ?? throw new ArgumentNullException(nameof(flash));

    public ISoundService Sound { get; } = sound ?? throw new ArgumentNullException(nameof(sound));

    private Func<object>? _bannerCard;
    private Func<IGlowDefaultsChoice?, Action<GlowSetting>?, object>? _glowCard;
    private Func<IDefaultsSnapshot>? _snapshot;

    /// <summary>Starts edit layout (the banner card's "Edit"); set by the App.</summary>
    public Action? EditLayoutRequested { get; set; }

    public object? CreateBannerSettingsView() => _bannerCard?.Invoke();

    public object? CreateGlowSettingsView(IGlowDefaultsChoice? skillDefaults = null, Action<GlowSetting>? applyToAll = null) =>
        _glowCard?.Invoke(skillDefaults, applyToAll);

    public IDefaultsSnapshot? SnapshotDefaults() => _snapshot?.Invoke();

    public object? CreateSoundOptions(ISoundChoice choice) => new SoundOptionsView(choice, Sound);

    public object? CreateColorOptions(IGlowColorChoice choice, IRecentColors recent) => new ColorOptionsView(choice, recent);

    public object? CreateGlowPreview(IGlowPreviewChoice choice) => new GlowPreview(choice);

    private Func<GlowTuning>? _glowDefaults;
    private Func<GlowStyle>? _defaultGlowStyle;

    public GlowStyle DefaultGlowStyle => _defaultGlowStyle?.Invoke() ?? GlowStyle.SoftGlow;


    public GlowTuning GlowDefaults => _glowDefaults?.Invoke() ?? GlowTuning.From(new AlertSettings());

    /// <summary>The banner's placeholder for edit-layout mode (set by <see cref="Create"/>), so the player can drag it.</summary>
    public IEditLayoutItem? BannerEditItem { get; private init; }

    /// <summary>The summon banner's placeholder for edit-layout mode (set by <see cref="Create"/>).</summary>
    public IEditLayoutItem? SummonBannerEditItem { get; private init; }

    /// <summary>The burst and mini burst banner's placeholder for edit-layout mode (set by <see cref="Create"/>).</summary>
    public IEditLayoutItem? BurstBannerEditItem { get; private init; }

    /// <summary>
    /// Builds the real services and their settings cards. Call once on the UI thread. <paramref name="gameWindow"/> gives the area alerts cover; without a visible game window
    /// they use the primary monitor. <paramref name="layout"/> is the overlay layout, where a banner dragged in
    /// edit-layout mode keeps its spot. <paramref name="gameFocus"/> lets glows and banners go when the game loses focus (null:
    /// glows and banners ignore focus); sounds never look at it.
    /// </summary>
    public static AlertServices Create(
        ISettingsSection settings, IGameWindowTracker gameWindow, WidgetLayout layout, IGameFocus? gameFocus = null)
    {
        ArgumentNullException.ThrowIfNull(settings);
        ArgumentNullException.ThrowIfNull(layout);
        ArgumentNullException.ThrowIfNull(gameWindow);

        var dispatcher = System.Windows.Threading.Dispatcher.CurrentDispatcher;
        PixelRect Area() => gameWindow.State.CanOverlay ? gameWindow.State.ClientBounds : PrimaryMonitor();
        var bannerPosition = new BannerPosition(settings, layout);
        // Just below the middle until dragged; the skill banner starts just above it.
        var summonPosition = new BannerPosition(
            settings, layout, BannerPosition.SummonLayoutKey, BannerPlacement.BelowCenter);
        // At the top, away from the two others, until dragged.
        var burstPosition = new BannerPosition(
            settings, layout, BannerPosition.BurstLayoutKey, BannerPlacement.TopCenter);
        var flash = new FlashService(settings, Area, dispatcher, gameFocus);
        gameWindow.Changed += (_, _) => flash.AreaChanged();
        var services = new AlertServices(
            new BannerService(settings, Area, dispatcher, bannerPosition, gameFocus),
            new CellGlowGate(flash, () => gameWindow.State.CanOverlay),
            new SoundService(new SystemSoundBackend()))
        {
            BannerEditItem = new BannerEditItem(bannerPosition),
            SummonBannerEditItem = new BannerEditItem(summonPosition, "Summon banner", "Summon ending"),
            BurstBannerEditItem = new BannerEditItem(burstPosition, "Burst banner", "Burst ready"),
        };
        services._burstBanner = new BannerService(settings, Area, dispatcher, burstPosition, gameFocus, BannerKind.Burst);
        services._summonBanner = new BannerService(settings, Area, dispatcher, summonPosition, gameFocus, BannerKind.Summon);
        services._glowDefaults = () => GlowTuning.From(settings.Get<AlertSettings>());
        services._defaultGlowStyle = () => settings.Get<AlertSettings>().GlowStyle;
        services._bannerCard = () => new BannerSettingsCard(settings, services.Banner, () => services.EditLayoutRequested?.Invoke());
        services._glowCard = (skillDefaults, applyToAll) => new GlowSettingsCard(
            settings, services.Flash, () => TestGlowTarget(Area()), skillDefaults, applyToAll);
        services._snapshot = () => new AlertSnapshot(settings);
        return services;
    }

    /// <summary>Where the "Test glow" button glows: an icon-sized box (48 px) in the middle of the area, in client-area pixels.</summary>
    internal static ClientRect TestGlowTarget(PixelRect area)
    {
        const int size = 48;
        return new ClientRect(Math.Max(0, (area.Width - size) / 2), Math.Max(0, (area.Height - size) / 2), size, size);
    }

    private static PixelRect PrimaryMonitor()
    {
        var bounds = Screen.PrimaryScreen?.Bounds ?? new System.Drawing.Rectangle(0, 0, 1280, 720);
        return new PixelRect(bounds.X, bounds.Y, bounds.Width, bounds.Height);
    }
}
