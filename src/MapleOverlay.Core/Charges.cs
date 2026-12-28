using MapleOverlay.Core.Events;

namespace MapleOverlay.Core;

/// <summary>
/// One count a module wants read: the small number in a skill icon's bottom-right corner.
/// </summary>
/// <param name="Id">Published as <see cref="ChargeCountRead.Id"/>.</param>
/// <param name="Slot">The quickslot cell, or null for a buff icon calibrated under <paramref name="Id"/>.</param>
public sealed record ChargeWatch(string Id, QuickslotSlot? Slot);

/// <summary>Implemented by a module that needs counts read; the App builds the detectors from it.</summary>
public interface IChargeWatcher
{
    IReadOnlyList<ChargeWatch> ChargeWatches { get; }

    /// <summary>True for a calibrated icon id of this module's, whether it is watched now or not.</summary>
    bool OwnsChargeIcon(string iconId);

    /// <summary>Raised on the UI thread when <see cref="ChargeWatches"/> may have changed.</summary>
    event EventHandler? ChargeWatchesChanged;
}
