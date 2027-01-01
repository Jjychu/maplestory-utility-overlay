namespace MapleOverlay.Core;

/// <summary>A template image as tightly packed 32-bit BGRA pixels (row by row from the top-left, stride <c>Width * 4</c>).</summary>
/// <param name="Source">
/// Where the template was boxed during calibration, in client-area pixels (for a quickslot skill: its cell), or
/// null when unknown. Lets a module point an alert at it, e.g. <see cref="Alerts.IFlashService"/>.
/// </param>
public sealed record TemplateImageData(int Width, int Height, ReadOnlyMemory<byte> Bgra, ClientRect? Source = null);

/// <summary>
/// The player's own calibrated icon templates (kept on their machine, never shipped), for modules that want to
/// show the real icon. Reflects the profile for the game's current client size and UI size.
/// </summary>
public interface ITemplateImages
{
    /// <summary>The template with id <paramref name="templateId"/> in the current profile, or null if there is none (not calibrated, no such icon, unreadable profile).</summary>
    TemplateImageData? Get(string templateId);

    /// <summary>
    /// Whether any of the player's profiles, whatever its size, has the template. True when that can't be told (a profile that
    /// can't be read), so nothing that relies on it is given up.
    /// </summary>
    bool IsCalibratedAnywhere(string templateId) => Get(templateId) is not null;

    /// <summary>Raised on the UI thread when the answer of <see cref="Get"/> may have changed: a profile was saved or the game's client size changed.</summary>
    event EventHandler? Changed;
}
