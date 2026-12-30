using MapleOverlay.Core;
using MapleOverlay.Core.Alerts;
using MapleOverlay.Core.Events;
using MapleOverlay.Core.Settings;

namespace MapleOverlay.App.Modules;

/// <summary>The App's <see cref="IModuleContext"/>, one per module. </summary>
internal sealed class ModuleContext(IEventSubscriber events, IClock clock, ISettingsSection settings, IAlertServices alerts, ITemplateImages templateImages,
    IQuickslots? quickslots = null, ICharacterData? character = null, IAppActions? actions = null,
    Func<IReadOnlyList<WatchedFeature>>? otherFeatures = null) : IModuleContext
{
    public IEventSubscriber Events { get; } = events ?? throw new ArgumentNullException(nameof(events));

    public IClock Clock { get; } = clock ?? throw new ArgumentNullException(nameof(clock));

    public ISettingsSection Settings { get; } = settings ?? throw new ArgumentNullException(nameof(settings));

    public IAlertServices Alerts { get; } = alerts ?? throw new ArgumentNullException(nameof(alerts));

    public ITemplateImages TemplateImages { get; } = templateImages ?? throw new ArgumentNullException(nameof(templateImages));

    public IQuickslots Quickslots { get; } = quickslots ?? NoQuickslots.Instance;

    public ICharacterData? Character { get; } = character;

    public IAppActions Actions { get; } = actions ?? NoAppActions.Instance;

    public IReadOnlyList<WatchedFeature> OtherFeatures => otherFeatures?.Invoke() ?? [];
}
