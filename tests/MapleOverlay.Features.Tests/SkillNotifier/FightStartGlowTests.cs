using MapleOverlay.Core;
using MapleOverlay.Core.Alerts;
using MapleOverlay.Core.Events;
using MapleOverlay.Core.Settings;
using MapleOverlay.Features.SkillNotifier;
using MapleOverlay.TestSupport;

namespace MapleOverlay.Features.Tests.SkillNotifier;

/// <summary>
/// When a boss fight starts, every watched skill the quickslot detector finds up on the bar (<see cref="SkillsUpAtFightStart"/>),
/// and Burst / Mini burst if ready and not used since, glow around their quickslot cells again: only the cell glow, once
/// per fight; with "Only in boss fights" on for skills, a skill found up alerts in full instead.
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
    public void A_skill_found_up_when_the_fight_starts_glows_whatever_was_seen_of_it_before()
    {
        var a = Add("A", CellA);
        a.GlowUntilUsed = true;
        Publish(new SkillReady(a.Id, At(0)));
        Publish(new SkillUsed(a.Id, At(5))); // a screen fade taken for a use, say

        Publish(new BossFightStarted(At(30)));
        Assert.Single(_alerts.Glows); // its own ready glow only: the look at the bar decides
        Looked(30.3, a);

        Assert.Equal(2, _alerts.Glows.Count);
        Assert.Equal(CellA, _alerts.Glows[^1].Target);
        Assert.Equal([a.Id], _alerts.KeptGlows); // left running if its glow still shows
        Assert.Equal(TimeSpan.FromSeconds(a.GlowUntilUsedSeconds), _alerts.GlowLengths[^1]); // its own "Until used" limit
    }

    [Fact]
    public void A_skill_never_seen_ready_and_found_up_glows()
    {
        var a = Add("A", CellA);

        Publish(new BossFightStarted(At(30)));
        Looked(30.3, a);

        Assert.Equal([a.Id], _alerts.KeptGlows);
    }

    [Fact]
    public void The_cell_glow_and_screen_glow_go_off_no_banner_or_sound()
    {
        var a = Add("A", CellA);
        a.PlaySound = true;
        a.BorderGlow = true;
        a.BorderOnSkipOnly = false;
        Publish(new SkillReady(a.Id, At(0)));

        Publish(new BossFightStarted(At(30)));
        Looked(30.3, a);

        Assert.Single(_alerts.Banners);
        Assert.Equal(1, _alerts.Sounds);
        Assert.Equal(2, _alerts.Borders.Count);
        Assert.Equal(2, _alerts.Glows.Count);
    }

    [Fact]
    public void A_skill_found_not_up_does_not_glow_even_if_thought_ready()
    {
        var a = Add("A", CellA);
        Publish(new SkillReady(a.Id, At(0)));

        Publish(new BossFightStarted(At(30)));
        Publish(new SkillsUpAtFightStart(At(30.3), [], [a.Id]));

        Assert.Empty(_alerts.KeptGlows);
    }

    [Fact]
    public void A_skill_whose_glow_is_off_or_skips_only_does_not_glow()
    {
        var off = Add("Off", CellA);
        off.Glow = false;
        var skips = Add("Skips", CellB);
        skips.GlowOnSkipOnly = true;

        Publish(new BossFightStarted(At(30)));
        Looked(30.3, off, skips);

        Assert.Empty(_alerts.Glows);
    }

    [Fact]
    public void A_skill_whose_flash_came_since_the_fight_started_is_not_alerted_again()
    {
        var a = Add("A", CellA);
        Publish(new BossFightStarted(At(0)));
        Publish(new SkillReady(a.Id, At(0.1)));
        Looked(0.5, a);

        Assert.Single(_alerts.Glows); // its own ready glow, and nothing on top
        Assert.Empty(_alerts.KeptGlows);
    }

    [Fact]
    public void A_look_after_the_fight_ended_does_nothing()
    {
        var a = Add("A", CellA);
        Publish(new BossFightStarted(At(0)));
        Publish(new BossFightEnded(At(20)));
        Looked(21, a);

        Assert.Empty(_alerts.Glows);
    }

    [Fact]
    public void With_skills_only_in_fights_a_skill_found_up_glows_with_no_banner()
    {
        var a = Add("A", CellA);
        Settings.SkillsOnlyInBossFights = true;
        Publish(new SkillReady(a.Id, At(0)));
        Assert.Empty(_alerts.Glows);

        Publish(new BossFightStarted(At(30)));
        Assert.Empty(_alerts.Banners);
        Looked(30.3, a);

        Assert.Empty(_alerts.Banners);
        Assert.Equal([a.Id], _alerts.KeptGlows);
    }

    [Fact]
    public void With_only_the_screen_glow_waiting_a_skill_found_up_gets_it_and_its_cell_glow()
    {
        var a = Add("A", CellA);
        a.BorderGlow = true;
        a.BorderOnSkipOnly = false;
        Settings.ScreenGlowOnlyInBossFights = true;
        Publish(new SkillReady(a.Id, At(0)));
        Assert.Empty(_alerts.Borders);

        Publish(new BossFightStarted(At(30)));
        Looked(30.3, a);

        Assert.Single(_alerts.Borders);
        Assert.Equal([a.Id], _alerts.KeptGlows);
    }

    [Fact]
    public void A_burst_ready_before_the_fight_glows_once_per_fight()
    {
        var burst = WatchCheck(Settings.BurstReady, CellBurst);
        Publish(new SkillReady(burst.Id, At(0)));

        Publish(new BossFightStarted(At(30)));
        Publish(new BossFightStarted(At(31)));
        Assert.Equal([burst.Id], _alerts.KeptGlows);

        Publish(new BossFightEnded(At(60)));
        Publish(new BossFightStarted(At(90)));
        Assert.Equal(2, _alerts.KeptGlows.Count);
    }

    [Fact]
    public void A_burst_used_since_it_came_ready_does_not_glow()
    {
        var burst = WatchCheck(Settings.BurstReady, CellBurst);
        Publish(new SkillReady(burst.Id, At(0)));
        Publish(new SkillUsed(burst.Id, At(5)));

        Publish(new BossFightStarted(At(30)));

        Assert.Empty(_alerts.KeptGlows);
    }

    [Fact]
    public void A_fight_that_starts_while_the_bar_is_gone_glows_the_burst_once_the_bar_is_back_and_only_once()
    {
        var burst = WatchCheck(Settings.BurstReady, CellBurst);
        burst.GlowMilliseconds = 1000;
        Publish(new SkillReady(burst.Id, At(0))); // its glow is over before the bar goes
        Publish(new QuickslotBarHidden(At(1)));
        Publish(new BossFightStarted(At(2)));
        Assert.Single(_alerts.Glows);

        Publish(new QuickslotBarShown(At(10)));

        Assert.Equal(2, _alerts.Glows.Count);
        Assert.Equal([burst.Id], _alerts.KeptGlows);
        Publish(new QuickslotBarHidden(At(20)));
        Publish(new QuickslotBarShown(At(30)));
        Assert.Equal(2, _alerts.Glows.Count);
    }

    [Fact]
    public void A_ready_burst_is_forgotten_when_detection_pauses()
    {
        var burst = WatchCheck(Settings.BurstReady, CellBurst);
        Publish(new SkillReady(burst.Id, At(0)));
        Publish(new DetectionPaused(At(1)));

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
    public void Burst_found_up_when_watching_started_glows_and_keeps_the_mini_burst_quiet()
    {
        var burst = WatchCheck(Settings.BurstReady, CellBurst);
        var mini = WatchCheck(Settings.MiniBurstReady, CellMini);
        Publish(new SkillSeenReady(burst.Id, At(0)));
        Publish(new SkillSeenReady(mini.Id, At(0)));
        Assert.Empty(_alerts.BurstBanner.Banners);

        Publish(new BossFightStarted(At(30)));

        Assert.Equal([burst.Id], _alerts.KeptGlows);
    }

    [Fact]
    public void A_burst_up_since_watching_started_shows_its_glow_and_screen_glow_at_the_start()
    {
        var burst = WatchCheck(Settings.BurstReady, CellBurst);
        burst.ShowBanner = true;
        burst.BorderGlow = true;
        burst.BorderOnSkipOnly = false;
        Publish(new SkillSeenReady(burst.Id, At(0)));

        Publish(new BossFightStarted(At(30)));

        Assert.Empty(_alerts.BurstBanner.Banners);
        Assert.Single(_alerts.Borders);
        Assert.Equal([burst.Id], _alerts.KeptGlows);
    }

    [Fact]
    public void With_burst_only_in_fights_a_burst_that_came_ready_before_shows_its_glows_at_the_start()
    {
        var burst = WatchCheck(Settings.BurstReady, CellBurst);
        burst.ShowBanner = true;
        burst.BorderGlow = true;
        burst.BorderOnSkipOnly = false;
        Settings.BurstOnlyInBossFights = true;
        Publish(new SkillReady(burst.Id, At(0)));
        Assert.Empty(_alerts.Borders);

        Publish(new BossFightStarted(At(30)));

        Assert.Empty(_alerts.BurstBanner.Banners);
        Assert.Single(_alerts.Borders);
        Assert.Equal([burst.Id], _alerts.KeptGlows);
    }

    [Fact]
    public void When_the_fight_ends_glows_set_to_boss_fights_only_stop_at_once_and_others_run_on()
    {
        var a = Add("A", CellA);
        a.GlowUntilUsed = true;
        var burst = WatchCheck(Settings.BurstReady, CellBurst);
        burst.GlowUntilUsed = true;
        Settings.SkillsOnlyInBossFights = true;
        Publish(new BossFightStarted(At(0)));
        Publish(new SkillReady(a.Id, At(1)));
        Publish(new SkillReady(burst.Id, At(2)));
        Assert.Equal(2, _alerts.Glows.Count);

        Publish(new BossFightEnded(At(30)));

        Assert.Equal([a.Id], _alerts.CancelledGlows); // the burst's box is off: its glow runs on
    }

    [Fact]
    public void When_the_fight_ends_a_burst_screen_glow_with_its_box_on_stops()
    {
        var burst = WatchCheck(Settings.BurstReady, CellBurst);
        burst.GlowUntilUsed = true;
        burst.BorderGlow = true;
        burst.BorderOnSkipOnly = false;
        burst.BorderUntilUsed = true;
        Settings.BurstOnlyInBossFights = true;
        Publish(new BossFightStarted(At(0)));
        Publish(new SkillReady(burst.Id, At(1)));
        Assert.Single(_alerts.Borders);

        Publish(new BossFightEnded(At(30)));

        Assert.Equal([burst.Id], _alerts.CancelledGlows);
        Assert.Equal(1, _alerts.CancelledBorders);
    }

    [Fact]
    public void When_the_fight_ends_with_no_box_on_nothing_stops()
    {
        var a = Add("A", CellA);
        a.GlowUntilUsed = true;
        Publish(new BossFightStarted(At(0)));
        Publish(new SkillReady(a.Id, At(1)));

        Publish(new BossFightEnded(At(30)));

        Assert.Empty(_alerts.CancelledGlows);
        Assert.Equal(0, _alerts.CancelledBorders);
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

    /// <summary>The quickslot detector's look at the bar as the fight started: these skills are up.</summary>
    private void Looked(double at, params WatchedSkill[] up) => Publish(new SkillsUpAtFightStart(At(at), [.. up.Select(s => s.Id)], []));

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
