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
/// (the dragged spot is kept, so choosing Custom again returns there).
/// </summary>
internal sealed class BannerPosition(ISettingsSection alerts, WidgetLayout layout)
{
    /// <summary>The banner's key in the overlay layout; has a dot, so no module id can clash with it.</summary>
    public const string LayoutKey = "alerts.banner";

    /// <summary>The banner's spot inside a client area of <paramref name="area"/>'s size (pixels relative to its top-left).</summary>
    public BannerAnchor AnchorFor(PixelRect area, double scale = 1) =>
        BannerLayout.Anchor(area.Width, area.Height, BannerMetrics.For(area.Height),
            alerts.Get<AlertSettings>().BannerPlacement, layout.TryGetPosition(LayoutKey), scale);

    /// <summary>Saves the dragged spot (top-left of the placeholder, client-area pixels) and switches to the custom placement.</summary>
    public void MoveTo(PixelPoint topLeft)
    {
        layout.SetPosition(LayoutKey, topLeft);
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
/// skill banner for the current game window) at the banner's current spot, which the player drags to move it.
/// </summary>
internal sealed class BannerEditItem(BannerPosition position) : IEditLayoutItem
{
    public string Id => BannerPosition.LayoutKey;

    public string DisplayName => "Alert banner";

    public (object Preview, PixelPoint Position) CreatePreview(PixelRect clientArea, double pixelScale)
    {
        var scale = pixelScale is > 0 && double.IsFinite(pixelScale) ? pixelScale : 1;
        var anchor = position.AnchorFor(clientArea, scale);
        var preview = BannerService.BuildPreview(BannerMetrics.For(clientArea.Height), scale);
        return (preview, new PixelPoint(anchor.Rect.X, anchor.Rect.Y));
    }

    public void Moved(PixelPoint topLeft) => position.MoveTo(topLeft);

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
