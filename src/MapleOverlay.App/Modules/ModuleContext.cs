using MapleOverlay.Core;
using MapleOverlay.Core.Events;

namespace MapleOverlay.App.Modules;

/// <summary>The App's <see cref="IModuleContext"/>. Grows settings and alerts in T4 and T5.</summary>
internal sealed class ModuleContext(IEventSubscriber events, IClock clock) : IModuleContext
{
    public IEventSubscriber Events { get; } = events ?? throw new ArgumentNullException(nameof(events));

    public IClock Clock { get; } = clock ?? throw new ArgumentNullException(nameof(clock));
}
