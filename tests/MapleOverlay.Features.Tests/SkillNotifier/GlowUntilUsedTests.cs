using System.Text.Json;
using MapleOverlay.Core;
using MapleOverlay.Core.Alerts;
using MapleOverlay.Core.Events;
using MapleOverlay.Core.Settings;
using MapleOverlay.Features.SkillNotifier;
using MapleOverlay.TestSupport;

namespace MapleOverlay.Features.Tests.SkillNotifier;

/// <summary>A glow lasts until the skill's use, at most its max duration, and stops whenever a use can no longer be seen.</summary>
public class GlowUntilUsedTests
{
    private static readonly ClientRect CellR = new(814, 640, 32, 32);
    private static readonly ClientRect CellF = new(814, 675, 32, 32);

    private readonly FakeClock _clock = new(TimeSpan.FromSeconds(100));
    private readonly ManualUiDispatcher _dispatcher = new();
    private readonly EventBus _bus;
    private readonly FakeAlertServices _alerts = new();
    private readonly InMemorySettingsSection _section = new(SkillNotifierModule.ModuleId);
    private readonly FakeTemplateImages _images = new();
    private readonly SkillNotifierModule _module = new();

    public GlowUntilUsedTests()
    {
        _bus = new EventBus(_dispatcher);
    }

    [Fact]
    public void A_glow_asks_for_the_skills_own_max_duration_and_the_skills_use_ends_it()
    {
        StartModule();
        var skill = AddCalibrated("A", CellR);
        skill.GlowMilliseconds = 25000;

        Publish(new SkillReady(skill.Id, _clock.Now));
        Assert.Equal([(TimeSpan?)null], _alerts.GlowLengths); // the length comes in the tuning
        Assert.Equal(25000, Assert.Single(_alerts.GlowTunings)!.Milliseconds);
        Assert.Equal([skill.Id], _alerts.GlowSkillIds);

        Publish(new SkillUsed(skill.Id, _clock.Now + TimeSpan.FromSeconds(20)));
        Assert.Equal([skill.Id], _alerts.CancelledGlows);
    }

    [Fact]
    public void The_test_button_uses_the_alerts_page_length()
    {
        StartModule();
        var skill = AddCalibrated("A", CellR);

        _module.Test(skill);

        Assert.Equal([(TimeSpan?)null], _alerts.GlowLengths);
    }

    [Fact]
    public void Detection_pausing_stops_every_glow_the_module_started_and_nothing_else()
    {
        StartModule();
        var a = AddCalibrated("A", CellR);
        var b = AddCalibrated("B", CellF);
        AddCalibrated("C", new ClientRect(849, 640, 32, 32)); // never ready: no glow to stop

        Publish(new SkillReady(a.Id, _clock.Now));
        Publish(new SkillReady(b.Id, _clock.Now));
        Publish(new DetectionPaused(_clock.Now));

        Assert.Equal(new[] { a.Id, b.Id }, _alerts.CancelledGlows.Order());

        Publish(new DetectionPaused(_clock.Now)); // nothing glowing any more
        Assert.Equal(2, _alerts.CancelledGlows.Count);
    }

    [Fact]
    public void A_used_skill_is_not_cancelled_again_when_detection_pauses()
    {
        StartModule();
        var a = AddCalibrated("A", CellR);
        Publish(new SkillReady(a.Id, _clock.Now));
        Publish(new SkillUsed(a.Id, _clock.Now));

        Publish(new DetectionPaused(_clock.Now));

        Assert.Equal([a.Id], _alerts.CancelledGlows);
    }

    [Fact]
    public void Recalibration_removing_a_skill_or_switching_its_glow_off_stops_its_glow()
    {
        StartModule();
        var a = AddCalibrated("A", CellR);
        var b = AddCalibrated("B", CellF);
        Publish(new SkillReady(a.Id, _clock.Now));
        Publish(new SkillReady(b.Id, _clock.Now));

        b.Glow = false;
        Assert.Equal([b.Id], _alerts.CancelledGlows);

        _module.Settings.RemoveSkill(a);
        Assert.Equal(new[] { b.Id, a.Id }, _alerts.CancelledGlows);

        var c = AddCalibrated("C", CellR);
        Publish(new SkillReady(c.Id, _clock.Now));
        _images.Set(c.Id, Cell(CellF)); // the wizard saved a new profile: the cell may have moved
        Assert.Equal(new[] { b.Id, a.Id, c.Id }, _alerts.CancelledGlows);
    }

    [Fact]
    public void Stopping_the_module_stops_its_glows()
    {
        StartModule();
        var a = AddCalibrated("A", CellR);
        Publish(new SkillReady(a.Id, _clock.Now));

        _module.Stop();

        Assert.Equal([a.Id], _alerts.CancelledGlows);
    }

    [Fact]
    public void Older_files_with_glow_until_used_carry_their_at_most_over_as_the_max_duration()
    {
        var until = JsonSerializer.Deserialize<WatchedSkill>(
            """{ "glowUntilUsed": true, "glowUntilUsedSeconds": 20, "glowMilliseconds": 1000, "hasOwnGlow": true }""", SettingsJson.Options)!;
        Assert.Equal(20000, until.GlowMilliseconds);

        var setTime = JsonSerializer.Deserialize<WatchedSkill>(
            """{ "glowUntilUsed": false, "glowUntilUsedSeconds": 45, "glowMilliseconds": 2500, "hasOwnGlow": true }""", SettingsJson.Options)!;
        Assert.Equal(2500, setTime.GlowMilliseconds);

        var saved = JsonSerializer.Serialize(until, SettingsJson.Options);
        Assert.DoesNotContain("glowUntilUsed", saved, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void The_max_duration_is_saved_and_loaded()
    {
        StartModule();
        var skill = _module.Settings.AddSkill("A")!;
        skill.GlowMilliseconds = 7000;

        var saved = _section.Get<SkillNotifierSettings>();
        Assert.Equal(7000, Assert.Single(saved.Skills).GlowMilliseconds);

        var copy = new SkillNotifierSettings();
        copy.CopyFrom(saved);
        Assert.Equal(7000, Assert.Single(copy.Skills).GlowMilliseconds);
    }

    [Fact]
    public void A_pattern_name_this_version_no_longer_has_keeps_the_skills()
    {
        var loaded = JsonSerializer.Deserialize<SkillNotifierSettings>(
            """{ "skills": [ { "id": "skill-notifier-1", "name": "A", "borderPattern": "frameAndCorners", "borderMotion": "gone" } ], "screenGlowPattern": "sweep", "nextSkillNumber": 2 }""",
            SettingsJson.Options)!;

        var skill = Assert.Single(loaded.Skills);
        Assert.Equal("A", skill.Name);
        Assert.Equal(ScreenGlowPattern.Edges, skill.BorderPattern);
        Assert.Equal(ScreenGlowMotion.Steady, skill.BorderMotion);
    }

    private WatchedSkill AddCalibrated(string name, ClientRect cell)
    {
        var skill = _module.Settings.AddSkill(name)!;
        _images.Set(skill.Id, Cell(cell));
        return skill;
    }

    private static TemplateImageData Cell(ClientRect source) =>
        FakeTemplateImages.Solid(source.Width, source.Height, 10, 20, 30) with { Source = source };

    private void StartModule()
    {
        _module.Initialize(new TestContext(_bus, _clock, _section, _images, _alerts));
        _module.Start();
    }

    private void Publish(IOverlayEvent evt)
    {
        _bus.Publish(evt);
        _dispatcher.RunPending();
    }

    private sealed class TestContext(IEventSubscriber events, IClock clock, ISettingsSection settings, ITemplateImages images, IAlertServices alerts) : IModuleContext
    {
        public IEventSubscriber Events { get; } = events;

        public IClock Clock { get; } = clock;

        public ISettingsSection Settings { get; } = settings;

        public IAlertServices Alerts { get; } = alerts;

        public ITemplateImages TemplateImages { get; } = images;
    }
}
