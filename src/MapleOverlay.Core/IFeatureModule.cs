using MapleOverlay.Core.Calibration;

namespace MapleOverlay.Core;

/// <summary>
/// One self-contained utility (Fatal tracker, skill notifier, ...). Modules are compiled in and registered
/// in the App; they only see <see cref="IModuleContext"/> and never reference each other.
/// </summary>
public interface IFeatureModule
{
    /// <summary>
    /// Stable id, also the key of the module's settings section. Lowercase letters, digits and single
    /// hyphens, e.g. <c>fatal</c> or <c>skill-notifier</c>. Never change it once released.
    /// </summary>
    string Id { get; }

    /// <summary>Name shown to the player.</summary>
    string DisplayName { get; }

    /// <summary>Screen regions and icons the calibration wizard must capture for this module.</summary>
    CalibrationRequirements CalibrationRequirements { get; }

    /// <summary>
    /// <see cref="CalibrationRequirements"/> plus whatever the module's pages have a calibrate button for while it isn't
    /// in use (a switched-off item), so the wizard can open at it.
    /// </summary>
    CalibrationRequirements RequestableCalibration => CalibrationRequirements;

    /// <summary>Called once, before <see cref="Start"/>, on the UI thread.</summary>
    void Initialize(IModuleContext context);

    /// <summary>Starts reacting to events. May be called again after <see cref="Stop"/>.</summary>
    void Start();

    /// <summary>Stops reacting to events and releases subscriptions.</summary>
    void Stop();

    /// <summary>
    /// The module's overlay widget: a WPF <c>UIElement</c>, or null if it has none.
    /// Typed as object so Core stays free of WPF (see decisions.md).
    /// </summary>
    object? CreateWidget();

    /// <summary>The module's settings page: a WPF <c>UIElement</c>, or null if it has none.</summary>
    object? CreateSettingsView();
}
