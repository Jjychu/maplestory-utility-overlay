using MapleOverlay.Core;
using MapleOverlay.Core.Alerts;
using MapleOverlay.Core.Calibration;
using MapleOverlay.Core.Events;
using MapleOverlay.Core.Settings;
using MapleOverlay.Features.SkillNotifier;
using MapleOverlay.TestSupport;

namespace MapleOverlay.Features.Tests.SkillNotifier;

/// <summary>
/// The quickslot bar not showing (login, character select, the cash shop, a cutscene): glows pause when it goes and come
/// back for the time they had left (not after 30 s), nothing alerts until it is back, and a skill that came ready meanwhile
/// (<see cref="SkillReady.Missed"/>) gets its cell glow only.
/// </summary>
public class QuickslotBarGoneTests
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

    public QuickslotBarGoneTests()
    {
        _bus = new EventBus(_dispatcher);
        _module.Initialize(new TestContext(_bus, _clock, _section, _images, _alerts));
        _module.Start();
    }

    private SkillNotifierSettings Settings => _module.Settings;

    [Fact]
    public void A_glow_pauses_when_the_bar_goes_and_shows_again_for_the_time_it_had_left()
    {
        var a = Add("A", CellR);
        a.GlowMilliseconds = 6000;
        Publish(new SkillReady(a.Id, At(0)));
        var sounds = _alerts.Sounds;

        Publish(new QuickslotBarHidden(At(2)));
        Assert.Equal([a.Id], _alerts.CancelledGlows);

        Publish(new QuickslotBarShown(At(12)));
        Assert.Equal([a.Id, a.Id], _alerts.GlowSkillIds);
        Assert.Equal(TimeSpan.FromSeconds(4), _alerts.GlowLengths[1]);
        Assert.Equal(CellR, _alerts.Glows[1].Target);
        Assert.Single(_alerts.Banners); // no banner or sound for the return
        Assert.Equal(sounds, _alerts.Sounds);
    }

    [Fact]
    public void A_glow_paused_longer_than_30_seconds_does_not_come_back()
    {
        var a = Add("A", CellR);
        a.GlowMilliseconds = 6000;
        Publish(new SkillReady(a.Id, At(0)));
        Publish(new QuickslotBarHidden(At(2)));

        Publish(new QuickslotBarShown(At(32.5)));

        Assert.Single(_alerts.Glows);
        Publish(new SkillUsed(a.Id, At(33)));
        Publish(new QuickslotBarHidden(At(40)));
        Publish(new QuickslotBarShown(At(41)));
        Assert.Single(_alerts.Glows);
    }

    [Fact]
    public void A_glow_that_ended_before_the_bar_went_stays_ended()
    {
        var a = Add("A", CellR);
        a.GlowMilliseconds = 2000;
        Publish(new SkillReady(a.Id, At(0)));

        Publish(new QuickslotBarHidden(At(3)));
        Publish(new QuickslotBarShown(At(5)));

        Assert.Single(_alerts.Glows);
        Assert.Empty(_alerts.CancelledGlows);
    }

    [Fact]
    public void A_skips_only_glow_pauses_and_comes_back_too()
    {
        var a = Add("A", CellR);
        a.GlowOnSkipOnly = true;
        a.GlowMilliseconds = 6000;
        Publish(new SkillReady(a.Id, At(0), Skipped: true));

        Publish(new QuickslotBarHidden(At(1)));
        Publish(new QuickslotBarShown(At(11)));

        Assert.Equal(2, _alerts.Glows.Count);
        Assert.Equal(TimeSpan.FromSeconds(5), _alerts.GlowLengths[1]);
    }

    [Fact]
    public void An_until_used_glow_keeps_the_rest_of_its_limit_and_a_use_after_the_return_ends_it()
    {
        var a = Add("A", CellR);
        a.GlowUntilUsed = true;
        a.GlowUntilUsedSeconds = 10;
        Publish(new SkillReady(a.Id, At(0)));
        Publish(new QuickslotBarHidden(At(3)));
        Publish(new QuickslotBarShown(At(20)));
        Assert.Equal(TimeSpan.FromSeconds(7), _alerts.GlowLengths[1]);

        Publish(new SkillUsed(a.Id, At(21)));

        Assert.Equal([a.Id, a.Id], _alerts.CancelledGlows);
    }

    [Fact]
    public void A_screen_glow_pauses_and_comes_back_for_the_time_it_had_left_with_its_look()
    {
        var a = Add("A", CellR);
        a.Glow = false;
        a.BorderGlow = true;
        a.BorderOnSkipOnly = false;
        a.BorderUntilUsed = true;
        a.BorderUntilUsedSeconds = 20;
        Publish(new SkillReady(a.Id, At(0)));

        Publish(new QuickslotBarHidden(At(5)));
        Assert.Equal(1, _alerts.CancelledBorders);
        Publish(new QuickslotBarShown(At(15)));

        Assert.Equal(2, _alerts.Borders.Count);
        Assert.Equal(TimeSpan.FromSeconds(15), _alerts.Borders[1].Length);
        Assert.True(_alerts.BorderLooks[1].Hold);
        Publish(new SkillUsed(a.Id, At(16)));
        Assert.Equal(2, _alerts.CancelledBorders);
    }

    [Fact]
    public void A_glow_stopped_while_the_bar_is_gone_does_not_come_back()
    {
        var a = Add("A", CellR);
        a.GlowUntilUsed = true;
        Publish(new SkillReady(a.Id, At(0)));
        Publish(new QuickslotBarHidden(At(1)));

        Publish(new DetectionPaused(At(2), Resumes: true));
        Publish(new QuickslotBarShown(At(5)));

        Assert.Single(_alerts.Glows);
    }

    [Fact]
    public void A_skill_that_came_ready_while_the_bar_was_gone_gets_its_cell_glow_only()
    {
        var a = Add("A", CellR);
        a.PlaySound = true;
        a.BorderGlow = true;
        a.BorderOnSkipOnly = false;
        a.GlowUntilUsed = true;
        a.GlowUntilUsedSeconds = 12;
        Publish(new QuickslotBarHidden(At(0)));
        Publish(new QuickslotBarShown(At(20)));

        Publish(new SkillReady(a.Id, At(20.5), Missed: true));

        Assert.Empty(_alerts.Banners);
        Assert.Equal(0, _alerts.Sounds);
        Assert.Empty(_alerts.Borders);
        Assert.Equal([a.Id], _alerts.GlowSkillIds);
        Assert.Equal(TimeSpan.FromSeconds(12), _alerts.GlowLengths[0]); // its full length
        Publish(new SkillUsed(a.Id, At(22)));
        Assert.Equal([a.Id], _alerts.CancelledGlows);
    }

    [Fact]
    public void A_skill_that_came_ready_meanwhile_gets_nothing_when_its_glow_is_off_or_skips_only()
    {
        var off = Add("A", CellR);
        off.Glow = false;
        var skips = Add("B", CellF);
        skips.GlowOnSkipOnly = true;
        Publish(new QuickslotBarHidden(At(0)));
        Publish(new QuickslotBarShown(At(10)));

        Publish(new SkillReady(off.Id, At(10.5), Missed: true));
        Publish(new SkillReady(skips.Id, At(10.5), Missed: true));

        Assert.Empty(_alerts.Glows);
        Assert.Empty(_alerts.Banners);
    }

    // Confirmed by the maintainer: the same 30 s cut-off as the paused glows.
    [Fact]
    public void A_skill_that_came_ready_while_the_bar_was_gone_longer_than_30_seconds_gets_nothing()
    {
        var a = Add("A", CellR);
        Publish(new QuickslotBarHidden(At(0)));
        Publish(new QuickslotBarShown(At(60)));

        Publish(new SkillReady(a.Id, At(60.5), Missed: true));

        Assert.Empty(_alerts.Glows);
        Assert.Empty(_alerts.Banners);
    }

    [Fact]
    public void Nothing_alerts_for_the_return_itself()
    {
        var a = Add("A", CellR);
        a.PlaySound = true;
        a.GlowMilliseconds = 1000;
        Publish(new SkillReady(a.Id, At(0)));
        Publish(new QuickslotBarHidden(At(5)));

        Publish(new QuickslotBarShown(At(10)));

        Assert.Single(_alerts.Banners);
        Assert.Equal(1, _alerts.Sounds);
        Assert.Single(_alerts.Glows);
    }

    [Fact]
    public void An_early_warning_glow_pauses_and_comes_back_and_the_ready_glow_goes_on_in_it()
    {
        var burst = Settings.BurstReady;
        _images.Set(burst.Id, FakeTemplateImages.Solid(10, 10, 1, 2, 3) with { Source = new ClientRect(100, 100, 10, 10) });
        burst.Enabled = true;
        burst.Slot = new QuickslotSlot(0, 6);
        burst.ShowBanner = false;
        burst.Glow = true;
        burst.GlowLeadSeconds = 5;
        burst.GlowWithEarly = ReadyWithEarly.Skip;
        burst.GlowUntilUsed = false;
        burst.GlowMilliseconds = 3000;
        Publish(new CooldownRead(burst.Id, TimeSpan.FromSeconds(5), At(0)));
        Assert.Equal(TimeSpan.FromSeconds(8), _alerts.GlowLengths[0]);

        Publish(new QuickslotBarHidden(At(1)));
        Publish(new QuickslotBarShown(At(11)));
        Assert.Equal(TimeSpan.FromSeconds(7), _alerts.GlowLengths[1]);

        Publish(new SkillReady(burst.Id, At(11.5), Missed: true));
        Assert.Equal([burst.Id], _alerts.KeptGlows); // left running
    }

    [Fact]
    public void The_test_button_glows_even_while_the_bar_is_gone()
    {
        var a = Add("A", CellR);
        Publish(new QuickslotBarHidden(At(0)));

        _module.Test(a);

        Assert.Single(_alerts.Glows);
    }

    [Fact]
    public void A_skill_that_came_ready_meanwhile_and_waits_for_a_fight_glows_when_it_starts()
    {
        var a = Add("A", CellR);
        Settings.SkillsOnlyInBossFights = true;
        Publish(new SkillReady(a.Id, At(60), Missed: true));
        Assert.Empty(_alerts.Banners);

        Publish(new BossFightStarted(At(61)));
        Looked(61.3, a);

        Assert.Empty(_alerts.Banners);
        Assert.Single(_alerts.Glows);
    }

    [Fact]
    public void With_skills_only_in_fights_a_return_alert_waits_for_the_fight_and_glows_once()
    {
        var a = Add("A", CellR);
        Settings.SkillsOnlyInBossFights = true;
        Publish(new SkillReady(a.Id, At(60), Missed: true));
        Assert.Empty(_alerts.Banners);

        Publish(new BossFightStarted(At(70)));
        Assert.Empty(_alerts.Banners);
        Looked(70.3, a);

        Assert.Empty(_alerts.Banners);
        Assert.Single(_alerts.Glows);
    }

    [Fact]
    public void A_fight_that_starts_while_the_bar_is_gone_glows_what_waited_once_the_bar_is_back()
    {
        var a = Add("A", CellR);
        Settings.SkillsOnlyInBossFights = true;
        Publish(new SkillReady(a.Id, At(0)));
        Publish(new QuickslotBarHidden(At(1)));

        Publish(new BossFightStarted(At(2)));
        Assert.Empty(_alerts.Banners);

        Publish(new QuickslotBarShown(At(10))); // ready before the bar went: not reported again
        Looked(10.3, a); // the look waits for the bar
        Assert.Single(_alerts.Glows);
        Publish(new QuickslotBarHidden(At(11)));
        Publish(new QuickslotBarShown(At(12)));
        Assert.Equal(2, _alerts.Glows.Count); // the same glow resumed, not a new start glow
        Assert.Empty(_alerts.Banners);
    }

    [Fact]
    public void A_held_skill_glows_once_when_the_bar_comes_back_in_a_fight()
    {
        var a = Add("A", CellR);
        a.PlaySound = true;
        Settings.SkillsOnlyInBossFights = true;
        Publish(new SkillReady(a.Id, At(0)));
        Publish(new QuickslotBarHidden(At(1)));
        Publish(new BossFightStarted(At(2)));

        Publish(new QuickslotBarShown(At(10)));
        Looked(10.3, a);

        Assert.Empty(_alerts.Banners);
        Assert.Equal(0, _alerts.Sounds);
        Assert.Single(_alerts.Glows);
    }

    [Fact]
    public void A_held_skill_used_while_the_bar_was_gone_alerts_nothing_when_a_fight_starts()
    {
        var a = Add("A", CellR);
        Settings.SkillsOnlyInBossFights = true;
        Publish(new SkillReady(a.Id, At(0)));
        Publish(new QuickslotBarHidden(At(1)));
        Publish(new QuickslotBarShown(At(10)));
        Publish(new SkillUsed(a.Id, At(10.1))); // still ready to the detector, seen cooling once the bar is back

        Publish(new BossFightStarted(At(20)));

        Assert.Empty(_alerts.Banners);
    }

    [Fact]
    public void A_held_skill_still_up_after_the_bar_came_back_outside_a_fight_glows_at_the_fight()
    {
        var a = Add("A", CellR);
        Settings.SkillsOnlyInBossFights = true;
        Publish(new SkillReady(a.Id, At(0)));
        Publish(new QuickslotBarHidden(At(1)));
        Publish(new QuickslotBarShown(At(10)));
        Assert.Empty(_alerts.Banners);

        Publish(new BossFightStarted(At(20)));
        Looked(20.3, a);

        Assert.Empty(_alerts.Banners);
        Assert.Single(_alerts.Glows);
    }

    [Fact]
    public void A_fight_that_ended_while_the_bar_was_gone_alerts_nothing_when_it_is_back()
    {
        var a = Add("A", CellR);
        Settings.SkillsOnlyInBossFights = true;
        Publish(new SkillReady(a.Id, At(0)));
        Publish(new QuickslotBarHidden(At(1)));
        Publish(new BossFightStarted(At(2)));
        Publish(new BossFightEnded(At(30)));

        Publish(new QuickslotBarShown(At(40)));

        Assert.Empty(_alerts.Banners);
    }

    private TimeSpan At(double seconds) => _clock.Now + TimeSpan.FromSeconds(seconds);

    /// <summary>The quickslot detector's look at the bar as the fight started: these skills are up.</summary>
    private void Looked(double at, params WatchedSkill[] up) => Publish(new SkillsUpAtFightStart(At(at), [.. up.Select(s => s.Id)], []));

    private WatchedSkill Add(string name, ClientRect cell)
    {
        var skill = Settings.AddSkill(name)!;
        skill.ShowBanner = true;
        skill.Glow = true;
        skill.GlowOnSkipOnly = false;
        _images.Set(skill.Id, FakeTemplateImages.Solid(cell.Width, cell.Height, 10, 20, 30) with { Source = cell });
        return skill;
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
