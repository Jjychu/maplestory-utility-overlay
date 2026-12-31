using MapleOverlay.Core;
using MapleOverlay.Core.Settings;

namespace MapleOverlay.Features.DamageGraph;

/// <summary>The module's own list of recorded skills, buffs and summons, for each character.</summary>
public sealed partial class DamageGraphModule
{
    public const int MaxSkills = 20, MaxBuffs = 20;

    private readonly UseSources _uses;
    private RecordedSkillsSettings _own = new();
    private string? _characterId;

    public IReadOnlyList<RecordedSkill> Skills => _own.Skills;

    public IReadOnlyList<RecordedBuff> Buffs => _own.Buffs;

    /// <summary>The slots picked for the burst, the mini burst, Origin and Ascent.</summary>
    internal IReadOnlyList<RecordedSkill> Bursts => _own.Bursts;

    /// <summary>Everything of the module's own that is recorded. A burst the Skill Notifier watches is left to it.</summary>
    public IReadOnlyList<RecordedSkill> AllSkills =>
        [.. ListedSkills, .. Bursts.Where(b => b.Slot is not null && !(RecordedSkill.IdInFight(b.Id) is var id && id != b.Id && _uses.OnElsewhere(id) is not null))];

    /// <summary>The own skills but those on the slot of Origin or Ascent: that slot's uses are Origin's or Ascent's alone.</summary>
    private IEnumerable<RecordedSkill> ListedSkills
    {
        get
        {
            RecordedSkill?[] rows = [InRowOf(RecordedSkill.OriginId), InRowOf(RecordedSkill.AscentId)];
            return Skills.Where(s => rows.Contains(s) || s.Slot is null || !rows.Any(r => r?.Slot == s.Slot));
        }
    }

    /// <summary>Picks the slot of the burst, the mini burst, Origin or Ascent.</summary>
    public void SetBurstSlot(string id, QuickslotSlot slot, TemplateImageData? picture)
    {
        _own.Bursts.RemoveAll(b => b.Id == id);
        _own.Bursts.Add(new RecordedSkill { Id = id, Name = NameOfBurst(id), Slot = slot, Picture = RecordedPicture.From(picture) });
        Changed();
    }

    public void ClearBurstSlot(string id)
    {
        if (_own.Bursts.RemoveAll(b => b.Id == id) > 0)
        {
            Changed();
        }
    }

    /// <summary>The slot picked for one of them, or for Origin and Ascent the skill of that name in the list; null if there is none.</summary>
    internal RecordedSkill? InRowOf(string id) => _own.Bursts.Find(b => b.Id == id)
        ?? (id is RecordedSkill.BurstId or RecordedSkill.MiniBurstId ? null : _own.Skills.Find(s =>
            s.Slot is not null && (!s.HasCharges || id == RecordedSkill.AscentId) && s.Name.Contains(NameOfBurst(id), StringComparison.OrdinalIgnoreCase)));

    // Every Ascent has three charges, whatever was saved for it.
    private void KnowAscent()
    {
        if (InRowOf(RecordedSkill.AscentId) is { } ascent)
        {
            (ascent.HasCharges, ascent.MostCharges) = (true, RecordedSkill.AscentCharges);
        }
    }

    internal static string NameOfBurst(string id) => id switch { RecordedSkill.BurstId => "Burst", RecordedSkill.MiniBurstId => "Mini Burst", RecordedSkill.OriginId => "Origin", _ => "Ascent" };

    // Whether the player has given the app the icon of this burst's buff.
    private bool HasBurstIcon(Graph.BurstKind kind) => OtherFeatures.SelectMany(f => f.Items).Any(i => i.IsBuff
        && Common.BurstCooldowns.IsBuff(i.Id, kind == Graph.BurstKind.Burst ? Common.BurstCooldowns.BurstBuff : Common.BurstCooldowns.MiniBurstBuff)
        && (i.Picture ?? _context?.TemplateImages.Get(i.Id)) is not null);

    public IReadOnlyList<string> RecordedBuffIds => [.. Buffs.Select(b => b.Id)];

    public bool OwnsBuffIcon(string iconId) => iconId.StartsWith(RecordedBuff.IdPrefix, StringComparison.Ordinal);

    /// <summary>What the other features have set up, which is recorded too.</summary>
    internal IReadOnlyList<WatchedFeature> OtherFeatures => _context?.OtherFeatures ?? [];

    /// <summary>The same as far as fights go: what the player leaves out of them counts as off.</summary>
    public IReadOnlyList<WatchedFeature> FeaturesInFights => LeftOut.Count == 0 ? OtherFeatures
        : [.. OtherFeatures.Select(f => f with { Items = [.. f.Items.Select(i => LeftOut.Contains(i.Id) ? i with { IsOn = false, Slot = null, OffSlot = i.Slot ?? i.OffSlot } : i)] })];

    internal IReadOnlySet<string> LeftOut => _own.LeftOut;

    /// <summary>Records something another feature has on no longer; that feature goes on as before.</summary>
    public void LeaveOut(string id)
    {
        if (_own.LeftOut.Add(id))
        {
            Changed();
        }
    }

    /// <summary>The skills whose slot goes dark when used.</summary>
    public IReadOnlyList<QuickslotWatch> QuickslotWatches =>
        [.. AllSkills.Where(s => s is { HasCharges: false, Slot: not null })
            .Select(s => new QuickslotWatch(s.Id, s.Slot, s.Picture?.ToImage(), NoFlash: s.Id is RecordedSkill.BurstId or RecordedSkill.MiniBurstId, RecordOnly: true))];

    /// <summary>The skills whose count goes down when used.</summary>
    public IReadOnlyList<ChargeWatch> ChargeWatches =>
        [.. AllSkills.Where(s => s is { HasCharges: true, Slot: not null }).Select(s => new ChargeWatch(s.Id, s.Slot, s.MostCharges))];

    /// <summary>None: only quickslots are read.</summary>
    public bool OwnsChargeIcon(string iconId) => false;

    public event EventHandler? QuickslotWatchesChanged;

    public event EventHandler? ChargeWatchesChanged;

    public event EventHandler? RecordedBuffsChanged;

    /// <summary>The list or the active character changed: the settings page redraws.</summary>
    public event EventHandler? SkillsChanged;

    /// <summary>Adds a skill; null when the list is full.</summary>
    public RecordedSkill? AddSkill(QuickslotSlot slot, TemplateImageData? picture, string? name = null)
    {
        if (_own.Skills.Count >= MaxSkills)
        {
            return null;
        }
        var number = NextNumber();
        var skill = new RecordedSkill
        {
            Id = RecordedSkill.IdPrefix + number, Name = name ?? $"Skill {number}", Slot = slot, Picture = RecordedPicture.From(picture),
        };
        _own.Skills.Add(skill);
        Changed();
        return skill;
    }

    /// <summary>Adds a buff or summon whose icon the player then boxes; null when the list is full.</summary>
    public RecordedBuff? AddBuff()
    {
        if (_own.Buffs.Count >= MaxBuffs)
        {
            return null;
        }
        var number = NextNumber();
        return Add(new RecordedBuff { Id = RecordedBuff.IdPrefix + number, Name = $"Buff {number}" });
    }

    /// <summary>
    /// Records what was left out, or is switched off in another feature: a skill by its slot, a buff by the icon it has there. False if it
    /// can't be or the list is full.
    /// </summary>
    public bool Record(WatchedItem item)
    {
        ArgumentNullException.ThrowIfNull(item);
        if (_own.LeftOut.Remove(item.Id))
        {
            Changed();
            if (OtherFeatures.Any(f => f.IsOn && f.Items.Any(i => i.Id == item.Id && i.IsOn)))
            {
                return true;
            }
        }
        if (!item.IsBuff)
        {
            return (item.Slot ?? item.OffSlot) is { } slot && AddSkill(slot, item.Picture, item.Name) is not null;
        }
        if (_own.Buffs.Count >= MaxBuffs || _own.Buffs.Exists(b => b.Id == item.Id))
        {
            return false;
        }
        Add(new RecordedBuff { Id = item.Id, Name = item.Name });
        return true;
    }

    private RecordedBuff Add(RecordedBuff buff)
    {
        _own.Buffs.Add(buff);
        Changed();
        return buff;
    }

    public void RemoveBuff(RecordedBuff buff)
    {
        if (_own.Buffs.Remove(buff))
        {
            Changed();
        }
    }

    public void RenameBuff(RecordedBuff buff, string name)
    {
        ArgumentNullException.ThrowIfNull(buff);
        if (name.Trim() is { Length: > 0 } clean && clean != buff.Name)
        {
            buff.Name = clean;
            Changed();
        }
    }

    private int NextNumber()
    {
        var shared = _context?.Settings.Get<RecordedSkillsShared>() ?? new RecordedSkillsShared();
        var number = Math.Max(shared.NextNumber, _own.Skills.Select(NumberOf).DefaultIfEmpty().Max() + 1);
        shared.NextNumber = number + 1;
        _context?.Settings.Set(shared);
        return number;
    }

    public void RemoveSkill(RecordedSkill skill)
    {
        if (_own.Skills.Remove(skill))
        {
            Changed();
        }
    }

    public void RenameSkill(RecordedSkill skill, string name)
    {
        ArgumentNullException.ThrowIfNull(skill);
        if (name.Trim() is { Length: > 0 } clean && clean != skill.Name)
        {
            skill.Name = clean;
            Changed();
        }
    }

    public void SetSkillSlot(RecordedSkill skill, QuickslotSlot slot, TemplateImageData? picture)
    {
        ArgumentNullException.ThrowIfNull(skill);
        skill.Slot = slot;
        skill.Picture = RecordedPicture.From(picture);
        Changed();
    }

    public void SetHasCharges(RecordedSkill skill, bool hasCharges)
    {
        ArgumentNullException.ThrowIfNull(skill);
        if (skill.HasCharges != hasCharges)
        {
            skill.HasCharges = hasCharges;
            Changed();
        }
    }

    public void SetMostCharges(RecordedSkill skill, int most)
    {
        ArgumentNullException.ThrowIfNull(skill);
        most = Math.Clamp(most, 1, RecordedSkill.ChargesLimit);
        if (skill.MostCharges != most)
        {
            skill.MostCharges = most;
            Changed();
        }
    }

    private static int NumberOf(RecordedSkill skill) =>
        int.TryParse(skill.Id.AsSpan(Math.Min(skill.Id.Length, RecordedSkill.IdPrefix.Length)), out var number) ? number : 0;

    private ISettingsSection? OwnSection => _context?.Character?.Settings ?? _context?.Settings;

    private void LoadSkills()
    {
        _characterId = _context!.Character?.Id;
        _own = OwnSection!.Get<RecordedSkillsSettings>();
        _own.Skills = [.. (_own.Skills ?? []).Where(s => s is { Id.Length: > 0 }).DistinctBy(s => s.Id)];
        _own.Bursts = [.. (_own.Bursts ?? []).Where(b => b is { Id: RecordedSkill.BurstId or RecordedSkill.MiniBurstId or RecordedSkill.OriginId or RecordedSkill.AscentId }).DistinctBy(b => b.Id)];
        _own.LeftOut ??= [];
        _own.HadRings ??= [];
        _own.Buffs = [.. (_own.Buffs ?? []).Where(b => b is { Id.Length: > 0 }).DistinctBy(b => b.Id)];
        KnowAscent();
        ShareRings();
    }

    private void Changed()
    {
        KnowAscent();
        if (_context?.Character is null && _context is not null)
        {
            // One section for both: the number was just saved into it.
            _own.Others = _context.Settings.Get<RecordedSkillsSettings>().Others;
        }
        OwnSection?.Set(_own);
        ShareRings();
        Announce();
    }

    private void Announce()
    {
        QuickslotWatchesChanged?.Invoke(this, EventArgs.Empty);
        ChargeWatchesChanged?.Invoke(this, EventArgs.Empty);
        RecordedBuffsChanged?.Invoke(this, EventArgs.Empty);
        SkillsChanged?.Invoke(this, EventArgs.Empty);
    }

    private void OnCharacterChanged(object? sender, EventArgs e)
    {
        if (_context?.Character?.Id is { } id && id != _characterId)
        {
            LoadSkills();
            Announce();
        }
        else
        {
            SkillsChanged?.Invoke(this, EventArgs.Empty); // renamed: the page names the character
        }
    }
}
