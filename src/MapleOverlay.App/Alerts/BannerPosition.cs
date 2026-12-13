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
internal sealed class BannerPosition(ISettingsSection alerts, WidgetLayout layout)
{
    /// <summary>The banner's key in the overlay layout; has a dot, so no module id can clash with it.</summary>
    public const string LayoutKey = "alerts.banner";

    /// <summary>
    /// The player's banner size: a scale on the size that follows the game window, saved with the banner's entry in
    /// the overlay layout (1 = 100 %, also for old files without one). Changing the placement doesn't touch it.
    /// </summary>
    public double Scale => layout.GetScale(LayoutKey);

    /// <summary>The banner's sizes for a client area like <paramref name="area"/>, with the player's scale applied.</summary>
    public BannerMetrics MetricsFor(PixelRect area) => BannerMetrics.ForScaled(area.Height, Scale);

    /// <summary>The banner's spot inside a client area of <paramref name="area"/>'s size (pixels relative to its top-left).</summary>
    public BannerAnchor AnchorFor(PixelRect area, double scale = 1) =>
        BannerLayout.Anchor(area.Width, area.Height, MetricsFor(area),
            alerts.Get<AlertSettings>().BannerPlacement, Spot(area), scale);

    /// <summary>The dragged spot converted to a client area of <paramref name="area"/>'s size, if there is one.</summary>
    private PixelPoint? Spot(PixelRect area)
    {
        var scale = Scale;
        return layout.TryGetPosition(LayoutKey, area, reference =>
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
            layout.SetPosition(LayoutKey, spot, area);
        }
        var anchor = AnchorFor(area);
        layout.SetScale(LayoutKey, scale, new PixelPoint(anchor.Rect.X, anchor.Rect.Y), area);
    }

    public BannerPlacement Placement => alerts.Get<AlertSettings>().BannerPlacement;

    public void SetPlacement(BannerPlacement placement)
    {
        var settings = alerts.Get<AlertSettings>();
        if (settings.BannerPlacement != placement)
        {
            settings.BannerPlacement = placement;
            alerts.Set(settings);
        }
    }

    /// <summary>Saves the dragged spot (top-left of the placeholder, client-area pixels) and switches to the custom placement.</summary>
    /// <param name="area">The game's client area the spot is in.</param>
    public void MoveTo(PixelPoint topLeft, PixelRect area = default)
    {
        layout.SetPosition(LayoutKey, topLeft, area);
        var settings = alerts.Get<AlertSettings>();
        if (settings.BannerPlacement != BannerPlacement.Custom)
        {
            settings.BannerPlacement = BannerPlacement.Custom;
            alerts.Set(settings);
        }
    }
}

/// <summary>
/// The banner in edit-layout mode: a placeholder banner ("Available" with a blank icon frame, the size of a real
/// skill banner for the current game window) at the banner's current spot, which the player drags to move it and
/// resizes with the corner grip. The preview is built at 100 % and the overlay shows it at the saved scale (as it
/// does for widgets), so the grip's readout and limits work the same way.
/// </summary>
internal sealed class BannerEditItem(BannerPosition position) : IEditLayoutItem
{
    private PixelRect _area;

    public string Id => BannerPosition.LayoutKey;

    public string DisplayName => "Alert banner";

    public bool Resizable => true;

    public double Scale => position.Scale;

    public (object Preview, PixelPoint Position) CreatePreview(PixelRect clientArea, double pixelScale)
    {
        _area = clientArea;
        var scale = pixelScale is > 0 && double.IsFinite(pixelScale) ? pixelScale : 1;
        var anchor = position.AnchorFor(clientArea, scale);
        var preview = BannerService.BuildPreview(BannerMetrics.For(clientArea.Height), scale);
        return (preview, new PixelPoint(anchor.Rect.X, anchor.Rect.Y));
    }

    public void Moved(PixelPoint topLeft) => position.MoveTo(topLeft, _area);

    public void Resized(double scale) => position.ResizeTo(scale, _area);

    public Action Snapshot()
    {
        var placement = position.Placement;
        return () => position.SetPlacement(placement);
    }

    public void Reset() => position.SetPlacement(new AlertSettings().BannerPlacement);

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
