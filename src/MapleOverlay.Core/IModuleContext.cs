using MapleOverlay.Core.Events;
using MapleOverlay.Core.Settings;

namespace MapleOverlay.Core;

/// <summary>
/// Everything a feature module may use. Alert services are added by a later task (T5).
/// </summary>
public interface IModuleContext
{
    /// <summary>Detector events, delivered on the UI thread.</summary>
    IEventSubscriber Events { get; }

    /// <summary>Time source; use it instead of <see cref="DateTime.Now"/> so timers are testable.</summary>
    IClock Clock { get; }

    /// <summary>
    /// This module's own settings section (keyed by its <see cref="IFeatureModule.Id"/>), e.g.
    /// <c>Settings.Get&lt;FatalSettings&gt;()</c> and <c>Settings.Set(updated)</c>. Set saves immediately.
    /// </summary>
    ISettingsSection Settings { get; }
}
