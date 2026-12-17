using MapleOverlay.Core;
using MapleOverlay.Core.Alerts;
using MapleOverlay.Core.Settings;
using MapleOverlay.Core.Events;
using MapleOverlay.Features.SkillNotifier;
using MapleOverlay.TestSupport;

namespace MapleOverlay.Features.Tests.SkillNotifier;

/// <summary>The "Only during boss fights" switches: one for the watched skills, one for burst and mini burst.</summary>
public class BossFightOnlyTests
{
    private readonly FakeClock _clock = new(TimeSpan.FromSeconds(100));
    private readonly ManualUiDispatcher _dispatcher = new();
    private readonly EventBus _bus;
    private readonly FakeAlertServices _alerts = new();
    private readonly InMemorySettingsSection _section = new(SkillNotifierModule.ModuleId);
    private readonly SkillNotifierModule _module = new();

    public BossFightOnlyTests()
    {
        _bus = new EventBus(_dispatcher);
        _module.Initialize(new TestContext(_bus, _clock, _section, new FakeTemplateImages(), _alerts));
        _module.Start();
    }

    private SkillNotifierSettings Settings => _module.Settings;

    private WatchedSkill Burst => Settings.BurstReady;

    private void Publish(IOverlayEvent evt)
    {
        _bus.Publish(evt);
        _dispatcher.RunPending();
    }

    private void Ready(WatchedSkill skill, double at = 0) => Publish(new SkillReady(skill.Id, _clock.Now + TimeSpan.FromSeconds(at)));

    private void FightStarts(double at = 0) => Publish(new BossFightStarted(_clock.Now + TimeSpan.FromSeconds(at)));

    private void FightEnds(double at = 0) => Publish(new BossFightEnded(_clock.Now + TimeSpan.FromSeconds(at)));

    private WatchedSkill Skill(string name)
    {
        var skill = Settings.AddSkill(name)!;
        skill.ShowBanner = true;
        return skill;
    }

    private void WatchBurst()
    {
        Burst.Enabled = true;
        Burst.ShowBanner = true;
        Burst.Slot = new QuickslotSlot(0, 5);
    }

    [Fact]
    public void Both_switches_are_off_by_default_and_skills_alert_anywhere()
    {
        var skill = Skill("A");

        Ready(skill);

        Assert.False(Settings.SkillsOnlyInBossFights);
        Assert.False(Settings.BurstOnlyInBossFights);
        Assert.Single(_alerts.Banners);
    }

    [Fact]
    public void With_the_skills_switch_on_a_skill_is_quiet_outside_a_fight_and_alerts_in_one()
    {
        var skill = Skill("A");
        Settings.SkillsOnlyInBossFights = true;

        Ready(skill);
        Assert.Empty(_alerts.Banners);
        Assert.Equal(0, _alerts.Sounds);
        Assert.Empty(_alerts.Glows);

        Publish(new SkillUsed(skill.Id, _clock.Now + TimeSpan.FromSeconds(1)));
        FightStarts(2);
        Assert.Empty(_alerts.Banners); // used before the fight: nothing to catch up

        Ready(skill, 3);
        Assert.Single(_alerts.Banners);
    }

    [Fact]
    public void A_skill_ready_before_the_fight_alerts_once_when_it_starts()
    {
        var skill = Skill("A");
        Settings.SkillsOnlyInBossFights = true;

        Ready(skill);
        Ready(skill, 1);
        FightStarts(2);

        Assert.Single(_alerts.Banners);
        FightEnds(30);
        FightStarts(40);
        Assert.Single(_alerts.Banners); // told once, not at every fight
    }

    [Fact]
    public void After_the_fight_ends_skills_are_quiet_again()
    {
        var skill = Skill("A");
        Settings.SkillsOnlyInBossFights = true;
        FightStarts();
        Ready(skill, 1);
        FightEnds(20);

        Ready(skill, 21);

        Assert.Single(_alerts.Banners);
    }

    [Fact]
    public void Burst_follows_its_own_switch_not_the_skills_one()
    {
        WatchBurst();
        var skill = Skill("A");
        Settings.SkillsOnlyInBossFights = true;

        Ready(Burst);
        Ready(skill);

        Assert.Equal(["Burst ready"], _alerts.BurstBanner.Banners);
        Assert.Empty(_alerts.Banners);
    }

    [Fact]
    public void With_the_burst_switch_on_the_burst_waits_for_the_fight_and_alerts_at_its_start()
    {
        WatchBurst();
        var skill = Skill("A");
        Settings.BurstOnlyInBossFights = true;

        Ready(Burst);
        Ready(skill);
        Assert.Empty(_alerts.BurstBanner.Banners);
        Assert.Single(_alerts.Banners); // skills aren't limited

        FightStarts(1);
        Assert.Equal(["Burst ready"], _alerts.BurstBanner.Banners);
    }

    [Fact]
    public void Early_warnings_wait_for_a_fight_too()
    {
        WatchBurst();
        Burst.BannerLeads = [10];
        Settings.BurstOnlyInBossFights = true;

        Publish(new CooldownRead(Burst.Id, TimeSpan.FromSeconds(9), _clock.Now));
        Assert.Empty(_alerts.BurstBanner.Banners);

        FightStarts(1);
        Publish(new CooldownRead(Burst.Id, TimeSpan.FromSeconds(8), _clock.Now + TimeSpan.FromSeconds(2)));
        Assert.Equal(["Burst ready in 8s"], _alerts.BurstBanner.Banners);
    }

    [Fact]
    public void The_test_button_ignores_the_switch()
    {
        var skill = Skill("A");
        Settings.SkillsOnlyInBossFights = true;

        _module.Test(skill);

        Assert.Single(_alerts.Banners);
    }

    [Fact]
    public void Each_preset_keeps_its_own_switches()
    {
        Settings.SkillsOnlyInBossFights = true;
        Assert.True(Settings.AddPreset()); // starts as a copy of the chosen one
        Assert.True(Settings.SkillsOnlyInBossFights);
        Settings.SkillsOnlyInBossFights = false;
        Settings.BurstOnlyInBossFights = true;

        Settings.SelectPreset(0);
        Assert.True(Settings.SkillsOnlyInBossFights);
        Assert.False(Settings.BurstOnlyInBossFights);

        Settings.SelectPreset(1);
        Assert.False(Settings.SkillsOnlyInBossFights);
        Assert.True(Settings.BurstOnlyInBossFights);
    }

    [Fact]
    public void The_switches_are_saved_and_loaded()
    {
        Settings.SkillsOnlyInBossFights = true;
        Settings.BurstOnlyInBossFights = true;

        var loaded = new SkillNotifierSettings();
        loaded.CopyFrom(_section.Get<SkillNotifierSettings>());

        Assert.True(loaded.SkillsOnlyInBossFights);
        Assert.True(loaded.BurstOnlyInBossFights);
    }

    [Fact]
    public void A_held_skill_is_forgotten_when_detection_pauses()
    {
        var skill = Skill("A");
        Settings.SkillsOnlyInBossFights = true;
        Ready(skill);

        Publish(new DetectionPaused(_clock.Now + TimeSpan.FromSeconds(1)));
        FightStarts(2);

        Assert.Empty(_alerts.Banners);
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
