using MapleOverlay.Core.Events;

namespace MapleOverlay.Core;

/// <summary>
/// Everything a feature module may use. Settings and alert services are added by later tasks (T4, T5).
/// </summary>
public interface IModuleContext
{
    /// <summary>Detector events, delivered on the UI thread.</summary>
    IEventSubscriber Events { get; }

    /// <summary>Time source; use it instead of <see cref="DateTime.Now"/> so timers are testable.</summary>
    IClock Clock { get; }
}
