using MapleOverlay.Core;
using MapleOverlay.Core.Alerts;
using MapleOverlay.Core.Events;
using MapleOverlay.Core.Settings;
using MapleOverlay.Features.SkillNotifier;
using MapleOverlay.TestSupport;

namespace MapleOverlay.Features.Tests.SkillNotifier;

/// <summary>
/// The quickslot bar not showing (login, character select, the cash shop, a cutscene): glows stop when it goes, nothing
/// alerts until it is back, and a skill that came ready meanwhile (<see cref="SkillReady.Missed"/>) alerts once.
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
    public void Glows_and_the_screen_glow_stop_when_the_bar_goes_and_banners_are_left_to_finish()
    {
        var a = Add("A", CellR);
        a.GlowUntilUsed = true;
        a.BorderGlow = true;
        a.BorderOnSkipOnly = false;
        var b = Add("B", CellF);
        Publish(new SkillReady(a.Id, At(0)));
        Publish(new SkillReady(b.Id, At(0)));

        Publish(new QuickslotBarHidden(At(1)));

        Assert.Equal(new[] { a.Id, b.Id }, _alerts.CancelledGlows.Order());
        Assert.Equal(1, _alerts.CancelledBorders);
        Assert.Equal(2, _alerts.Banners.Count);
    }

    [Fact]
    public void A_skill_that_came_ready_while_the_bar_was_gone_alerts_once_with_its_alerts()
    {
        var a = Add("A", CellR);
        a.PlaySound = true;
        a.BorderGlow = true;
        a.BorderOnSkipOnly = false;
        Publish(new QuickslotBarHidden(At(0)));
        Publish(new QuickslotBarShown(At(60)));

        Publish(new SkillReady(a.Id, At(60.5), Missed: true));

        Assert.Single(_alerts.Banners);
        Assert.Equal(1, _alerts.Sounds);
        Assert.Equal([a.Id], _alerts.GlowSkillIds);
        Assert.Single(_alerts.Borders);
    }

    [Fact]
    public void Skips_only_glows_stay_off_on_return_as_a_skip_cant_be_told()
    {
        var a = Add("A", CellR);
        a.GlowOnSkipOnly = true;
        a.BorderGlow = true;
        a.BorderOnSkipOnly = true;
        Publish(new QuickslotBarHidden(At(0)));
        Publish(new QuickslotBarShown(At(60)));

        Publish(new SkillReady(a.Id, At(60.5), Missed: true));

        Assert.Single(_alerts.Banners);
        Assert.Empty(_alerts.Glows);
        Assert.Empty(_alerts.Borders);
    }

    [Fact]
    public void A_return_alert_is_not_repeated_when_a_fight_then_starts()
    {
        var a = Add("A", CellR);
        Publish(new SkillReady(a.Id, At(60), Missed: true));

        Publish(new BossFightStarted(At(61)));

        Assert.Single(_alerts.Banners);
    }

    [Fact]
    public void With_skills_only_in_fights_a_return_alert_waits_for_the_fight_and_comes_once()
    {
        var a = Add("A", CellR);
        Settings.SkillsOnlyInBossFights = true;
        Publish(new SkillReady(a.Id, At(60), Missed: true));
        Assert.Empty(_alerts.Banners);

        Publish(new BossFightStarted(At(70)));
        Publish(new BossFightEnded(At(100)));
        Publish(new BossFightStarted(At(110)));

        Assert.Single(_alerts.Banners);
    }

    [Fact]
    public void A_fight_that_starts_while_the_bar_is_gone_alerts_what_waited_once_the_bar_is_back()
    {
        var a = Add("A", CellR);
        Settings.SkillsOnlyInBossFights = true;
        Publish(new SkillReady(a.Id, At(0)));
        Publish(new QuickslotBarHidden(At(1)));

        Publish(new BossFightStarted(At(2)));
        Assert.Empty(_alerts.Banners);

        Publish(new QuickslotBarShown(At(10)));
        Publish(new SkillReady(a.Id, At(10.5), Missed: true)); // still up: reported again on return
        Assert.Single(_alerts.Banners);
        Publish(new QuickslotBarHidden(At(11)));
        Publish(new QuickslotBarShown(At(12)));
        Assert.Single(_alerts.Banners);
    }

    [Fact]
    public void A_held_skill_alerts_once_when_the_bar_comes_back_in_a_fight_not_again_from_its_return_report()
    {
        var a = Add("A", CellR);
        a.PlaySound = true;
        Settings.SkillsOnlyInBossFights = true;
        Publish(new SkillReady(a.Id, At(0)));
        Publish(new QuickslotBarHidden(At(1)));
        Publish(new BossFightStarted(At(2)));

        Publish(new QuickslotBarShown(At(10)));
        Publish(new SkillReady(a.Id, At(10.5), Missed: true));

        Assert.Single(_alerts.Banners);
        Assert.Equal(1, _alerts.Sounds);
        Assert.Single(_alerts.Glows);
    }

    [Fact]
    public void A_held_skill_used_while_the_bar_was_gone_alerts_nothing_when_a_fight_starts()
    {
        var a = Add("A", CellR);
        Settings.SkillsOnlyInBossFights = true;
        Publish(new SkillReady(a.Id, At(0)));
        Publish(new QuickslotBarHidden(At(1)));
        Publish(new QuickslotBarShown(At(10))); // cooling when the bar came back: no return report

        Publish(new BossFightStarted(At(20)));

        Assert.Empty(_alerts.Banners);
    }

    [Fact]
    public void A_held_skill_still_up_after_the_bar_came_back_outside_a_fight_alerts_once_at_the_fight()
    {
        var a = Add("A", CellR);
        Settings.SkillsOnlyInBossFights = true;
        Publish(new SkillReady(a.Id, At(0)));
        Publish(new QuickslotBarHidden(At(1)));
        Publish(new QuickslotBarShown(At(10)));
        Publish(new SkillReady(a.Id, At(10.5), Missed: true));
        Assert.Empty(_alerts.Banners);

        Publish(new BossFightStarted(At(20)));

        Assert.Single(_alerts.Banners);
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
