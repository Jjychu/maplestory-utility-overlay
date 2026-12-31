using MapleOverlay.App.Overlay;
using MapleOverlay.Core;
using MapleOverlay.Core.Alerts;
using MapleOverlay.Core.Settings;

namespace MapleOverlay.App.Alerts;

/// <summary>
/// Where the banner goes: a preset placement from the Alerts page, or the spot the player dragged it to in
/// edit-layout mode. The dragged spot is saved in the overlay layout (<c>overlay-layout</c>, under
/// <see cref="LayoutKey"/>, top-left of the placeholder banner in client-area pixels) and dragging sets the
/// placement to <see cref="BannerPlacement.Custom"/>; picking a preset on the Alerts page snaps back to it
/// (the dragged spot is kept, so choosing Custom again returns there). The spot follows the game's client size like
/// a widget's (<see cref="WidgetLayout"/>); the banner's size already does (<see cref="BannerMetrics"/>).
/// </summary>
/// <param name="key">Which banner: its entry in the overlay layout.</param>
/// <param name="ownDefault">
/// For a banner other than the skill banner: where it goes until the player picks or drags a spot. Null for the skill
/// banner, whose placement is the Banners page's skill choice.
/// </param>
/// <param name="kind">Which source the banner is: each has its own settings (the character detection banner has none: only its dragged spot).</param>
internal sealed class BannerPosition(
    ISettingsSection alerts, WidgetLayout layout, string key = BannerPosition.LayoutKey, BannerPlacement? ownDefault = null,
    BannerKind kind = BannerKind.Skill)
{
    /// <summary>The character detection banner's key in the overlay layout.</summary>
    public const string CharacterLayoutKey = "alerts.banner.character";

    /// <summary>The boss bind banner's key in the overlay layout.</summary>
    public const string BossBindLayoutKey = "alerts.banner.bossbind";

    /// <summary>The key of the note that a fight is being recorded.</summary>
    public const string FightLayoutKey = "alerts.banner.fight";

    /// <summary>The banner's key in the overlay layout; has a dot, so no module id can clash with it.</summary>
    public const string LayoutKey = "alerts.banner";

    /// <summary>The summon banner's key in the overlay layout.</summary>
    public const string SummonLayoutKey = "alerts.banner.summons";

    /// <summary>The burst and mini burst ready banner's key in the overlay layout.</summary>
    public const string BurstLayoutKey = "alerts.banner.burst";

    public string Key => key;

    /// <summary>The source of the banner with this layout key, or null.</summary>
    public static BannerKind? KindOf(string key) => key switch
    {
        LayoutKey => BannerKind.Skill,
        SummonLayoutKey => BannerKind.Summon,
        BurstLayoutKey => BannerKind.Burst,
        BossBindLayoutKey => BannerKind.BossBind,
        FightLayoutKey => BannerKind.Fight,
        CharacterLayoutKey => BannerKind.Character,
        _ => null,
    };

    /// <summary>How solid the player set this banner, 0-1, for its placeholder.</summary>
    public double Opacity => BannerService.OpacityOf(alerts.Get<AlertSettings>(), kind);

    /// <summary>The style and colour set for this banner, for its placeholder.</summary>
    public BannerLook Look => BannerLook.Of(alerts.Get<AlertSettings>(), kind);

    internal bool IsSkill => kind == BannerKind.Skill;

    /// <summary>
    /// The player's banner size: a scale on the size that follows the game window, saved with the banner's entry in
    /// the overlay layout (1 = 100 %, also for old files without one). Changing the placement doesn't touch it.
    /// </summary>
    public double Scale => layout.GetScale(key);

    /// <summary>The banner's sizes for a client area like <paramref name="area"/>, with the player's scale applied.</summary>
    public BannerMetrics MetricsFor(PixelRect area) => BannerMetrics.ForScaled(area.Height, Scale);

    /// <summary>The banner's spot inside a client area of <paramref name="area"/>'s size (pixels relative to its top-left).</summary>
    public BannerAnchor AnchorFor(PixelRect area, double scale = 1) =>
        BannerLayout.Anchor(area.Width, area.Height, MetricsFor(area),
            Placement, Spot(area), scale);

    /// <summary>The dragged spot converted to a client area of <paramref name="area"/>'s size, if there is one.</summary>
    private PixelPoint? Spot(PixelRect area)
    {
        var scale = Scale;
        return layout.TryGetPosition(key, area, reference =>
        {
            var metrics = BannerMetrics.ForScaled(reference.Height, scale);
            return (metrics.MinWidth, metrics.Height);
        });
    }

    /// <summary>Saves the banner's scale (clamped to 50-400 %), keeping the placement and any dragged spot.</summary>
    /// <param name="area">The game's client area, used to store the current spot if nothing is saved yet (it is only used with Custom).</param>
    public void ResizeTo(double scale, PixelRect area)
    {
        // Which third the spot belongs to depends on the banner's size, so save it for this window size first:
        // otherwise a resize at another resolution could move it.
        if (Spot(area) is { } spot)
        {
            layout.SetPosition(key, spot, area);
        }
        var anchor = AnchorFor(area);
        layout.SetScale(key, scale, new PixelPoint(anchor.Rect.X, anchor.Rect.Y), area);
    }

    private BannerSourceSettings? Source(AlertSettings settings) => kind switch
    {
        BannerKind.Summon => settings.SummonBanner,
        BannerKind.Burst => settings.BurstBanner,
        BannerKind.BossBind => settings.BossBindBanner,
        BannerKind.Fight => settings.FightBanner,
        _ => null,
    };

    public BannerPlacement Placement
    {
        get
        {
            if (ownDefault is not { } fallback)
            {
                return alerts.Get<AlertSettings>().BannerPlacement;
            }
            var picked = Source(alerts.Get<AlertSettings>())?.Placement;
            return picked ?? (layout.TryGetPosition(key, default) is null ? fallback : BannerPlacement.Custom);
        }
    }

    /// <summary>Picks this banner's placement (the character detection banner has none to pick, only its dragged spot).</summary>
    public void SetPlacement(BannerPlacement? placement)
    {
        if (kind is BannerKind.Character)
        {
            return;
        }
        var settings = alerts.Get<AlertSettings>();
        if (kind == BannerKind.Skill)
        {
            if (placement is { } p && settings.BannerPlacement != p)
            {
                settings.BannerPlacement = p;
                alerts.Set(settings);
            }
            return;
        }
        settings.SplitBannerSources();
        var source = Source(settings)!;
        if (source.Placement != placement)
        {
            source.Placement = placement;
            if (kind == BannerKind.BossBind)
            {
                settings.BossBindBanner = source;
            }
            else if (kind == BannerKind.Fight)
            {
                settings.FightBanner = source;
            }
            alerts.Set(settings);
        }
    }

    /// <summary>The banner's own placement choice as saved (null: none yet), for edit mode's Cancel.</summary>
    internal BannerPlacement? PickedPlacement =>
        kind == BannerKind.Skill ? alerts.Get<AlertSettings>().BannerPlacement
        : kind == BannerKind.Character ? null
        : Source(alerts.Get<AlertSettings>())?.Placement;

    /// <summary>Saves the dragged spot (top-left of the placeholder, client-area pixels) and switches to the custom placement.</summary>
    /// <param name="area">The game's client area the spot is in.</param>
    public void MoveTo(PixelPoint topLeft, PixelRect area = default)
    {
        layout.SetPosition(key, topLeft, area);
        SetPlacement(BannerPlacement.Custom);
    }
}

/// <summary>
/// The banner in edit-layout mode: a placeholder banner ("Available" with a blank icon frame, the size of a real
/// skill banner for the current game window) at the banner's current spot, which the player drags to move it and
/// resizes with the corner grip. The preview is built at 100 % and the overlay shows it at the saved scale (as it
/// does for widgets), so the grip's readout and limits work the same way.
/// </summary>
internal sealed class BannerEditItem(
    BannerPosition position, string displayName = "Skill Notifier Banner", string previewText = "Available") : IEditLayoutItem
{
    private PixelRect _area;

    public string Id => position.Key;

    public string DisplayName => displayName;

    public bool Resizable => true;

    public bool Combinable => true;

    public double Scale => position.Scale;

    public (object Preview, PixelPoint Position) CreatePreview(PixelRect clientArea, double pixelScale)
    {
        _area = clientArea;
        var scale = pixelScale is > 0 && double.IsFinite(pixelScale) ? pixelScale : 1;
        var anchor = position.AnchorFor(clientArea, scale);
        var preview = BannerService.BuildPreview(BannerMetrics.For(clientArea.Height), scale, previewText, position.Look);
        return (BannerService.AtOpacity(preview, position.Opacity), new PixelPoint(anchor.Rect.X, anchor.Rect.Y));
    }

    public void Moved(PixelPoint topLeft) => position.MoveTo(topLeft, _area);

    public void Resized(double scale) => position.ResizeTo(scale, _area);

    public Action Snapshot()
    {
        var placement = position.PickedPlacement;
        return () => position.SetPlacement(placement);
    }

    /// <summary>The skill banner goes back to its default preset; the others to "no choice", so they sit at their starting spot again.</summary>
    public void Reset() => position.SetPlacement(position.IsSkill ? new AlertSettings().BannerPlacement : null);

    /// <summary>A plain dark square standing in for a skill icon in the placeholder.</summary>
    internal static TemplateImageData PlaceholderIcon()
    {
        const int size = 8;
        var bgra = new byte[size * size * 4];
        for (var i = 0; i < bgra.Length; i += 4)
        {
            (bgra[i], bgra[i + 1], bgra[i + 2], bgra[i + 3]) = ((byte)0x60, (byte)0x54, (byte)0x48, (byte)0xFF);
        }
        return new TemplateImageData(size, size, bgra);
    }
}
