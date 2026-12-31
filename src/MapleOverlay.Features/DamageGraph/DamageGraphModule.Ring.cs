using MapleOverlay.Core;
using MapleOverlay.Features.DamageGraph.Graph;

namespace MapleOverlay.Features.DamageGraph;

// An Oz ring's icon is the same for every character, and calibration already keeps a box for all of them under its id. So
// that id is remembered for all, and each character's own list is given it once.
public sealed partial class DamageGraphModule : ISharedIconSource
{
    public event EventHandler? SharedIconsChanged;

    public string? SharedIconId(string key) => OzRing.Rings.FirstOrDefault(r => r.Key == key) is { } ring ? SharedRing(ring) : null;

    /// <summary>The id of a ring's shared icon; null until one is known.</summary>
    internal string? SharedRing(OzRing ring) => _context?.Settings.Get<RecordedSkillsShared>().Rings?.GetValueOrDefault(ring.Key);

    private bool IsBoxed(string? id) => id is not null && _context?.TemplateImages.Get(id) is not null;

    /// <summary>
    /// The icon the active character has as this ring, on its own list or with another feature: the one picked in Stats
    /// (Ring of Restraint only), one that is called so, or the shared one. Null without any.
    /// </summary>
    internal string? RingBuffId(OzRing ring, IReadOnlyList<WatchedFeature> features)
    {
        var buffs = _own.Buffs.Select(b => (b.Id, b.Name))
            .Concat(features.Where(f => f.IsOn).SelectMany(f => f.Items).Where(i => i is { IsOn: true, IsBuff: true }).Select(i => (i.Id, i.Name)))
            .ToList();
        var chosen = ring == OzRing.Restraint && _characterId is { } character ? Options.Stats.GetValueOrDefault(character)?.Ror : null;
        var shared = SharedRing(ring);
        return buffs.Find(b => b.Id == chosen).Id ?? buffs.Find(b => ring.Says(b.Name)).Id ?? buffs.Find(b => b.Id == shared).Id;
    }

    /// <summary>Puts a ring on the character's list, with the shared icon if there is one; null when the list is full.</summary>
    internal RecordedBuff? AddRing(OzRing ring)
    {
        var id = SharedRing(ring);
        if (_own.Buffs.Count >= MaxBuffs)
        {
            return null;
        }
        id ??= RecordedBuff.IdPrefix + NextNumber();
        _own.LeftOut.Remove(id);
        _own.HadRings.Add(ring.Key);
        return _own.Buffs.Find(b => b.Id == id) ?? Add(new RecordedBuff { Id = id, Name = ring.Name });
    }

    // Other features come before this module, so they have loaded the character by now.
    private bool ShareRings()
    {
        var added = false;
        foreach (var ring in OzRing.Rings)
        {
            added |= ShareRing(ring);
        }
        return added;
    }

    /// <summary>Learns a ring's icon if it isn't known, and gives it to a character without one. True if it was added.</summary>
    private bool ShareRing(OzRing ring)
    {
        if (_context?.Character is null || _characterId is not { } character)
        {
            return false;
        }
        var options = Options;
        var mine = RingBuffId(ring, OtherFeatures);
        var known = SharedRing(ring);
        var icon = mine is not null && (known is null || (!IsBoxed(known) && IsBoxed(mine))) ? mine : known;
        if (ring == OzRing.Restraint)
        {
            icon ??= options.Stats.Values.Select(c => c.Ror).FirstOrDefault(IsBoxed); // chosen for another character
        }
        if (icon is null)
        {
            return false;
        }
        if (icon != known)
        {
            RememberRing(ring, icon);
        }
        if (_own.HadRings.Contains(ring.Key))
        {
            return false;
        }
        var add = mine is null && !_own.LeftOut.Contains(icon) && !_own.Buffs.Exists(b => b.Id == icon);
        if (add && _own.Buffs.Count >= MaxBuffs)
        {
            return false; // once there is room
        }
        if (add)
        {
            _own.Buffs.Add(new RecordedBuff { Id = icon, Name = ring.Name });
        }
        _own.HadRings.Add(ring.Key);
        OwnSection!.Set(_own);
        // Stats settings saved before there was a ring say there is none.
        if (add && ring == OzRing.Restraint && options.Stats.GetValueOrDefault(character) is { Ror: null } choices)
        {
            choices.Ror = icon;
            SaveOptions(options);
        }
        return add;
    }

    private void RememberRing(OzRing ring, string icon)
    {
        var shared = _context!.Settings.Get<RecordedSkillsShared>();
        (shared.Rings ??= [])[ring.Key] = icon;
        _context.Settings.Set(shared);
        SharedIconsChanged?.Invoke(this, EventArgs.Empty);
    }

    // The player picked another icon as Ring of Restraint in Stats: that one is shared from now on.
    private void ShareChosenRing(Dictionary<string, string?>? before, GraphOptions options)
    {
        var picked = options.Stats.Where(s => s.Value.Ror != before?.GetValueOrDefault(s.Key)).Select(s => s.Value.Ror).FirstOrDefault(IsBoxed);
        if (picked is not null && picked != SharedRing(OzRing.Restraint))
        {
            RememberRing(OzRing.Restraint, picked);
            if (ShareRings())
            {
                Announce();
            }
        }
    }

    // An icon was boxed, or another screen size's boxes were loaded.
    private void OnIconsChanged(object? sender, EventArgs e)
    {
        if (ShareRings())
        {
            Announce();
        }
    }
}
