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

    public IReadOnlyList<string> RecordedBuffIds => [.. Buffs.Select(b => b.Id)];

    public bool OwnsBuffIcon(string iconId) => iconId.StartsWith(RecordedBuff.IdPrefix, StringComparison.Ordinal);

    /// <summary>What the other features have set up, which is recorded too.</summary>
    internal IReadOnlyList<WatchedFeature> OtherFeatures => _context?.OtherFeatures ?? [];

    /// <summary>The skills whose slot goes dark when used.</summary>
    public IReadOnlyList<QuickslotWatch> QuickslotWatches =>
        [.. Skills.Where(s => s is { HasCharges: false, Slot: not null })
            .Select(s => new QuickslotWatch(s.Id, s.Slot, s.Picture?.ToImage(), RecordOnly: true))];

    /// <summary>The skills whose count goes down when used.</summary>
    public IReadOnlyList<ChargeWatch> ChargeWatches =>
        [.. Skills.Where(s => s is { HasCharges: true, Slot: not null }).Select(s => new ChargeWatch(s.Id, s.Slot, s.MostCharges))];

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
    /// Records what is switched off in another feature: a skill by its slot, a buff by the icon it has there. False if it
    /// can't be or the list is full.
    /// </summary>
    public bool Record(WatchedItem item)
    {
        ArgumentNullException.ThrowIfNull(item);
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
        _own.Buffs = [.. (_own.Buffs ?? []).Where(b => b is { Id.Length: > 0 }).DistinctBy(b => b.Id)];
    }

    private void Changed()
    {
        if (_context?.Character is null && _context is not null)
        {
            // One section for both: the number was just saved into it.
            _own.Others = _context.Settings.Get<RecordedSkillsSettings>().Others;
        }
        OwnSection?.Set(_own);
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
