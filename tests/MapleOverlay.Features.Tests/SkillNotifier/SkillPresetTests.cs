using System.Text.Json;
using MapleOverlay.Core;
using MapleOverlay.Features.SkillNotifier;

namespace MapleOverlay.Features.Tests.SkillNotifier;

public class SkillPresetTests
{
    private readonly SkillNotifierSettings _settings = new();

    [Fact]
    public void A_new_preset_starts_as_a_copy_and_changes_apart_from_the_first()
    {
        var skill = _settings.AddSkill("Buff")!;
        skill.Slot = new QuickslotSlot(0, 1);

        Assert.True(_settings.AddPreset());
        Assert.Equal("Preset 2", _settings.PresetName);
        var copy = Assert.Single(_settings.Skills);
        Assert.Equal((skill.Id, skill.Slot), (copy.Id, copy.Slot));
        copy.Slot = new QuickslotSlot(1, 4);

        _settings.SelectPreset(0);
        Assert.Equal(new QuickslotSlot(0, 1), Assert.Single(_settings.Skills).Slot);
        _settings.SelectPreset(1);
        Assert.Equal(new QuickslotSlot(1, 4), Assert.Single(_settings.Skills).Slot);
    }

    [Fact]
    public void Switching_announces_the_skills_once_everything_is_in_place()
    {
        _settings.AddSkill("Buff");
        _settings.AddPreset();
        var seen = new List<(int Active, int Skills)>();
        _settings.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(SkillNotifierSettings.Skills))
            {
                seen.Add((_settings.ActivePreset, _settings.Skills.Count));
            }
        };

        _settings.SelectPreset(0);

        Assert.Equal([(0, 1)], seen);
    }

    [Fact]
    public void Clearing_empties_only_the_chosen_preset()
    {
        _settings.AddSkill("Buff");
        _settings.AddPreset();

        _settings.ClearPreset();

        Assert.Empty(_settings.Skills);
        Assert.Equal(2, _settings.Presets.Count);
        _settings.SelectPreset(0);
        Assert.Single(_settings.Skills);
    }

    [Fact]
    public void Removing_a_preset_chooses_the_one_before_and_the_last_one_stays()
    {
        _settings.AddSkill("Buff");
        _settings.AddPreset();
        _settings.RemoveSkill(_settings.Skills[0]);

        Assert.True(_settings.RemovePreset());

        Assert.Equal("Preset 1", _settings.PresetName);
        Assert.Single(_settings.Skills);
        Assert.False(_settings.RemovePreset());
    }

    [Fact]
    public void Presets_survive_saving_and_old_files_load_as_one_preset()
    {
        var options = new JsonSerializerOptions(JsonSerializerDefaults.Web);
        _settings.AddSkill("Buff");
        _settings.AddPreset();
        _settings.PresetName = "Bossing";
        var saved = JsonSerializer.Serialize(_settings, options);

        var again = new SkillNotifierSettings();
        again.CopyFrom(JsonSerializer.Deserialize<SkillNotifierSettings>(saved, options)!);
        Assert.Equal(["Preset 1", "Bossing"], again.Presets.Select(p => p.Name));
        Assert.Equal("Bossing", again.PresetName);
        again.SelectPreset(0);
        Assert.Single(again.Skills);

        var old = JsonSerializer.Deserialize<SkillNotifierCharacterSettings>("{\"skills\":[]}", options)!;
        var loaded = new SkillNotifierSettings { Presets = old.Presets, ActivePreset = old.ActivePreset };
        Assert.Equal("Preset 1", loaded.PresetName);
    }
}
