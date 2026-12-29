namespace MapleOverlay.Core;

/// <summary>A skill, buff or summon a module has set up, as the events about it name it.</summary>
/// <param name="Id">The id in <c>SkillUsed</c>, <c>BuffAppeared</c> and the other events about it.</param>
/// <param name="Name">What the player calls it.</param>
/// <param name="Slot">The quickslot whose uses are published under <paramref name="Id"/> now; null if none is.</param>
/// <param name="Picture">The picture the feature keeps of it, so another can show it; null without one or when it is a calibrated icon.</param>
/// <param name="IsOn">False for one the player switched off: it isn't watched, only its name is known.</param>
/// <param name="IsBuff">True for a buff or summon, which is known by its icon in the buff bar; false for a skill.</param>
/// <param name="OffSlot">The quickslot of a skill that is switched off, so another feature can offer to watch it.</param>
/// <param name="UsedBy">Set for one whose uses are told by its count (<c>ChargeCountRead</c>), and how.</param>
public sealed record WatchedItem(
    string Id, string Name, QuickslotSlot? Slot = null, bool IsOn = true, TemplateImageData? Picture = null, bool IsBuff = false, QuickslotSlot? OffSlot = null,
    CountRule? UsedBy = null);

/// <summary>When a count says that its skill was used.</summary>
/// <param name="At">When it reaches this number; null: when it goes back to 0, or starts over at 1.</param>
/// <param name="NoNumberIsZero">No number on the icon is a count of 0, not one that couldn't be read.</param>
public sealed record CountRule(int? At, bool NoNumberIsZero);

/// <summary>
/// Implemented by a module that has skills, buffs or summons watched, so another module can name and picture them
/// (<see cref="IModuleContext.OtherFeatures"/>) without knowing the module.
/// </summary>
public interface IWatchedItems
{
    /// <summary>What is set up now, for the active character.</summary>
    IReadOnlyList<WatchedItem> WatchedItems { get; }
}

/// <summary>What one feature has watched.</summary>
/// <param name="Name">The feature's name as the player sees it.</param>
/// <param name="IsOn">False while the feature is switched off: none of its items is watched.</param>
public sealed record WatchedFeature(string Name, bool IsOn, IReadOnlyList<WatchedItem> Items);
