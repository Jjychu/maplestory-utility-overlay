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

    /// <summary>The quickslot detector's look at the bar as the fight started: these skills are up.</summary>
    private void Looked(double at, params WatchedSkill[] up) =>
        Publish(new SkillsUpAtFightStart(_clock.Now + TimeSpan.FromSeconds(at), [.. up.Select(s => s.Id)], []));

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
    public void The_Home_list_follows_the_switches()
    {
        var skill = Skill("A");
        skill.PlaySound = false;
        Assert.DoesNotContain(_module.ActiveAlerts, a => a.Ready); // no slot and no box: nothing can fire

        skill.ShowBanner = false;
        skill.Glow = false;
        skill.BorderGlow = false;
        Assert.Empty(_module.ActiveAlerts);

        skill.ShowBanner = true;
        Settings.SkillsOnlyInBossFights = true;
        var alert = Assert.Single(_module.ActiveAlerts);
        Assert.Equal((AlertKinds.Banner, "boss fights"), (alert.Kinds, alert.Note));

        skill.Enabled = false;
        Assert.Empty(_module.ActiveAlerts);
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
    public void A_skill_ready_before_the_fight_gets_no_banner_or_sound_when_it_starts()
    {
        var skill = Skill("A");
        Settings.SkillsOnlyInBossFights = true;

        Ready(skill);
        Ready(skill, 1);
        FightStarts(2);
        Looked(2.3, skill);

        Assert.Empty(_alerts.Banners); // only its glows show at a fight start
        Assert.Equal(0, _alerts.Sounds);
    }

    [Fact]
    public void A_skill_up_at_a_fight_start_never_gets_a_banner_there()
    {
        var skill = Skill("A");
        Settings.SkillsOnlyInBossFights = true;

        FightStarts(2);
        Looked(2.3, skill);
        FightEnds(30);
        FightStarts(40);
        Looked(40.3, skill);

        Assert.Empty(_alerts.Banners);
    }

    [Fact]
    public void A_held_skill_found_not_up_alerts_nothing_and_is_forgotten()
    {
        var skill = Skill("A");
        Settings.SkillsOnlyInBossFights = true;

        Ready(skill);
        FightStarts(2);
        Publish(new SkillsUpAtFightStart(_clock.Now + TimeSpan.FromSeconds(2.3), [], [skill.Id]));
        FightEnds(30);
        FightStarts(40);

        Assert.Empty(_alerts.Banners);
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
    public void With_the_burst_switch_on_the_burst_waits_for_the_fight_and_shows_its_screen_glow_at_its_start()
    {
        WatchBurst();
        Burst.BorderGlow = true;
        Burst.BorderOnSkipOnly = false;
        var skill = Skill("A");
        Settings.BurstOnlyInBossFights = true;

        Ready(Burst);
        Ready(skill);
        Assert.Empty(_alerts.BurstBanner.Banners);
        Assert.Single(_alerts.Banners); // skills aren't limited
        Assert.Empty(_alerts.Borders);

        FightStarts(1);
        Assert.Single(_alerts.Borders);
        Assert.Empty(_alerts.BurstBanner.Banners); // no banner or sound at a fight start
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

    private WatchedSkill ScreenGlowSkill(string name)
    {
        var skill = Skill(name);
        skill.PlaySound = true;
        skill.BorderGlow = true;
        skill.BorderOnSkipOnly = false;
        return skill;
    }

    [Fact]
    public void With_only_the_screen_glow_switch_on_the_other_alerts_go_off_and_the_screen_glow_waits_for_the_fight()
    {
        var skill = ScreenGlowSkill("A");
        Settings.ScreenGlowOnlyInBossFights = true;

        Ready(skill);
        Assert.Single(_alerts.Banners);
        Assert.Equal(1, _alerts.Sounds);
        Assert.Empty(_alerts.Borders);

        FightStarts(1);
        Assert.Empty(_alerts.Borders); // not before the bar is looked at
        Looked(1.3, skill);
        Assert.Single(_alerts.Borders); // the screen glow it held, and nothing else again
        Assert.Single(_alerts.Banners);
        Assert.Equal(1, _alerts.Sounds);

        Ready(skill, 2);
        Assert.Equal(2, _alerts.Borders.Count);
    }

    [Fact]
    public void A_held_screen_glow_is_dropped_when_the_skill_is_used_before_the_fight()
    {
        var skill = ScreenGlowSkill("A");
        Settings.ScreenGlowOnlyInBossFights = true;

        Ready(skill);
        Publish(new SkillUsed(skill.Id, _clock.Now + TimeSpan.FromSeconds(1)));
        FightStarts(2);

        Assert.Empty(_alerts.Borders);
    }

    [Fact]
    public void The_skills_switch_covers_the_screen_glow_and_the_screen_glow_switch_leaves_burst_alone()
    {
        var skill = ScreenGlowSkill("A");
        Settings.SkillsOnlyInBossFights = true;
        Assert.True(Settings.ScreenGlowSwitch);
        Assert.False(Settings.ScreenGlowSwitchFree);
        Settings.ScreenGlowSwitch = false; // can't be unticked while Skills is on
        Assert.True(Settings.ScreenGlowSwitch);
        Assert.False(Settings.ScreenGlowOnlyInBossFights);

        Settings.SkillsOnlyInBossFights = false;
        Settings.ScreenGlowSwitch = true;
        Assert.True(Settings.ScreenGlowOnlyInBossFights);
        WatchBurst();
        Burst.BorderGlow = true;

        Ready(Burst);

        Assert.Equal(["Burst ready"], _alerts.BurstBanner.Banners);
        Assert.Single(_alerts.Borders); // the burst's own screen glow follows the Burst switch
        Assert.NotNull(skill);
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
        Settings.ScreenGlowOnlyInBossFights = true;

        Settings.SelectPreset(0);
        Assert.True(Settings.SkillsOnlyInBossFights);
        Assert.False(Settings.BurstOnlyInBossFights);
        Assert.False(Settings.ScreenGlowOnlyInBossFights);

        Settings.SelectPreset(1);
        Assert.False(Settings.SkillsOnlyInBossFights);
        Assert.True(Settings.BurstOnlyInBossFights);
        Assert.True(Settings.ScreenGlowOnlyInBossFights);
    }

    [Fact]
    public void The_switches_are_saved_and_loaded()
    {
        Settings.SkillsOnlyInBossFights = true;
        Settings.BurstOnlyInBossFights = true;
        Settings.ScreenGlowOnlyInBossFights = true;

        var loaded = new SkillNotifierSettings();
        loaded.CopyFrom(_section.Get<SkillNotifierSettings>());

        Assert.True(loaded.SkillsOnlyInBossFights);
        Assert.True(loaded.BurstOnlyInBossFights);
        Assert.True(loaded.ScreenGlowOnlyInBossFights);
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
