using System.Text.Json;
using MapleOverlay.Core;
using MapleOverlay.Core.Alerts;
using MapleOverlay.Core.Events;
using MapleOverlay.Core.Settings;
using MapleOverlay.Features.SkillNotifier;
using MapleOverlay.TestSupport;

namespace MapleOverlay.Features.Tests.SkillNotifier;

/// <summary>"Glow until used": the glow lasts until the skill's use, with a safety limit, and stops whenever a use can no longer be seen.</summary>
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
    public void New_skills_use_the_fixed_glow_length_and_the_limit_defaults_to_10_seconds()
    {
        var skill = _module.Settings.AddSkill("A")!;

        Assert.False(skill.GlowUntilUsed);
        Assert.Equal(10, _module.Settings.GlowUntilUsedLimitSeconds);
    }

    [Fact]
    public void A_fixed_length_skill_asks_for_the_alerts_page_length()
    {
        StartModule();
        var skill = AddCalibrated("A", CellR);

        Publish(new SkillReady(skill.Id, _clock.Now));

        Assert.Equal([(TimeSpan?)null], _alerts.GlowLengths);
    }

    [Fact]
    public void A_glow_until_used_skill_glows_for_the_safety_limit_and_its_use_ends_it()
    {
        StartModule();
        _module.Settings.GlowUntilUsedLimitSeconds = 45; // the new skill copies it
        var skill = AddCalibrated("A", CellR);
        skill.GlowUntilUsed = true;

        Publish(new SkillReady(skill.Id, _clock.Now));
        Assert.Equal([(TimeSpan?)TimeSpan.FromSeconds(45)], _alerts.GlowLengths);
        Assert.Equal([skill.Id], _alerts.GlowSkillIds);

        Publish(new SkillUsed(skill.Id, _clock.Now + TimeSpan.FromSeconds(20)));
        Assert.Equal([skill.Id], _alerts.CancelledGlows);
    }

    [Fact]
    public void The_test_button_uses_the_alerts_page_length_even_for_glow_until_used()
    {
        StartModule();
        var skill = AddCalibrated("A", CellR);
        skill.GlowUntilUsed = true;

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
        a.GlowUntilUsed = true;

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
        a.GlowUntilUsed = true;
        Publish(new SkillReady(a.Id, _clock.Now));

        _module.Stop();

        Assert.Equal([a.Id], _alerts.CancelledGlows);
    }

    [Theory]
    [InlineData(0, 1)]
    [InlineData(1, 1)]
    [InlineData(7, 7)]
    [InlineData(45, 45)]
    [InlineData(60, 60)]
    [InlineData(600, 60)]
    public void The_safety_limit_is_clamped_to_1_to_60_seconds(int value, int expected)
    {
        var settings = new SkillNotifierSettings { GlowUntilUsedLimitSeconds = value };

        Assert.Equal(expected, settings.GlowUntilUsedLimitSeconds);
    }

    [Fact]
    public void Glow_until_used_and_the_limit_are_saved_and_loaded()
    {
        StartModule();
        var skill = _module.Settings.AddSkill("A")!;
        skill.GlowUntilUsed = true;
        _module.Settings.GlowUntilUsedLimitSeconds = 50;

        var saved = _section.Get<SkillNotifierSettings>();
        Assert.True(Assert.Single(saved.Skills).GlowUntilUsed);
        Assert.Equal(50, saved.GlowUntilUsedLimitSeconds);

        var copy = new SkillNotifierSettings();
        copy.CopyFrom(saved);
        Assert.True(Assert.Single(copy.Skills).GlowUntilUsed);
        Assert.Equal(50, copy.GlowUntilUsedLimitSeconds);
    }

    [Fact]
    public void Files_without_the_new_settings_load_the_defaults()
    {
        var loaded = JsonSerializer.Deserialize<SkillNotifierSettings>(
            """{ "skills": [ { "id": "skill-notifier-1", "name": "A" } ], "nextSkillNumber": 2 }""", SettingsJson.Options)!;

        Assert.False(Assert.Single(loaded.Skills).GlowUntilUsed);
        Assert.Equal(SkillNotifierSettings.DefaultGlowUntilUsedLimitSeconds, loaded.GlowUntilUsedLimitSeconds);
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
