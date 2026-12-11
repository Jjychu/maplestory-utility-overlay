using MapleOverlay.Core;
using MapleOverlay.Core.Events;
using MapleOverlay.Core.Settings;

namespace MapleOverlay.App.Modules;

/// <summary>The App's <see cref="IModuleContext"/>, one per module. Grows alerts in T5.</summary>
internal sealed class ModuleContext(IEventSubscriber events, IClock clock, ISettingsSection settings) : IModuleContext
{
    public IEventSubscriber Events { get; } = events ?? throw new ArgumentNullException(nameof(events));

    public IClock Clock { get; } = clock ?? throw new ArgumentNullException(nameof(clock));

    public ISettingsSection Settings { get; } = settings ?? throw new ArgumentNullException(nameof(settings));
}
