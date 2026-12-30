using MapleOverlay.Core.Alerts;
using MapleOverlay.Core.Events;
using MapleOverlay.Core.Settings;

namespace MapleOverlay.Core;

/// <summary>
/// Everything a feature module may use.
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

    /// <summary>Shared banner, glow around a screen box and sound, styled by the user's alert settings.</summary>
    IAlertServices Alerts { get; }

    /// <summary>
    /// The player's calibrated icon templates, e.g. to show the real buff icon, or (through
    /// <see cref="TemplateImageData.Source"/>) where a quickslot skill's cell is for a glow alert.
    /// </summary>
    ITemplateImages TemplateImages { get; }

    /// <summary>This module's data for the active character; null where there are no characters.</summary>
    ICharacterData? Character => null;

    /// <summary>The player's quickslot bar.</summary>
    IQuickslots Quickslots => NoQuickslots.Instance;

    /// <summary>What a settings page can ask the App to do.</summary>
    IAppActions Actions => NoAppActions.Instance;

    /// <summary>
    /// What the other features have set up now, in the order the features are registered. Asked again each time.
    /// </summary>
    IReadOnlyList<WatchedFeature> OtherFeatures => [];
}
