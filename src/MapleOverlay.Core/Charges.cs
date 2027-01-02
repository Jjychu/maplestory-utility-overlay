using MapleOverlay.Core.Events;

namespace MapleOverlay.Core;

/// <summary>
/// One count a module wants read: the small number in a bottom corner of a skill icon (right or left, told by the reader).
/// </summary>
/// <param name="Id">Published as <see cref="ChargeCountRead.Id"/>.</param>
/// <param name="Slot">The quickslot cell, or null for a buff icon calibrated under <paramref name="Id"/>.</param>
/// <param name="CountUses">
/// The most charges the skill can have, to be told its uses (<see cref="ChargeUsed"/>) instead of its count; for recording,
/// as they come a moment late. Null for the count.
/// </param>
public sealed record ChargeWatch(string Id, QuickslotSlot? Slot, int? CountUses = null);

/// <summary>Implemented by a module that needs counts read; the App builds the detectors from it.</summary>
public interface IChargeWatcher
{
    IReadOnlyList<ChargeWatch> ChargeWatches { get; }

    /// <summary>True for a calibrated icon id of this module's, whether it is watched now or not.</summary>
    bool OwnsChargeIcon(string iconId);

    /// <summary>Raised on the UI thread when <see cref="ChargeWatches"/> may have changed.</summary>
    event EventHandler? ChargeWatchesChanged;
}
