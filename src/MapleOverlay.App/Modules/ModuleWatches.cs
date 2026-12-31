using MapleOverlay.App.Pipeline;
using MapleOverlay.Core;

namespace MapleOverlay.App.Modules;

/// <summary>What the registered modules ask to have watched. A feature that is off isn't watched for.</summary>
/// <param name="isOn">Whether the module with this id is switched on.</param>
internal sealed class ModuleWatches(IReadOnlyList<IFeatureModule> modules, Func<string, bool> isOn)
{
    /// <summary>Lets the modules that watch a shared icon ask the one that knows it. Call once they are initialized.</summary>
    public void ShareIcons()
    {
        foreach (var source in modules.OfType<ISharedIconSource>())
        {
            foreach (var user in modules.OfType<ISharedIconUser>())
            {
                user.UseSharedIcons(source);
            }
        }
    }

    /// <summary>Every module's cells. Two modules may ask for the same slot: each gets events under its own id.</summary>
    public IReadOnlyList<QuickslotWatch> Quickslots() => [.. On<IQuickslotWatcher>().SelectMany(w => w.QuickslotWatches)];

    /// <summary>Every module's counts, and the recorded buffs of a feature that reads counts.</summary>
    public IReadOnlyList<ChargeWatch> Charges()
    {
        var charges = On<IChargeWatcher>().SelectMany(w => w.ChargeWatches).ToList();
        return [.. charges, .. RecordedBuffs().Where(id => OwnsCharge(id) && !charges.Exists(c => c.Id == id)).Select(id => new ChargeWatch(id, null))];
    }

    public bool OwnsCharge(string iconId) => modules.OfType<IChargeWatcher>().Any(w => w.OwnsChargeIcon(iconId));

    /// <summary>
    /// The buff icons matched without their number. Recorded ones are among them if they are the recorder's own or belong to a
    /// feature that reads countdowns: an icon must be found the same way whoever wants it.
    /// </summary>
    public CountdownIcons Countdowns()
    {
        bool Owned(string id) => modules.OfType<IBuffCountdownWatcher>().Any(w => w.OwnsIcon(id)) || modules.OfType<IBuffRecorder>().Any(r => r.OwnsBuffIcon(id));
        return new(On<IBuffCountdownWatcher>().SelectMany(w => w.CountdownIconIds).Concat(RecordedBuffs().Where(Owned)).ToHashSet(StringComparer.Ordinal), Owned);
    }

    private IEnumerable<string> RecordedBuffs() => On<IBuffRecorder>().SelectMany(r => r.RecordedBuffIds).Distinct(StringComparer.Ordinal);

    /// <summary>What every feature but <paramref name="exceptId"/> has set up, in registration order.</summary>
    public IReadOnlyList<WatchedFeature> Features(string exceptId) =>
        [.. modules.Where(m => m.Id != exceptId && m is IWatchedItems)
            .Select(m => new WatchedFeature(m.DisplayName, isOn(m.Id), ((IWatchedItems)m).WatchedItems))];

    private IEnumerable<T> On<T>() => modules.Where(m => isOn(m.Id)).OfType<T>();
}
