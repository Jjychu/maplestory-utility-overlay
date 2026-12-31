namespace MapleOverlay.App.Overlay;

/// <summary>
/// Something that isn't a module widget but can be moved in edit-layout mode (e.g. the alert banner). While the
/// layout is being edited the overlay shows its preview as a draggable placeholder (name tag and outline like a
/// widget, and a resize grip if <see cref="Resizable"/>); when the player drops it, <see cref="Moved"/> gets the new
/// spot, and when the player lets go of the grip, <see cref="Resized"/> gets the new scale. It is not shown
/// outside edit-layout mode, and it stores its position itself.
/// </summary>
internal interface IEditLayoutItem
{
    /// <summary>The id the overlay hosts the preview under; must not be a module id (use a dot, e.g. <c>alerts.banner</c>).</summary>
    string Id { get; }

    string DisplayName { get; }

    /// <summary>True if the player can resize it with the corner grip (aspect ratio kept, 50-400 %).</summary>
    bool Resizable => false;

    /// <summary>True if it can share one spot and size with others that can (<see cref="WidgetLayout.Combine"/>).</summary>
    bool Combinable => false;

    /// <summary>The saved scale the overlay shows the preview at (1 = as built).</summary>
    double Scale => 1;

    /// <summary>
    /// The preview (a WPF element sized for an overlay at <paramref name="pixelScale"/> physical pixels per unit) and
    /// where it goes: its top-left in physical pixels from the client area's top-left.
    /// </summary>
    (object Preview, PixelPoint Position) CreatePreview(PixelRect clientArea, double pixelScale);

    /// <summary>The player dropped the preview with its top-left at <paramref name="position"/> (client-area pixels).</summary>
    void Moved(PixelPoint position);

    /// <summary>The player resized the preview to <paramref name="scale"/> (already clamped to the allowed range).</summary>
    void Resized(double scale)
    {
    }

    /// <summary>What puts the item back the way it is now, for edit mode's "Cancel" (the layout section is restored separately).</summary>
    Action Snapshot() => () => { };

    /// <summary>Back to the default spot, for edit mode's "Reset positions".</summary>
    void Reset()
    {
    }
}
