using System.IO;
using MapleOverlay.App.Characters;
using MapleOverlay.App.Modules;
using MapleOverlay.App.Overlay;
using MapleOverlay.App.QuickMenu;
using MapleOverlay.App.Tray;
using MapleOverlay.Core;
using MapleOverlay.Core.Events;
using MapleOverlay.Core.Settings;
using MapleOverlay.Features.SkillNotifier;
using MapleOverlay.Features.Summons;
using MapleOverlay.TestSupport;

namespace MapleOverlay.App.Tests;

/// <summary>The quick menu's preset flyout, against real settings files, characters and modules.</summary>
public sealed class QuickMenuPresetTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "mapleoverlay-qp-" + Guid.NewGuid().ToString("N"));
    private readonly FakeAlertServices _alerts = new();
    private readonly ManualUiDispatcher _dispatcher = new();

    public void Dispose()
    {
        if (Directory.Exists(_root))
        {
            Directory.Delete(_root, recursive: true);
        }
    }

    private sealed class NoTimer : IDisposable
    {
        public void Dispose() { }
    }

    private sealed record Running(SkillNotifierModule Skills, SummonTimersModule Summons, CharacterStore Characters);

    // Started the way the App starts them: both modules on one settings file, saved per character.
    private Running Start()
    {
        var store = new SettingsStore(Path.Combine(_root, "settings.json"), new FakeClock());
        var characters = new CharacterStore(store, [SkillNotifierModule.ModuleId, SummonTimersModule.ModuleId]);
        var bus = new EventBus(_dispatcher);
        var skills = new SkillNotifierModule();
        skills.Initialize(new ModuleContext(
            bus, new FakeClock(), store.Module(skills.Id), _alerts, new FakeTemplateImages(), null, characters.DataFor(skills.Id)));
        var summons = new SummonTimersModule((_, _) => new NoTimer());
        summons.Initialize(new ModuleContext(
            bus, new FakeClock(), store.Module(summons.Id), _alerts, new FakeTemplateImages(), null, characters.DataFor(summons.Id)));
        skills.Start();
        summons.Start();
        return new Running(skills, summons, characters);
    }

    // What the App gives the quick menu for a character.
    private static IReadOnlyList<PresetGroup> Presets(Running app, string characterId) =>
        new[]
        {
            PresetGroup.Skills(
                characterId, app.Characters.Active.Id, app.Skills.Settings,
                () => app.Characters.SectionFor(characterId, SkillNotifierModule.ModuleId).Get<SkillNotifierCharacterSettings>(),
                app.Characters.Select),
            PresetGroup.Summons(
                characterId, app.Characters.Active.Id, app.Summons.Settings,
                () => app.Characters.SectionFor(characterId, SummonTimersModule.ModuleId).Get<SummonCharacterSettings>(),
                app.Characters.Select),
        }.OfType<PresetGroup>().ToList();

    private static PresetGroup Group(IReadOnlyList<PresetGroup> groups, string title) => groups.Single(g => g.Title == title);

    [Fact]
    public void A_character_with_one_preset_of_each_has_no_flyout()
    {
        var app = Start();

        Assert.Empty(Presets(app, app.Characters.Active.Id));

        app.Skills.Settings.AddPreset();
        var groups = Presets(app, app.Characters.Active.Id);
        Assert.Equal(PresetGroup.SkillTitle, Assert.Single(groups).Title);
        Assert.Equal(["Preset 1", "Preset 2"], groups[0].Names);
        Assert.Equal(1, groups[0].Active); // a new preset is chosen
    }

    [Fact]
    public void A_skill_preset_picked_in_the_menu_takes_effect_live_and_survives_a_restart()
    {
        var app = Start();
        app.Skills.Settings.AddSkill("Ultimate");
        app.Skills.Settings.AddPreset();
        app.Skills.Settings.ClearPreset();
        app.Skills.Settings.AddSkill("Training");
        var rebuilt = 0;
        app.Skills.QuickslotWatchesChanged += (_, _) => rebuilt++;

        Group(Presets(app, app.Characters.Active.Id), PresetGroup.SkillTitle).Select(0);

        Assert.Equal(0, app.Skills.Settings.ActivePreset);
        Assert.Equal(["Ultimate"], app.Skills.Settings.Skills.Select(s => s.Name));
        Assert.True(rebuilt > 0); // the quickslot watches were rebuilt, as for a pick on the settings page
        Assert.Equal(0, Group(Presets(app, app.Characters.Active.Id), PresetGroup.SkillTitle).Active);

        var again = Start();
        Assert.Equal(0, again.Skills.Settings.ActivePreset);
        Assert.Equal(["Ultimate"], again.Skills.Settings.Skills.Select(s => s.Name));
    }

    [Fact]
    public void A_summon_preset_pick_leaves_the_skill_preset_alone()
    {
        var app = Start();
        app.Skills.Settings.AddPreset();
        app.Summons.Settings.AddPreset();
        var groups = Presets(app, app.Characters.Active.Id);

        Group(groups, PresetGroup.SummonTitle).Select(0);

        Assert.Equal(0, app.Summons.Settings.ActivePreset);
        Assert.Equal(1, app.Skills.Settings.ActivePreset);
        var again = Start();
        Assert.Equal(0, again.Summons.Settings.ActivePreset);
        Assert.Equal(1, again.Skills.Settings.ActivePreset);
    }

    [Fact]
    public void Another_characters_presets_come_from_its_saved_settings_and_a_pick_switches_to_it()
    {
        var app = Start();
        var first = app.Characters.Active.Id;
        var second = app.Characters.Create("Second").Id; // switches to it
        app.Skills.Settings.AddPreset();
        app.Skills.Settings.PresetName = "Bossing";
        app.Skills.Settings.SelectPreset(0);
        app.Characters.Select(first);
        Assert.Empty(Presets(app, first));

        var theirs = Group(Presets(app, second), PresetGroup.SkillTitle);
        Assert.Equal(["Preset 1", "Bossing"], theirs.Names);
        Assert.Equal(0, theirs.Active);

        theirs.Select(1);

        Assert.Equal(second, app.Characters.Active.Id);
        Assert.Equal(1, app.Skills.Settings.ActivePreset);
        Assert.Equal("Bossing", app.Skills.Settings.PresetName);
        var again = Start();
        Assert.Equal(second, again.Characters.Active.Id);
        Assert.Equal("Bossing", again.Skills.Settings.PresetName);
    }

    [Fact]
    public void The_menu_gives_each_character_its_presets()
    {
        var registry = new ModuleRegistry();
        ModuleRegistrations.RegisterAll(registry);
        var overlay = new OverlayController(
            registry, _ => throw new InvalidOperationException(),
            new ModuleEnablement(new InMemorySettingsSection()), new WidgetLayout(new InMemorySettingsSection()),
            new StubGameWindowTracker(GameWindowState.NotFound), new QuickMenuTests.NoView());
        var characters = new CharacterMenu([("a", "Main"), ("b", "Alt")], "a", _ => { }, () => { }, () => { }, () => { });
        PresetGroup skills = new(PresetGroup.SkillTitle, ["One", "Two"], 0, _ => { });

        var entries = QuickMenuContents.Build(
            characters, overlay, new PipelineMenu("Running", true, () => { }, false, () => { }),
            () => { }, () => { }, () => { }, presetsFor: id => id == "a" ? [skills] : []);

        Assert.Equal([skills], entries.Single(e => e.Text == "Main").Presets);
        Assert.Empty(entries.Single(e => e.Text == "Alt").Presets);
        Assert.All(entries.Where(e => e.Group != QuickMenuContents.Characters), e => Assert.Empty(e.Presets));
    }
}
