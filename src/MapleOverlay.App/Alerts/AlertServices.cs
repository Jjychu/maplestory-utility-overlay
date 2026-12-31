using System.Windows;
using System.Windows.Forms;
using MapleOverlay.App.Overlay;
using MapleOverlay.Core;
using MapleOverlay.Core.Alerts;
using MapleOverlay.Core.Settings;

namespace MapleOverlay.App.Alerts;

/// <summary>The glow card's choices at one moment (the banner has its own page); other alert settings are left alone.</summary>
internal sealed class AlertSnapshot(ISettingsSection settings) : IDefaultsSnapshot
{
    private readonly Values _then = Read(settings.Get<AlertSettings>());

    public bool Changed => Read(settings.Get<AlertSettings>()) != _then;

    public void Restore()
    {
        var now = settings.Get<AlertSettings>();
        (now.GlowStyle, now.FlashMilliseconds, now.FlashIntensity, now.GlowStopFadeMilliseconds, now.GlowSpeedPercent) =
            (_then.Style, _then.Length, _then.Strength, _then.Fade, _then.Speed);
        settings.Set(now);
    }

    private static Values Read(AlertSettings s) => new(
        s.GlowStyle, s.FlashMilliseconds, s.FlashIntensity, s.GlowStopFadeMilliseconds, s.GlowSpeedPercent);

    private sealed record Values(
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

    private IBannerService? _characterBanner;

    /// <summary>The character detection note's banner: its own spot (edit layout) and fixed time and size, no settings.</summary>
    public IBannerService CharacterBanner => _characterBanner ?? Banner;

    private IBannerService? _bossBindBanner;

    /// <summary>The boss bind warning's banner: its own card on the Banners page (spot, time, how banners combine).</summary>
    public IBannerService BossBindBanner => _bossBindBanner ?? Banner;

    private IBannerService? _fightBanner;

    /// <summary>The note that a fight is being recorded: its own card on the Banners page.</summary>
    public IBannerService FightBanner => _fightBanner ?? Banner;

    public IFlashService Flash { get; } = flash ?? throw new ArgumentNullException(nameof(flash));

    public ISoundService Sound { get; } = sound ?? throw new ArgumentNullException(nameof(sound));

    private ScreenEffectPresets? _screenEffectPresets;

    private Func<BannerKind, object>? _bannerCard;
    private Func<IGlowDefaultsChoice?, Action<GlowSetting>?, object>? _glowCard;
    private Func<IDefaultsSnapshot>? _snapshot;

    /// <summary>Starts edit layout (the banner card's "Edit"); set by the App.</summary>
    public Action? EditLayoutRequested { get; set; }

    /// <summary>The skill notifier's banner card (the first of <see cref="CreateBannerCards"/>).</summary>
    public object? CreateBannerSettingsView() => _bannerCard?.Invoke(BannerKind.Skill);

    /// <summary>The Banners page's cards, one per source: Skill notifier, Summons, Burst and Mini burst, Boss bind, Damage Graph; then how combined ones share a spot.</summary>
    public IReadOnlyList<System.Windows.Controls.Expander> CreateBannerCards()
    {
        _shownCards = _bannerCard is null ? [] : [.. new[] { BannerKind.Skill, BannerKind.Summon, BannerKind.Burst, BannerKind.BossBind, BannerKind.Fight }.Select(k => (System.Windows.Controls.Expander)_bannerCard(k)), .. _combinedCard is null ? [] : new[] { _combinedCard() }];
        RefreshCombined();
        return _shownCards;
    }

    private Func<CombinedBannersCard>? _combinedCard;
    private IReadOnlyList<System.Windows.Controls.Expander> _shownCards = [];

    /// <summary>Takes a group of combined banners apart, by one of their layout keys; set by the App.</summary>
    public Action<string>? SeparateRequested { get; set; }

    /// <summary>Banners were combined or separated: the open page's cards show it.</summary>
    public void RefreshCombined() => _shownCards.OfType<CombinedBannersCard>().FirstOrDefault()?.ShowGroups();

    public object? CreateGlowSettingsView(IGlowDefaultsChoice? skillDefaults = null, Action<GlowSetting>? applyToAll = null) =>
        _glowCard?.Invoke(skillDefaults, applyToAll);

    public IDefaultsSnapshot? SnapshotDefaults() => _snapshot?.Invoke();

    public object? CreateSoundOptions(ISoundChoice choice, string name) => new SoundOptionsView(choice, Sound, name);

    public object? CreateColorOptions(IGlowColorChoice choice, IRecentColors recent, IReadOnlyList<string>? presets = null, IIconSource? icon = null) =>
        new ColorOptionsView(choice, recent, presets, icon);

    public object? CreateScreenGlowOptions(IScreenGlowChoice choice, IRecentColors recent, IIconSource? icon = null) =>
        new ScreenGlowOptionsView(choice, recent, _screenEffectPresets, icon);

    public void ManageEffects()
    {
        var dialog = new EffectManagerDialog();
        if (System.Windows.Application.Current?.Windows.OfType<System.Windows.Window>().FirstOrDefault(w => w.IsActive) is { } owner)
        {
            dialog.Owner = owner;
            dialog.WindowStartupLocation = System.Windows.WindowStartupLocation.CenterOwner;
        }
        dialog.ShowDialog();
    }

    public object? CreateGlowPreview(IGlowPreviewChoice choice) => new GlowPreview(choice);

    private Func<GlowTuning>? _glowDefaults;
    private Func<GlowStyle>? _defaultGlowStyle;

    public GlowStyle DefaultGlowStyle => _defaultGlowStyle?.Invoke() ?? GlowStyle.SoftGlow;


    public GlowTuning GlowDefaults => _glowDefaults?.Invoke() ?? GlowTuning.From(new AlertSettings());

    /// <summary>The banner's placeholder for edit-layout mode (set by <see cref="Create"/>), so the player can drag it.</summary>
    public IEditLayoutItem? BannerEditItem { get; private init; }

    /// <summary>The summon banner's placeholder for edit-layout mode (set by <see cref="Create"/>).</summary>
    public IEditLayoutItem? SummonBannerEditItem { get; private init; }

    /// <summary>The character detection banner's placeholder for edit-layout mode (set by <see cref="Create"/>).</summary>
    public IEditLayoutItem? CharacterBannerEditItem { get; private init; }

    /// <summary>The boss bind banner's placeholder for edit-layout mode (set by <see cref="Create"/>).</summary>
    public IEditLayoutItem? BossBindBannerEditItem { get; private init; }

    /// <summary>The placeholder of the note that a fight is being recorded (set by <see cref="Create"/>).</summary>
    public IEditLayoutItem? FightBannerEditItem { get; private init; }

    /// <summary>The burst and mini burst banner's placeholder for edit-layout mode (set by <see cref="Create"/>).</summary>
    public IEditLayoutItem? BurstBannerEditItem { get; private init; }

    /// <summary>
    /// Builds the real services and their settings cards. Call once on the UI thread. <paramref name="gameWindow"/> gives the area alerts cover; without a visible game window
    /// they use the primary monitor. <paramref name="layout"/> is the overlay layout, where a banner dragged in
    /// edit-layout mode keeps its spot. <paramref name="gameFocus"/> lets glows and banners go when the game loses focus (null:
    /// glows and banners ignore focus); sounds never look at it. <paramref name="screenEffectPresets"/> holds the player's
    /// screen effect presets (null: the screen effect panel has no preset row).
    /// </summary>
    public static AlertServices Create(
        ISettingsSection settings, IGameWindowTracker gameWindow, WidgetLayout layout, IGameFocus? gameFocus = null,
        ISettingsSection? screenEffectPresets = null)
    {
        ArgumentNullException.ThrowIfNull(settings);
        ArgumentNullException.ThrowIfNull(layout);
        ArgumentNullException.ThrowIfNull(gameWindow);

        var dispatcher = System.Windows.Threading.Dispatcher.CurrentDispatcher;
        PixelRect Area() => gameWindow.State.CanOverlay ? gameWindow.State.ClientBounds : PrimaryMonitor();
        var bannerPosition = new BannerPosition(settings, layout);
        // Just below the middle until dragged; the skill banner starts just above it.
        var summonPosition = new BannerPosition(
            settings, layout, BannerPosition.SummonLayoutKey, BannerPlacement.BelowCenter, BannerKind.Summon);
        // At the top, away from the two others, until dragged.
        var burstPosition = new BannerPosition(
            settings, layout, BannerPosition.BurstLayoutKey, BannerPlacement.TopCenter, BannerKind.Burst);
        // Low in the middle, clear of the others, until dragged.
        var characterPosition = new BannerPosition(
            settings, layout, BannerPosition.CharacterLayoutKey, BannerPlacement.BottomCenter, BannerKind.Character);
        // Above the middle, clear of the others, until dragged.
        var bossBindPosition = new BannerPosition(
            settings, layout, BannerPosition.BossBindLayoutKey, BannerPlacement.TopCenter, BannerKind.BossBind);
        // In a corner, away from the alerts, until dragged.
        var fightPosition = new BannerPosition(
            settings, layout, BannerPosition.FightLayoutKey, BannerPlacement.TopRight, BannerKind.Fight);
        // First load after banners got settings per source: the summon and burst banners start from the shared values.
        var saved = settings.Get<AlertSettings>();
        var split = saved.SplitBannerSources();
        // A banner the player already dragged is on its custom spot (the card shows that).
        if (saved.SummonBanner.Placement is null && layout.TryGetPosition(BannerPosition.SummonLayoutKey, default) is not null)
        {
            saved.SummonBanner.Placement = BannerPlacement.Custom;
            split = true;
        }
        if (saved.BurstBanner.Placement is null && layout.TryGetPosition(BannerPosition.BurstLayoutKey, default) is not null)
        {
            saved.BurstBanner.Placement = BannerPlacement.Custom;
            split = true;
        }
        if (saved.BossBindBanner.Placement is null && layout.TryGetPosition(BannerPosition.BossBindLayoutKey, default) is not null)
        {
            var bind = saved.BossBindBanner;
            bind.Placement = BannerPlacement.Custom;
            saved.BossBindBanner = bind;
            split = true;
        }
        if (split)
        {
            settings.Set(saved);
        }
        var flash = new FlashService(settings, Area, dispatcher, gameFocus);
        gameWindow.Changed += (_, _) => flash.AreaChanged();
        var services = new AlertServices(
            new BannerService(settings, Area, dispatcher, bannerPosition, gameFocus),
            new CellGlowGate(flash, () => gameWindow.State.CanOverlay),
            new SoundService(new SystemSoundBackend()))
        {
            BannerEditItem = new BannerEditItem(bannerPosition),
            SummonBannerEditItem = new BannerEditItem(summonPosition, "Summon Banner", "Summon ending"),
            BurstBannerEditItem = new BannerEditItem(burstPosition, "Burst Banner", "Burst ready"),
            CharacterBannerEditItem = new BannerEditItem(characterPosition, "Character Detection Banner", "Switched to your character"),
            BossBindBannerEditItem = new BannerEditItem(bossBindPosition, "Boss Bind Banner", "Boss bind ending in 3s"),
            FightBannerEditItem = new BannerEditItem(fightPosition, "Damage Graph Banner", "Logging this fight"),
        };
        services._screenEffectPresets = screenEffectPresets is null ? null : new ScreenEffectPresets(screenEffectPresets);
        services._burstBanner = new BannerService(settings, Area, dispatcher, burstPosition, gameFocus, BannerKind.Burst);
        services._characterBanner = new BannerService(settings, Area, dispatcher, characterPosition, gameFocus, BannerKind.Character);
        services._bossBindBanner = new BannerService(settings, Area, dispatcher, bossBindPosition, gameFocus, BannerKind.BossBind);
        services._fightBanner = new BannerService(settings, Area, dispatcher, fightPosition, gameFocus, BannerKind.Fight);
        services._summonBanner = new BannerService(settings, Area, dispatcher, summonPosition, gameFocus, BannerKind.Summon);
        (BannerPosition Position, BannerService Service, BannerKind Kind)[] banners =
        [
            (bannerPosition, (BannerService)services.Banner, BannerKind.Skill), (summonPosition, (BannerService)services.SummonBanner, BannerKind.Summon),
            (burstPosition, (BannerService)services.BurstBanner, BannerKind.Burst), (bossBindPosition, (BannerService)services.BossBindBanner, BannerKind.BossBind),
            (fightPosition, (BannerService)services.FightBanner, BannerKind.Fight), (characterPosition, (BannerService)services.CharacterBanner, BannerKind.Character),
        ];
        foreach (var (position, service, _) in banners)
        {
            service.Group = () => layout.GroupOf(position.Key) is { Count: > 1 } group
                ? (banners.FirstOrDefault(b => b.Position.Key == group[0]).Service ?? service, true)
                : (service, false);
        }
        services._combinedCard = () => new CombinedBannersCard(
            settings,
            () => [.. layout.Groups.Select(g => (IReadOnlyList<CombinedBanner>)[.. g.SelectMany(key => banners.Where(b => b.Position.Key == key)).Select(b => new CombinedBanner(b.Position.Key, b.Kind, b.Service))])],
            () => services.EditLayoutRequested?.Invoke(),
            key => services.SeparateRequested?.Invoke(key),
            () => services._shownCards.OfType<BannerSettingsCard>());
        services._glowDefaults = () => GlowTuning.From(settings.Get<AlertSettings>());
        services._defaultGlowStyle = () => settings.Get<AlertSettings>().GlowStyle;
        services._bannerCard = kind => new BannerSettingsCard(
            settings,
            kind switch { BannerKind.Summon => services.SummonBanner, BannerKind.Burst => services.BurstBanner, BannerKind.BossBind => services.BossBindBanner, BannerKind.Fight => services.FightBanner, _ => services.Banner },
            () => services.EditLayoutRequested?.Invoke(),
            kind);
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
