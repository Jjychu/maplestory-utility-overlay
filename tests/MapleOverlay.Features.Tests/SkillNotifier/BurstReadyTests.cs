using MapleOverlay.Core;
using MapleOverlay.Core.Alerts;
using MapleOverlay.Core.Calibration;
using MapleOverlay.Core.Settings;
using MapleOverlay.Core.Events;
using MapleOverlay.Features.SkillNotifier;
using MapleOverlay.TestSupport;

namespace MapleOverlay.Features.Tests.SkillNotifier;

/// <summary>The fixed "Burst" and "Mini burst" ready alerts: no white flash, one banner of their own.</summary>
public class BurstReadyTests
{
    private readonly FakeClock _clock = new(TimeSpan.FromSeconds(100));
    private readonly ManualUiDispatcher _dispatcher = new();
    private readonly EventBus _bus;
    private readonly FakeAlertServices _alerts = new();
    private readonly InMemorySettingsSection _section = new(SkillNotifierModule.ModuleId);
    private readonly SkillNotifierModule _module = new();

    public BurstReadyTests()
    {
        _bus = new EventBus(_dispatcher);
        _module.Initialize(new TestContext(_bus, _clock, _section, new FakeTemplateImages(), _alerts));
        _module.Start();
    }

    private WatchedSkill Burst => _module.Settings.BurstReady;

    private WatchedSkill Mini => _module.Settings.MiniBurstReady;

    private void Publish(IOverlayEvent evt)
    {
        _bus.Publish(evt);
        _dispatcher.RunPending();
    }

    private void Ready(WatchedSkill skill, double seconds = 0) =>
        Publish(new SkillReady(skill.Id, _clock.Now + TimeSpan.FromSeconds(seconds)));

    [Fact]
    public void Both_entries_exist_and_are_off_by_default()
    {
        Assert.False(Burst.Enabled);
        Assert.False(Mini.Enabled);
        Assert.Equal(["Burst", "Mini burst"], _module.Settings.ReadyChecks.Select(s => s.Name));
        Assert.Empty(_module.QuickslotWatches);

        Ready(Burst);

        Assert.Empty(_alerts.BurstBanner.Banners);
        Assert.Empty(_alerts.Banners);
    }

    [Fact]
    public void They_are_not_ordinary_skills()
    {
        Assert.Empty(_module.Settings.Skills);
        Assert.Same(Burst, _module.Settings.Find(SkillNotifierSettings.BurstReadyId));
        Assert.True(Burst.IsReadyCheck);
    }

    [Fact]
    public void An_enabled_entry_with_a_slot_is_watched_without_the_white_flash()
    {
        Burst.Enabled = true;
        Burst.Slot = new QuickslotSlot(0, 5);
        Mini.Enabled = true; // no slot yet

        var watches = _module.QuickslotWatches;

        var watch = Assert.Single(watches);
        Assert.Equal((SkillNotifierSettings.BurstReadyId, true), (watch.SkillId, watch.NoFlash));
    }

    [Fact]
    public void Ready_shows_the_shared_burst_banner_with_its_own_sound_and_screen_glow()
    {
        Burst.Enabled = true;
        Burst.PlaySound = true;
        Burst.SoundPath = "burst.wav";
        Burst.BorderGlow = true; // "skips only" by default for skills; a ready alert has no skip

        Ready(Burst);

        Assert.Equal(["Burst ready"], _alerts.BurstBanner.Banners);
        Assert.Equal([SkillNotifierSettings.BurstReadyId], _alerts.BurstBanner.Keys);
        Assert.Empty(_alerts.Banners);
        Assert.Equal("burst.wav", Assert.Single(_alerts.PlayedSounds).File);
        Assert.Single(_alerts.Borders);
    }

    [Fact]
    public void The_banner_can_be_switched_off_per_entry()
    {
        Burst.Enabled = true;
        Burst.ShowBanner = false;

        Ready(Burst);

        Assert.Empty(_alerts.BurstBanner.Banners);
    }

    [Fact]
    public void Mini_alone_alerts()
    {
        Mini.Enabled = true;

        Ready(Mini);

        Assert.Equal(["Mini burst ready"], _alerts.BurstBanner.Banners);
    }

    [Fact]
    public void Mini_is_silent_when_the_burst_is_ready_with_it_and_only_the_burst_alerts()
    {
        Burst.Enabled = Mini.Enabled = true;

        Ready(Burst);
        Ready(Mini);

        Assert.Equal(["Burst ready"], _alerts.BurstBanner.Banners);
    }

    [Fact]
    public void Mini_is_silent_while_the_burst_stays_ready()
    {
        Burst.Enabled = Mini.Enabled = true;
        Ready(Burst);

        Ready(Mini, seconds: 20);

        Assert.Equal(["Burst ready"], _alerts.BurstBanner.Banners);
    }

    [Fact]
    public void Mini_alerts_again_once_the_burst_is_on_cooldown()
    {
        Burst.Enabled = Mini.Enabled = true;
        Ready(Burst);
        Publish(new SkillUsed(Burst.Id, _clock.Now));

        Ready(Mini, seconds: 30);

        Assert.Equal(["Burst ready", "Mini burst ready"], _alerts.BurstBanner.Banners);
    }

    [Fact]
    public void Mini_alerts_when_it_comes_back_before_the_burst_and_the_burst_alerts_later()
    {
        Burst.Enabled = Mini.Enabled = true;

        Ready(Mini);
        Ready(Burst, seconds: 40);

        Assert.Equal(["Mini burst ready", "Burst ready"], _alerts.BurstBanner.Banners);
    }

    [Fact]
    public void The_entries_are_saved_and_loaded()
    {
        Burst.Enabled = true;
        Burst.Slot = new QuickslotSlot(0, 5);
        Mini.SoundPath = "mini.wav";

        var again = new SkillNotifierModule();
        again.Initialize(new TestContext(_bus, _clock, _section, new FakeTemplateImages(), _alerts));

        Assert.True(again.Settings.BurstReady.Enabled);
        Assert.Equal(new QuickslotSlot(0, 5), again.Settings.BurstReady.Slot);
        Assert.Equal("mini.wav", again.Settings.MiniBurstReady.SoundPath);
        Assert.False(again.Settings.MiniBurstReady.Enabled);
    }

    [Fact]
    public void Detection_pausing_forgets_that_the_burst_was_ready()
    {
        Burst.Enabled = Mini.Enabled = true;
        Ready(Burst);
        Publish(new DetectionPaused(_clock.Now));

        Ready(Mini, seconds: 60);

        Assert.Equal(["Burst ready", "Mini burst ready"], _alerts.BurstBanner.Banners);
    }

    private void Watch()
    {
        Burst.Enabled = Mini.Enabled = true;
        Burst.Slot = new QuickslotSlot(0, 5);
        Mini.Slot = new QuickslotSlot(0, 6);
    }

    private void Reads(WatchedSkill skill, double secondsLeft, double at = 0) =>
        Publish(new CooldownRead(skill.Id, TimeSpan.FromSeconds(secondsLeft), _clock.Now + TimeSpan.FromSeconds(at)));

    [Fact]
    public void Mini_is_ignored_when_the_burst_number_shows_a_time_within_the_gap()
    {
        Watch();
        _module.Settings.MiniBurstGapSeconds = 10;

        Reads(Burst, secondsLeft: 6);
        Ready(Mini);
        Ready(Burst, seconds: 6);

        Assert.Equal(["Burst ready"], _alerts.BurstBanner.Banners);
    }

    [Fact]
    public void Mini_alerts_at_once_when_the_burst_is_further_off_than_the_gap()
    {
        Watch();
        _module.Settings.MiniBurstGapSeconds = 10;

        Reads(Burst, secondsLeft: 25);
        Ready(Mini);
        Ready(Burst, seconds: 25);

        Assert.Equal(["Mini burst ready", "Burst ready"], _alerts.BurstBanner.Banners);
    }

    [Fact]
    public void The_number_is_counted_down_to_the_moment_the_mini_comes_ready()
    {
        Watch();
        _module.Settings.MiniBurstGapSeconds = 10;

        Reads(Burst, secondsLeft: 12, at: 8); // read at 8 s: 10 s left when the mini comes ready at 10 s
        Ready(Mini, seconds: 10);

        Assert.Empty(_alerts.BurstBanner.Banners);
    }

    [Fact]
    public void An_old_burst_number_is_not_trusted()
    {
        Watch();
        _module.Settings.MiniBurstGapSeconds = 10;

        Reads(Burst, secondsLeft: 4);
        Ready(Mini, seconds: 5);

        Assert.Equal(["Mini burst ready"], _alerts.BurstBanner.Banners);
    }

    [Fact]
    public void A_gap_of_zero_never_ignores_the_mini()
    {
        Watch();
        _module.Settings.MiniBurstGapSeconds = 0;

        Reads(Burst, secondsLeft: 1);
        Ready(Mini);

        Assert.Equal(["Mini burst ready"], _alerts.BurstBanner.Banners);
    }

    [Fact]
    public void Mini_alerts_when_the_burst_number_was_never_read()
    {
        Watch();

        Ready(Mini);

        Assert.Equal(["Mini burst ready"], _alerts.BurstBanner.Banners);
    }

    [Fact]
    public void A_burst_told_by_its_button_lasts_from_the_use()
    {
        var skill = _module.Settings.AddSkill("W")!;
        skill.BorderGlow = true;
        skill.BorderOnSkipOnly = false;
        skill.BorderInBurst = true;
        _module.Settings.Burst.Source = BurstSource.Slot;
        _module.Settings.Burst.Seconds = 30;
        Burst.Enabled = true;
        Burst.Slot = new QuickslotSlot(0, 5);
        Assert.DoesNotContain(_module.CalibrationRequirements.Icons, i => i.IconId == BurstSettings.IconId(null, mini: false));

        Publish(new SkillReady(skill.Id, _clock.Now));
        Assert.Empty(_alerts.Borders);
        Publish(new SkillUsed(Burst.Id, _clock.Now));
        Publish(new SkillReady(skill.Id, _clock.Now + TimeSpan.FromSeconds(10)));
        Assert.Single(_alerts.Borders);
        Publish(new SkillReady(skill.Id, _clock.Now + TimeSpan.FromSeconds(31)));

        Assert.Single(_alerts.Borders);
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
