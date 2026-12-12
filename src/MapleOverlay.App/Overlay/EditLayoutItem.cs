namespace MapleOverlay.App.Overlay;

/// <summary>
/// Something that isn't a module widget but can be moved in edit-layout mode (e.g. the alert banner). While the
/// layout is being edited the overlay shows its preview as a draggable placeholder (name tag and outline like a
/// widget, no resize grip); when the player drops it, <see cref="Moved"/> gets the new spot. It is not shown
/// outside edit-layout mode, and it stores its position itself.
/// </summary>
internal interface IEditLayoutItem
{
    /// <summary>The id the overlay hosts the preview under; must not be a module id (use a dot, e.g. <c>alerts.banner</c>).</summary>
    string Id { get; }

    string DisplayName { get; }

    /// <summary>
    /// The preview (a WPF element sized for an overlay at <paramref name="pixelScale"/> physical pixels per unit) and
    /// where it goes: its top-left in physical pixels from the client area's top-left.
    /// </summary>
    (object Preview, PixelPoint Position) CreatePreview(PixelRect clientArea, double pixelScale);

    /// <summary>The player dropped the preview with its top-left at <paramref name="position"/> (client-area pixels).</summary>
    void Moved(PixelPoint position);
}
