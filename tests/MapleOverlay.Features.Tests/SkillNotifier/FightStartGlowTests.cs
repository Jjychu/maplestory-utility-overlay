using MapleOverlay.Core;
using MapleOverlay.Core.Alerts;
using MapleOverlay.Core.Events;
using MapleOverlay.Core.Settings;
using MapleOverlay.Features.SkillNotifier;
using MapleOverlay.TestSupport;

namespace MapleOverlay.Features.Tests.SkillNotifier;

/// <summary>
/// When a boss fight starts, every watched skill (and Burst / Mini burst) that is ready and hasn't been used since glows
/// around its quickslot cell again: only the cell glow, once per fight, whatever the boss-only boxes are set to.
/// </summary>
public class FightStartGlowTests
{
    private static readonly ClientRect CellA = new(814, 640, 32, 32);
    private static readonly ClientRect CellB = new(850, 640, 32, 32);
    private static readonly ClientRect CellBurst = new(886, 640, 32, 32);
    private static readonly ClientRect CellMini = new(922, 640, 32, 32);

    private readonly FakeClock _clock = new(TimeSpan.FromSeconds(100));
    private readonly ManualUiDispatcher _dispatcher = new();
    private readonly EventBus _bus;
    private readonly FakeAlertServices _alerts = new();
    private readonly InMemorySettingsSection _section = new(SkillNotifierModule.ModuleId);
    private readonly FakeTemplateImages _images = new();
    private readonly SkillNotifierModule _module = new();

    public FightStartGlowTests()
    {
        _bus = new EventBus(_dispatcher);
        _module.Initialize(new TestContext(_bus, _clock, _section, _images, _alerts));
        _module.Start();
    }

    private SkillNotifierSettings Settings => _module.Settings;

    [Fact]
    public void A_skill_ready_before_the_fight_and_not_used_glows_once_when_it_starts()
    {
        var a = Add("A", CellA);
        a.GlowUntilUsed = true;
        Publish(new SkillReady(a.Id, At(0)));
        var before = _alerts.Glows.Count;

        Publish(new BossFightStarted(At(30)));

        Assert.Equal(before + 1, _alerts.Glows.Count);
        Assert.Equal(CellA, _alerts.Glows[^1].Target);
        Assert.Equal([a.Id], _alerts.KeptGlows); // left running if its glow still shows
        Assert.Equal(TimeSpan.FromSeconds(a.GlowUntilUsedSeconds), _alerts.GlowLengths[^1]); // its own "Until used" limit
    }

    [Fact]
    public void Only_the_cell_glow_goes_off_no_banner_sound_or_screen_glow()
    {
        var a = Add("A", CellA);
        a.PlaySound = true;
        a.BorderGlow = true;
        a.BorderOnSkipOnly = false;
        Publish(new SkillReady(a.Id, At(0)));

        Publish(new BossFightStarted(At(30)));

        Assert.Single(_alerts.Banners);
        Assert.Equal(1, _alerts.Sounds);
        Assert.Single(_alerts.Borders);
        Assert.Equal(2, _alerts.Glows.Count);
    }

    [Fact]
    public void A_skill_used_since_it_came_ready_does_not_glow()
    {
        var a = Add("A", CellA);
        Publish(new SkillReady(a.Id, At(0)));
        Publish(new SkillUsed(a.Id, At(5)));

        Publish(new BossFightStarted(At(30)));

        Assert.Empty(_alerts.KeptGlows);
    }

    [Fact]
    public void A_skill_whose_glow_is_off_or_skips_only_does_not_glow()
    {
        var off = Add("Off", CellA);
        off.Glow = false;
        var skips = Add("Skips", CellB);
        skips.GlowOnSkipOnly = true;
        Publish(new SkillReady(off.Id, At(0)));
        Publish(new SkillReady(skips.Id, At(0)));

        Publish(new BossFightStarted(At(30)));

        Assert.Empty(_alerts.Glows);
    }

    [Fact]
    public void A_skill_never_seen_ready_does_not_glow()
    {
        Add("A", CellA);

        Publish(new BossFightStarted(At(30)));

        Assert.Empty(_alerts.Glows);
    }

    [Fact]
    public void A_second_start_in_the_same_fight_does_not_glow_again_and_a_new_fight_does()
    {
        var a = Add("A", CellA);
        Publish(new SkillReady(a.Id, At(0)));

        Publish(new BossFightStarted(At(30)));
        Publish(new BossFightStarted(At(31)));
        Assert.Single(_alerts.KeptGlows);

        Publish(new BossFightEnded(At(60)));
        Publish(new BossFightStarted(At(90)));
        Assert.Equal(2, _alerts.KeptGlows.Count);
    }

    [Fact]
    public void A_skill_ready_again_mid_fight_is_glowing_already_so_the_start_glow_keeps_it()
    {
        var a = Add("A", CellA);
        Publish(new BossFightStarted(At(0)));
        Publish(new SkillReady(a.Id, At(10)));

        Assert.Single(_alerts.Glows); // its own ready glow, and nothing on top
        Assert.Empty(_alerts.KeptGlows);
    }

    [Fact]
    public void With_skills_only_in_fights_the_replay_glows_once_and_the_start_glow_adds_nothing()
    {
        var a = Add("A", CellA);
        Settings.SkillsOnlyInBossFights = true;
        Publish(new SkillReady(a.Id, At(0)));
        Assert.Empty(_alerts.Glows);

        Publish(new BossFightStarted(At(30)));

        Assert.Single(_alerts.Banners);
        Assert.Single(_alerts.Glows);
        Assert.Empty(_alerts.KeptGlows);
    }

    [Fact]
    public void With_only_the_screen_glow_held_the_cell_glow_still_comes_at_the_start()
    {
        var a = Add("A", CellA);
        a.BorderGlow = true;
        a.BorderOnSkipOnly = false;
        Settings.ScreenGlowOnlyInBossFights = true;
        Publish(new SkillReady(a.Id, At(0)));

        Publish(new BossFightStarted(At(30)));

        Assert.Single(_alerts.Borders); // the held screen glow
        Assert.Equal([a.Id], _alerts.KeptGlows); // and the cell glow again
    }

    [Fact]
    public void A_fight_that_starts_while_the_bar_is_gone_glows_once_the_bar_is_back_and_only_once()
    {
        var a = Add("A", CellA);
        a.GlowMilliseconds = 1000;
        Publish(new SkillReady(a.Id, At(0))); // its glow is over before the bar goes
        Publish(new QuickslotBarHidden(At(1)));
        Publish(new BossFightStarted(At(2)));
        Assert.Single(_alerts.Glows);

        Publish(new QuickslotBarShown(At(10)));

        Assert.Equal(2, _alerts.Glows.Count);
        Assert.Equal([a.Id], _alerts.KeptGlows);
        Publish(new QuickslotBarHidden(At(20)));
        Publish(new QuickslotBarShown(At(30)));
        Assert.Equal(2, _alerts.Glows.Count);
    }

    [Fact]
    public void A_skill_up_when_the_bar_came_back_counts_as_ready()
    {
        var a = Add("A", CellA);
        Publish(new QuickslotBarHidden(At(0)));
        Publish(new QuickslotBarShown(At(10)));
        Publish(new SkillReady(a.Id, At(10.5), Missed: true));

        Publish(new BossFightStarted(At(30)));

        Assert.Equal([a.Id], _alerts.KeptGlows);
    }

    [Fact]
    public void A_skill_ready_before_the_bar_went_still_counts_as_ready_after_it()
    {
        var a = Add("A", CellA);
        Publish(new SkillReady(a.Id, At(0)));
        Publish(new QuickslotBarHidden(At(1)));
        Publish(new QuickslotBarShown(At(10))); // not reported again: it was ready all along

        Publish(new BossFightStarted(At(30)));

        Assert.Equal([a.Id], _alerts.KeptGlows);
    }

    [Fact]
    public void A_skill_used_after_the_bar_came_back_is_forgotten()
    {
        var a = Add("A", CellA);
        Publish(new SkillReady(a.Id, At(0)));
        Publish(new QuickslotBarHidden(At(1)));
        Publish(new QuickslotBarShown(At(10)));
        Publish(new SkillUsed(a.Id, At(11)));

        Publish(new BossFightStarted(At(30)));

        Assert.Empty(_alerts.KeptGlows);
    }

    [Fact]
    public void Ready_skills_are_forgotten_when_detection_pauses()
    {
        var a = Add("A", CellA);
        Publish(new SkillReady(a.Id, At(0)));
        Publish(new DetectionPaused(At(1)));

        Publish(new BossFightStarted(At(30)));

        Assert.Empty(_alerts.KeptGlows);
    }

    [Fact]
    public void Ready_skills_are_forgotten_on_a_preset_switch()
    {
        var a = Add("A", CellA);
        Publish(new SkillReady(a.Id, At(0)));
        Assert.True(Settings.AddPreset());

        Publish(new BossFightStarted(At(30)));

        Assert.Empty(_alerts.KeptGlows);
    }

    [Fact]
    public void Burst_ready_before_the_fight_glows_and_mini_burst_does_not_while_the_burst_is_ready()
    {
        var burst = WatchCheck(Settings.BurstReady, CellBurst);
        var mini = WatchCheck(Settings.MiniBurstReady, CellMini);
        Publish(new SkillReady(mini.Id, At(0)));
        Publish(new SkillReady(burst.Id, At(1)));

        Publish(new BossFightStarted(At(30)));

        Assert.Equal([burst.Id], _alerts.KeptGlows);
    }

    [Fact]
    public void Mini_burst_glows_alone_when_the_burst_is_cooling_and_not_once_used()
    {
        var mini = WatchCheck(Settings.MiniBurstReady, CellMini);
        mini.GlowOnSkipOnly = true; // a ready check glows every time it is ready, as it has no cooldown to skip
        Publish(new SkillReady(mini.Id, At(0)));

        Publish(new BossFightStarted(At(30)));
        Assert.Equal([mini.Id], _alerts.KeptGlows);

        Publish(new BossFightEnded(At(60)));
        Publish(new SkillUsed(mini.Id, At(61)));
        Publish(new BossFightStarted(At(90)));
        Assert.Single(_alerts.KeptGlows);
    }

    [Fact]
    public void The_test_button_is_unaffected()
    {
        var a = Add("A", CellA);

        _module.Test(a);
        Publish(new BossFightStarted(At(30)));

        Assert.Single(_alerts.Glows);
        Assert.Empty(_alerts.KeptGlows);
    }

    [Fact]
    public void A_skill_found_up_when_watching_started_alerts_nothing_then_and_glows_when_a_fight_starts()
    {
        var a = Add("A", CellA);
        a.PlaySound = true;
        Publish(new SkillSeenReady(a.Id, At(0)));
        Assert.Empty(_alerts.Banners);
        Assert.Equal(0, _alerts.Sounds);
        Assert.Empty(_alerts.Glows);

        Publish(new BossFightStarted(At(30)));

        Assert.Equal([a.Id], _alerts.KeptGlows);
        Assert.Empty(_alerts.Banners);
    }

    [Fact]
    public void A_skill_found_up_and_then_used_does_not_glow()
    {
        var a = Add("A", CellA);
        Publish(new SkillSeenReady(a.Id, At(0)));
        Publish(new SkillUsed(a.Id, At(5)));

        Publish(new BossFightStarted(At(30)));

        Assert.Empty(_alerts.KeptGlows);
    }

    [Fact]
    public void Burst_found_up_glows_and_keeps_the_mini_burst_quiet()
    {
        var burst = WatchCheck(Settings.BurstReady, CellBurst);
        var mini = WatchCheck(Settings.MiniBurstReady, CellMini);
        Publish(new SkillSeenReady(burst.Id, At(0)));
        Publish(new SkillSeenReady(mini.Id, At(0)));
        Assert.Empty(_alerts.BurstBanner.Banners);

        Publish(new BossFightStarted(At(30)));

        Assert.Equal([burst.Id], _alerts.KeptGlows);
    }

    private TimeSpan At(double seconds) => _clock.Now + TimeSpan.FromSeconds(seconds);

    private WatchedSkill Add(string name, ClientRect cell)
    {
        var skill = Settings.AddSkill(name)!;
        skill.ShowBanner = true;
        skill.Glow = true;
        skill.GlowOnSkipOnly = false;
        _images.Set(skill.Id, FakeTemplateImages.Solid(cell.Width, cell.Height, 10, 20, 30) with { Source = cell });
        return skill;
    }

    private WatchedSkill WatchCheck(WatchedSkill check, ClientRect cell)
    {
        check.Enabled = true;
        check.Glow = true;
        _images.Set(check.Id, FakeTemplateImages.Solid(cell.Width, cell.Height, 10, 20, 30) with { Source = cell });
        return check;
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
