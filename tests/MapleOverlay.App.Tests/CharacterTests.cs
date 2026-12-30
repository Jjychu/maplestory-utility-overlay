using System.IO;
using MapleOverlay.App.Characters;
using MapleOverlay.App.Modules;
using MapleOverlay.Core;
using MapleOverlay.Core.Events;
using MapleOverlay.Core.Settings;
using MapleOverlay.Features.SkillNotifier;
using MapleOverlay.TestSupport;

namespace MapleOverlay.App.Tests;

public sealed class CharacterTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "mapleoverlay-ch-" + Guid.NewGuid().ToString("N"));
    private readonly FakeAlertServices _alerts = new();
    private readonly ManualUiDispatcher _dispatcher = new();

    public void Dispose()
    {
        if (Directory.Exists(_root))
        {
            Directory.Delete(_root, recursive: true);
        }
    }

    private SettingsStore Store() => new(Path.Combine(_root, "settings.json"), new FakeClock());

    private (SkillNotifierModule Module, CharacterStore Characters, EventBus Bus) Start(SettingsStore store)
    {
        var characters = new CharacterStore(store, [SkillNotifierModule.ModuleId]);
        var bus = new EventBus(_dispatcher);
        var module = new SkillNotifierModule();
        module.Initialize(new ModuleContext(
            bus, new FakeClock(), store.Module(module.Id), _alerts, new FakeTemplateImages(), null, characters.DataFor(module.Id)));
        module.Start();
        return (module, characters, bus);
    }

    private static IEnumerable<string> Names(SkillNotifierModule module) => module.Settings.Skills.Select(s => s.Name);

    [Fact]
    public void Skills_saved_before_characters_become_the_first_characters()
    {
        var store = Store();
        var old = new SkillNotifierSettings();
        old.AddSkill("Ultimate");
        store.Module(SkillNotifierModule.ModuleId).Set(old);

        var (module, characters, _) = Start(store);

        Assert.Equal("Character 1", Assert.Single(characters.Characters).Name);
        Assert.Equal(["Ultimate"], Names(module));

        var (again, _, _) = Start(Store());
        Assert.Equal(["Ultimate"], Names(again));
    }

    [Fact]
    public void Each_character_has_its_own_skills_and_only_the_active_ones_alert()
    {
        var (module, characters, bus) = Start(Store());
        var first = module.Settings.AddSkill("First")!;

        var second = characters.Create("Second");
        Assert.Empty(module.Settings.Skills);
        var other = module.Settings.AddSkill("Other")!;
        Assert.NotEqual(first.Id, other.Id);

        bus.Publish(new SkillReady(first.Id, TimeSpan.FromSeconds(1)));
        _dispatcher.RunPending();
        Assert.Empty(_alerts.Banners);

        characters.Select("character-1");
        Assert.Equal(["First"], Names(module));
        Assert.Equal(first.Id, Assert.Single(module.QuickslotWatches).SkillId);

        characters.Select(second.Id);
        Assert.Equal(["Other"], Names(module));
    }

    [Fact]
    public void A_copy_starts_with_the_same_skills_and_changes_on_its_own()
    {
        var (module, characters, _) = Start(Store());
        module.Settings.AddSkill("Ultimate");

        characters.Create("Alt", copyFromId: "character-1");
        Assert.Equal(["Ultimate"], Names(module));
        module.Settings.AddSkill("Extra");

        characters.Select("character-1");
        Assert.Equal(["Ultimate"], Names(module));
    }

    [Fact]
    public void Deleting_the_active_character_switches_to_another_and_the_last_one_stays()
    {
        var (module, characters, _) = Start(Store());
        module.Settings.AddSkill("First");
        var second = characters.Create("Second");
        characters.Rename(second.Id, "Renamed");
        Assert.Equal("Renamed", characters.Active.Name);

        Assert.True(characters.Delete(second.Id));

        Assert.Equal(["First"], Names(module));
        Assert.False(characters.Delete("character-1"));
    }

    [Fact]
    public void Any_character_can_be_named_by_its_id()
    {
        var (_, characters, _) = Start(Store());
        var data = characters.DataFor(SkillNotifierModule.ModuleId);
        var second = characters.Create("Second");
        characters.Select("character-1");

        Assert.Equal(("Character 1", "Second"), (data.NameOf("character-1"), data.NameOf(second.Id)));
        characters.Delete(second.Id);
        Assert.Null(data.NameOf(second.Id));
    }

    private static string[] Order(CharacterStore characters) => [.. characters.Characters.Select(c => c.Name)];

    [Fact]
    public void Moving_a_character_changes_the_order_and_keeps_the_active_one()
    {
        var store = Store();
        var (_, characters, _) = Start(store);
        characters.Rename("character-1", "Ann");
        characters.Create("Bob");
        var cy = characters.Create("Cy");
        characters.Select("character-2");
        var raised = 0;
        characters.Changed += (_, _) => raised++;

        Assert.True(characters.Move(cy.Id, 0));

        Assert.Equal(["Cy", "Ann", "Bob"], Order(characters));
        Assert.Equal("Bob", characters.Active.Name);
        Assert.Equal(1, raised);

        Assert.True(characters.Move("character-1", 2));
        Assert.Equal(["Cy", "Bob", "Ann"], Order(characters));
    }

    [Fact]
    public void Moving_ignores_no_ops_clamps_the_target_and_keeps_the_order_after_a_restart()
    {
        var (_, characters, _) = Start(Store());
        characters.Rename("character-1", "Ann");
        characters.Create("Bob");
        characters.Create("Cy");
        var raised = 0;
        characters.Changed += (_, _) => raised++;

        Assert.False(characters.Move("character-1", 0));
        Assert.False(characters.Move("nobody", 1));
        Assert.Equal(0, raised);

        Assert.True(characters.Move("character-1", 99));
        Assert.Equal(["Bob", "Cy", "Ann"], Order(characters));

        var (_, again, _) = Start(Store());
        Assert.Equal(["Bob", "Cy", "Ann"], Order(again));
        Assert.Equal("Cy", again.Active.Name);
    }
}
