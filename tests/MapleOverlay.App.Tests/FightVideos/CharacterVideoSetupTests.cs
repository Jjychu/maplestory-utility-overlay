using System.IO;
using MapleOverlay.App.Quickslots;
using MapleOverlay.App.Characters;
using MapleOverlay.App.FightVideos;
using MapleOverlay.App.Modules;
using MapleOverlay.Core;
using MapleOverlay.Core.Settings;
using MapleOverlay.Features.DamageGraph;
using MapleOverlay.Features.SkillNotifier;
using MapleOverlay.TestSupport;

namespace MapleOverlay.App.Tests.FightVideos;

public sealed class CharacterVideoSetupTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "MapleOverlayTests", Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_root))
        {
            Directory.Delete(_root, recursive: true);
        }
    }

    [Fact]
    public void Takes_what_a_character_that_isnt_active_has_set_up_and_changes_nothing() => StaThread.Run(() =>
    {
        var file = Path.Combine(_root, "settings.json");
        var store = new SettingsStore(file, new FakeClock());
        var registry = new ModuleRegistry();
        ModuleRegistrations.RegisterAll(registry);
        var characters = new CharacterStore(store, [.. registry.Modules.Select(m => m.Id)]);
        var active = characters.Active;
        var other = characters.Create("Other");
        characters.Select(active.Id);
        var skills = new SkillNotifierSettings();
        var skill = skills.AddSkill("Ultimate")!;
        (skill.Slot, skill.Enabled) = (new QuickslotSlot(0, 3), true);
        characters.SectionFor(other.Id, SkillNotifierModule.ModuleId).Set(skills);
        characters.SectionFor(other.Id, DamageGraphModule.ModuleId).Set(new RecordedSkillsSettings
        {
            Skills = [new RecordedSkill { Id = RecordedSkill.IdPrefix + "1", Name = "Own", Slot = new QuickslotSlot(1, 1) }],
        });
        store.Global(QuickslotBarSettings.SectionKey).Set(new QuickslotBarSettings { Confirmed = true, Columns = 12 });
        characters.SectionFor(other.Id, QuickslotBarSettings.SectionKey).Set(new QuickslotBarSettings { Confirmed = true, Columns = 8 });
        var before = File.ReadAllText(file);

        var setup = CharacterVideoSetup.Of(store, characters, other, _ => true);

        Assert.Equal(other.Id, setup.Character);
        Assert.Equal(8, setup.Bar?.Columns);
        Assert.Equal(12, CharacterVideoSetup.Of(store, characters, active, _ => true).Bar?.Columns);
        Assert.Equal(["Own"], setup.Skills.Select(s => s.Name));
        Assert.Contains(setup.Quickslots, w => w.SkillId == skill.Id && w.Slot == new QuickslotSlot(0, 3));
        Assert.Contains(setup.Quickslots, w => w.Slot == new QuickslotSlot(1, 1));
        Assert.Contains(setup.Features.SelectMany(f => f.Items), i => i.Id == skill.Id && i.Name == "Ultimate");
        Assert.DoesNotContain(CharacterVideoSetup.Of(store, characters, active, _ => true).Quickslots, w => w.SkillId == skill.Id && w.Slot == skill.Slot);
        Assert.DoesNotContain(CharacterVideoSetup.Of(store, characters, other, _ => false).Quickslots, w => w.Slot == skill.Slot);
        Assert.Equal(before, File.ReadAllText(file));
        Assert.Equal(active.Id, characters.Active.Id);
    });
}
