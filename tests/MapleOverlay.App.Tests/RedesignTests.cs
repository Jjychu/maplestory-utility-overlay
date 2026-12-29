using System.IO;
using System.Text.Json;
using MapleOverlay.App.Alerts;
using MapleOverlay.App.Modules;
using MapleOverlay.App.Overlay;
using MapleOverlay.App.QuickMenu;
using MapleOverlay.App.Settings;
using MapleOverlay.App.Tray;
using MapleOverlay.Calibration;
using MapleOverlay.Core.Alerts;
using MapleOverlay.Core.Calibration;
using MapleOverlay.Core.Settings;
using MapleOverlay.Features.Fatal;
using MapleOverlay.Features.SkillNotifier;
using MapleOverlay.Features.Summons;
using MapleOverlay.TestSupport;

namespace MapleOverlay.App.Tests;

public sealed class SoundMigrationTests : IDisposable
{
    private readonly string _folder = Path.Combine(Path.GetTempPath(), "MapleOverlayTests", Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_folder))
        {
            Directory.Delete(_folder, recursive: true);
        }
    }

    [Fact]
    public void The_old_shared_sound_is_copied_to_every_skill_and_fatal_once()
    {
        var store = new SettingsStore(Path.Combine(_folder, "settings.json"), new FakeClock());
        store.Global(AlertSettings.SectionKey).Set(new AlertSettings { Volume = 0.3, CustomSoundPath = "my.wav" });
        var skills = store.Module(SkillNotifierModule.ModuleId);
        var saved = new SkillNotifierSettings();
        saved.AddSkill("A");
        saved.AddSkill("B");
        skills.Set(saved);
        var fatal = store.Module("fatal");
        fatal.Set(new FatalSettings { DisplayMode = FatalDisplayMode.BossFightsOnly });

        SoundMigration.Run(store, [skills], fatal);

        var migrated = skills.Get<SkillNotifierSettings>();
        Assert.Equal(["A", "B"], migrated.Skills.Select(s => s.Name));
        Assert.All(migrated.Skills, s => Assert.Equal((0.3, "my.wav"), (s.SoundVolume, s.SoundPath)));
        var tracker = fatal.Get<FatalSettings>();
        // Boss fights can be told now, so a saved "only during boss fights" is kept.
        Assert.Equal((0.3, "my.wav", FatalDisplayMode.BossFightsOnly), (tracker.SoundVolume, tracker.SoundPath, tracker.DisplayMode));
        Assert.False(tracker.PlaySoundAtZero); // off unless the player turned it on

        migrated.Skills[0].SoundVolume = 0.9;
        skills.Set(migrated);
        SoundMigration.Run(store, [skills], fatal);
        Assert.Equal(0.9, skills.Get<SkillNotifierSettings>().Skills[0].SoundVolume);
    }
}

public sealed class VolumeCurveTests : IDisposable
{
    private readonly string _folder = Path.Combine(Path.GetTempPath(), "MapleOverlayTests", Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_folder))
        {
            Directory.Delete(_folder, recursive: true);
        }
    }

    [Fact]
    public void Sounds_start_in_the_middle_of_the_slider_well_below_full()
    {
        Assert.Equal(0.5, SoundDefaults.Volume);
        Assert.Equal(0.15, SoundDefaults.AmplitudeOf(SoundDefaults.Volume), 9);
        Assert.Equal(0, SoundDefaults.AmplitudeOf(0));
        Assert.Equal(1, SoundDefaults.AmplitudeOf(1));
        Assert.Equal(0.4, SoundDefaults.AmplitudeOf(SoundDefaults.VolumeOf(0.4)), 9);
        Assert.Equal(SoundDefaults.Volume, new AlertSettings().Volume);
        Assert.Equal(SoundDefaults.Volume, new WatchedSkill().SoundVolume);
        Assert.Equal(SoundDefaults.Volume, new Summon().SoundVolume);
        Assert.Equal(SoundDefaults.Volume, new FatalSettings().SoundVolume);
    }

    [Fact]
    public void A_new_install_gets_the_quieter_volume_saved_for_fatal()
    {
        var store = new SettingsStore(Path.Combine(_folder, "settings.json"), new FakeClock());
        var fatal = store.Module("fatal");

        SoundMigration.Run(store, [], fatal);

        Assert.Equal(SoundDefaults.Volume, fatal.Get<FatalSettings>().SoundVolume);
    }

    [Theory]
    [InlineData(0, 0)]
    [InlineData(0.05, 0.33)] // turned far down: sounds the same
    [InlineData(0.15, 0.5)]
    [InlineData(0.25, 0.5)] // and up to the old default: the new default
    [InlineData(0.55, 0.5)]
    [InlineData(0.7000000000000001, 0.5)]
    [InlineData(0.9, 0.96)] // turned up: sounds the same
    [InlineData(1, 1)]
    public void A_saved_volume_moves_onto_the_curve(double saved, double expected)
    {
        var store = new SettingsStore(Path.Combine(_folder, "settings.json"), new FakeClock());
        var fatal = store.Module("fatal");
        fatal.Set(new FatalSettings { SoundVolume = saved });

        VolumeCurveMigration.Run(store, [fatal]);

        Assert.Equal(expected, fatal.Get<FatalSettings>().SoundVolume);
    }

    [Fact]
    public void Skills_and_summons_move_too_also_in_presets_and_only_once()
    {
        var store = new SettingsStore(Path.Combine(_folder, "settings.json"), new FakeClock());
        var skills = store.Global("character-1-skill-notifier");
        skills.Set(new SkillNotifierCharacterSettings
        {
            Skills = [new() { Id = "skill-notifier-1", Name = "A", SoundVolume = 0.7 }],
            Presets = [new() { Name = "Other", Skills = [new() { Id = "skill-notifier-2", SoundVolume = 0.9 }] }],
        });
        var summons = store.Global("character-1-summon-timers");
        summons.Set(new SummonCharacterSettings
        {
            Summons = [new() { Id = SummonSettings.JanusId, SoundVolume = 0.25 }],
            Presets = [new() { Name = "Other", Summons = [new() { Id = SummonSettings.ErdaShowerId, SoundVolume = 0.05 }] }],
        });

        VolumeCurveMigration.Run(store, [skills, summons]);

        var migrated = skills.Get<SkillNotifierCharacterSettings>();
        Assert.Equal(("A", 0.5), (migrated.Skills[0].Name, migrated.Skills[0].SoundVolume));
        Assert.Equal(0.96, migrated.Presets[0].Skills[0].SoundVolume);
        var timers = summons.Get<SummonCharacterSettings>();
        Assert.Equal(0.5, timers.Summons[0].SoundVolume);
        Assert.Equal(0.33, timers.Presets[0].Summons[0].SoundVolume);

        // What the player sets afterwards stays.
        migrated.Skills[0].SoundVolume = 0.7;
        skills.Set(migrated);
        VolumeCurveMigration.Run(store, [skills, summons]);
        Assert.Equal(0.7, skills.Get<SkillNotifierCharacterSettings>().Skills[0].SoundVolume);
    }
}

public sealed class HomeStatusTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "MapleOverlayTests", Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_root))
        {
            Directory.Delete(_root, recursive: true);
        }
    }

    private static readonly CalibrationRequirements Needs = new(
        [
            new RegionRequirement(KnownRegions.BuffBar, "Buff bar"),
            new RegionRequirement(KnownRegions.BuffFavorites, "Buff favorites", IsOptional: true),
        ],
        [new IconRequirement("fatal", "Fatal icon", [KnownRegions.BuffBar])]);

    private static readonly GameWindowState Visible = new(GameWindowStatus.Visible, new MapleOverlay.App.Overlay.PixelRect(0, 0, 1280, 720));

    [Fact]
    public void Calibration_says_what_is_missing_and_lists_optional_items_without_a_warning()
    {
        var (text, warning, items) = HomeStatus.Calibration(new CalibrationProfileStore(_root), Visible, "default", Needs);

        Assert.Equal(("2 missing", true), (text, warning));
        Assert.Equal(
            [("Buff bar", false, false), ("Buff favorites", false, true), ("Fatal icon", false, false)],
            items.Select(i => (i.Name, i.Found, i.Optional)));
    }

    private static CalibrationProfile Profile(int width, int height, string uiScale, bool withFatal)
    {
        var size = new MapleOverlay.Calibration.PixelRect(0, 0, 4, 4);
        return new CalibrationProfile(
            new ProfileKey(new PixelSize(width, height), uiScale), new PixelSize(4, 4),
            new Dictionary<string, MapleOverlay.Calibration.PixelRect> { [KnownRegions.BuffBar] = new(1, 1, 10, 10) },
            withFatal
                ? [new IconTemplate("fatal", "Fatal", [KnownRegions.BuffBar], size, new TemplateImage(4, 4, new byte[64]))]
                : []);
    }

    [Fact]
    public void An_icon_other_calibrations_provide_is_listed_as_scaled_and_is_not_missing()
    {
        var store = new CalibrationProfileStore(_root);
        store.Save(Profile(1280, 720, "default", withFatal: true));
        store.Save(Profile(2560, 1440, "ideal", withFatal: false)); // its regions, no icon
        var large = Visible with { ClientBounds = Visible.ClientBounds with { Width = 2560, Height = 1440 } };

        var (text, warning, items) = HomeStatus.Calibration(store, large, "ideal", Needs);

        Assert.Equal(("Ready", false), (text, warning));
        var fatal = Assert.Single(items, i => i.Name == "Fatal icon");
        Assert.True(fatal.Scaled);
    }

    [Fact]
    public void A_size_without_regions_still_needs_calibration_but_counts_only_them_as_missing()
    {
        var store = new CalibrationProfileStore(_root);
        store.Save(Profile(1280, 720, "default", withFatal: true));
        var large = Visible with { ClientBounds = Visible.ClientBounds with { Width = 2560, Height = 1440 } };

        var (text, warning, items) = HomeStatus.Calibration(store, large, "ideal", Needs);

        Assert.Equal(("1 missing", true), (text, warning)); // the buff bar; Fatal will be scaled once it exists
        Assert.Equal(
            [("Buff bar", false, false), ("Buff favorites", false, false), ("Fatal icon", false, true)],
            items.Select(i => (i.Name, i.Found, i.Scaled)));
    }

    [Fact]
    public void Calibration_is_not_needed_with_nothing_on_and_unknown_without_the_game()
    {
        var store = new CalibrationProfileStore(_root);

        Assert.Equal("Not needed", HomeStatus.Calibration(store, Visible, "default", CalibrationRequirements.None).Text);
        Assert.False(HomeStatus.Calibration(store, GameWindowState.NotFound, "default", Needs).Warning);
        Assert.Equal(("Not running", true), HomeStatus.Game(GameWindowState.NotFound));
        Assert.Equal(("Found, 1280×720", false), HomeStatus.Game(Visible));
        Assert.Equal(("Found, 1280×720", false), HomeStatus.Game(Visible, "ideal")); // both ratios draw the same here
        var large = Visible with { ClientBounds = Visible.ClientBounds with { Width = 2560, Height = 1440 } };
        Assert.Equal(("Found, 2560×1440, Default ratio", false), HomeStatus.Game(large, "default"));
        Assert.Equal(("Found, 2560×1440, Ideal ratio", false), HomeStatus.Game(large, "ideal"));
    }
}

public class RedesignedQuickMenuTests
{
    private static IReadOnlyList<QuickMenuEntry> Build(Action? calibrate = null, Action? screenshot = null, bool close = true)
    {
        var registry = new ModuleRegistry();
        ModuleRegistrations.RegisterAll(registry);
        var overlay = new OverlayController(
            registry, _ => throw new InvalidOperationException(),
            new ModuleEnablement(new InMemorySettingsSection()), new WidgetLayout(new InMemorySettingsSection()),
            new StubGameWindowTracker(GameWindowState.NotFound), new NoView());
        return QuickMenuContents.Build(
            new CharacterMenu([("a", "Main")], "a", _ => { }, () => { }, () => { }, () => { }),
            overlay, new PipelineMenu("Running", true, () => { }, false, () => { }),
            () => { }, () => { }, () => { }, calibrate, screenshot, close);
    }

    private sealed class NoView : IOverlayView
    {
        public event EventHandler<WidgetMovedEventArgs>? WidgetMoved { add { } remove { } }

        public event EventHandler<WidgetResizedEventArgs>? WidgetResized { add { } remove { } }

        public event EventHandler? EditDoneRequested { add { } remove { } }

        public void ShowGameWindow(GameWindowState state) { }

        public void AddWidget(string moduleId, string displayName, object? widget, PixelPoint position, double scale = 1) { }

        public void RemoveWidget(string moduleId) { }

        public void SetEditMode(bool editing) { }
    }

    [Fact]
    public void Toggles_have_detection_first_and_edit_layout_is_an_action()
    {
        var entries = Build();

        Assert.Equal(
            ["Main", "Detection", "Fatal Tracker", "Skill Notifier", "Summon Notifier", "Boss Bind", "Charge Tracker", "Damage Graph", "Edit layout", "Open MapleOverlay", "Calibrate"],
            entries.Select(e => e.Text));
        Assert.Equal([true, true, true, true, true, true, true], entries.Where(e => e.Group == QuickMenuContents.Toggles).Select(e => e.IsSwitch));
        Assert.False(entries.Single(e => e.Text == "Edit layout").IsSwitch);
        Assert.All(entries.Where(e => e.IsSwitch), e => Assert.True(e.KeepsOpen)); // toggling leaves the menu up
        Assert.False(entries[0].KeepsOpen);
    }

    [Fact]
    public void Calibrate_comes_first_and_in_amber_only_when_needed_and_the_screenshot_only_with_the_debug_view()
    {
        var entries = Build(calibrate: () => { }, screenshot: () => { }, close: false);

        Assert.True(entries[0].IsWarning);
        Assert.Equal("Calibrate (needed)", entries[0].Text);
        Assert.Equal("Save debug screenshot", entries[^1].Text);
        Assert.True(entries.Single(e => e.Text == "Main").KeepsOpen);
        Assert.DoesNotContain(entries, e => e.Text == "Calibrate");
        Assert.DoesNotContain(Build(), e => e.IsWarning || e.Text == "Save debug screenshot");
    }
}
