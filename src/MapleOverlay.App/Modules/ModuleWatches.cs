using MapleOverlay.Core;

namespace MapleOverlay.App.Modules;

/// <summary>What the registered modules ask to have watched. A feature that is off isn't watched for.</summary>
/// <param name="isOn">Whether the module with this id is switched on.</param>
internal sealed class ModuleWatches(IReadOnlyList<IFeatureModule> modules, Func<string, bool> isOn)
{
    /// <summary>Every module's cells. Two modules may ask for the same slot: each gets events under its own id.</summary>
    public IReadOnlyList<QuickslotWatch> Quickslots() => [.. On<IQuickslotWatcher>().SelectMany(w => w.QuickslotWatches)];

    public IReadOnlyList<ChargeWatch> Charges() => [.. On<IChargeWatcher>().SelectMany(w => w.ChargeWatches)];

    /// <summary>What every feature but <paramref name="exceptId"/> has set up, in registration order.</summary>
    public IReadOnlyList<WatchedFeature> Features(string exceptId) =>
        [.. modules.Where(m => m.Id != exceptId && m is IWatchedItems)
            .Select(m => new WatchedFeature(m.DisplayName, isOn(m.Id), ((IWatchedItems)m).WatchedItems))];

    private IEnumerable<T> On<T>() => modules.Where(m => isOn(m.Id)).OfType<T>();
}
