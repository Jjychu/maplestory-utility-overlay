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
    private readonly FakeTemplateImages _images = new();

    public BurstReadyTests()
    {
        _bus = new EventBus(_dispatcher);
        _module.Initialize(new TestContext(_bus, _clock, _section, _images, _alerts));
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
        Assert.Equal(["Burst", "Mini Burst"], _module.Settings.ReadyChecks.Select(s => s.Name));
        Assert.Empty(_module.QuickslotWatches);

        Ready(Burst);

        Assert.Empty(_alerts.BurstBanner.Banners);
        Assert.Empty(_alerts.Banners);
    }

    [Fact]
    public void An_entry_saved_under_an_older_name_gets_todays_name_and_keeps_its_settings()
    {
        var saved = SkillNotifierSettings.NewReadyCheck(SkillNotifierSettings.MiniBurstReadyId, "Mini burst");
        saved.Enabled = true;

        _module.Settings.MiniBurstReady = saved;

        Assert.Equal(("Mini Burst", true), (Mini.Name, Mini.Enabled));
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

        Assert.Equal(["Mini Burst ready"], _alerts.BurstBanner.Banners);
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

        Assert.Equal(["Burst ready", "Mini Burst ready"], _alerts.BurstBanner.Banners);
    }

    [Fact]
    public void Mini_alerts_when_it_comes_back_before_the_burst_and_the_burst_alerts_later()
    {
        Burst.Enabled = Mini.Enabled = true;

        Ready(Mini);
        Ready(Burst, seconds: 40);

        Assert.Equal(["Mini Burst ready", "Burst ready"], _alerts.BurstBanner.Banners);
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

        Assert.Equal(["Burst ready", "Mini Burst ready"], _alerts.BurstBanner.Banners);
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

        Assert.Equal(["Mini Burst ready", "Burst ready"], _alerts.BurstBanner.Banners);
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

        Assert.Equal(["Mini Burst ready"], _alerts.BurstBanner.Banners);
    }

    [Fact]
    public void A_gap_of_zero_never_ignores_the_mini()
    {
        Watch();
        _module.Settings.MiniBurstGapSeconds = 0;

        Reads(Burst, secondsLeft: 1);
        Ready(Mini);

        Assert.Equal(["Mini Burst ready"], _alerts.BurstBanner.Banners);
    }

    [Fact]
    public void Mini_alerts_when_the_burst_number_was_never_read()
    {
        Watch();

        Ready(Mini);

        Assert.Equal(["Mini Burst ready"], _alerts.BurstBanner.Banners);
    }

    [Fact]
    public void A_chosen_banner_icon_is_asked_for_but_optional()
    {
        Burst.UsesCalibratedPicture = true;

        var icon = Assert.Single(_module.CalibrationRequirements.Icons, i => i.IconId == BurstSettings.PictureId(null, mini: false));
        Assert.True(icon.IsOptional);
    }

    [Fact]
    public void A_burst_buff_no_skill_waits_for_can_still_be_calibrated_from_its_setup()
    {
        var icon = BurstSettings.IconId(null, mini: false);
        Assert.DoesNotContain(_module.CalibrationRequirements.Icons, i => i.IconId == icon);

        _module.Settings.Burst.Lasts = BurstLength.WhileShown;
        var offered = _module.RequestableCalibration;

        Assert.Contains(offered.Icons, i => i.IconId == icon);
        Assert.Contains(offered.Regions, r => r.RegionId == KnownRegions.BuffBar);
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

    private WatchedSkill SlotBurstSkill()
    {
        var skill = _module.Settings.AddSkill("W")!;
        skill.BorderGlow = true;
        skill.BorderOnSkipOnly = false;
        skill.BorderInBurst = true;
        _module.Settings.Burst.Source = BurstSource.Slot;
        _module.Settings.Burst.Seconds = 30;
        Burst.Enabled = true;
        Burst.Slot = new QuickslotSlot(0, 5);
        return skill;
    }

    [Fact]
    public void Using_the_mini_burst_puts_the_burst_on_a_short_cooldown_and_is_not_a_burst()
    {
        var skill = SlotBurstSkill();
        var at = TimeSpan.FromMinutes(5);
        Publish(new SkillUsed(Burst.Id, at)); // the burst's slot goes dark because the mini burst was used
        Publish(new CooldownRead(Burst.Id, TimeSpan.FromSeconds(40), at + TimeSpan.FromMilliseconds(200)));
        Publish(new SkillReady(skill.Id, at + TimeSpan.FromSeconds(10)));

        Assert.Empty(_alerts.Borders);
    }

    // The game's "Default" display method shows no seconds from one minute up.
    [Theory]
    [InlineData(2, 0.2, true)]
    [InlineData(1, 1.3, true)]
    [InlineData(1, 0.5, false)] // a mini burst of a full minute shows a 1 too, for a second
    public void Whole_minutes_that_stay_tell_the_burst_before_the_wait_is_over(int minutes, double after, bool told)
    {
        var skill = SlotBurstSkill();
        var at = TimeSpan.FromMinutes(5);
        Publish(new SkillUsed(Burst.Id, at));
        Publish(new CooldownMinutesRead(Burst.Id, minutes, at + TimeSpan.FromSeconds(after)));
        Publish(new SkillReady(skill.Id, at + TimeSpan.FromSeconds(1.4)));

        Assert.Equal(told ? 1 : 0, _alerts.Borders.Count);
    }

    [Fact]
    public void A_full_minutes_mini_burst_is_no_burst_though_it_shows_a_1_first()
    {
        var skill = SlotBurstSkill();
        var at = TimeSpan.FromMinutes(5);
        Publish(new SkillUsed(Burst.Id, at));
        Publish(new CooldownMinutesRead(Burst.Id, 1, at + TimeSpan.FromSeconds(0.8)));
        Publish(new CooldownRead(Burst.Id, TimeSpan.FromSeconds(59), at + TimeSpan.FromSeconds(1.1)));
        Publish(new SkillReady(skill.Id, at + TimeSpan.FromSeconds(10)));

        Assert.Empty(_alerts.Borders);
    }

    [Fact]
    public void The_burst_used_itself_shows_its_full_cooldown_and_is_a_burst()
    {
        var skill = SlotBurstSkill();
        var at = TimeSpan.FromMinutes(5);
        Publish(new SkillUsed(Burst.Id, at));
        Publish(new CooldownRead(Burst.Id, TimeSpan.FromSeconds(119), at + TimeSpan.FromMilliseconds(200)));
        Publish(new SkillReady(skill.Id, at + TimeSpan.FromSeconds(10)));

        Assert.Single(_alerts.Borders);
    }

    private (WatchedSkill ForBurst, WatchedSkill ForMini) BothButtonsTold()
    {
        _module.Settings.Burst.Source = BurstSource.Slot;
        _module.Settings.MiniBurst.Source = BurstSource.Slot;
        _module.Settings.Burst.Seconds = 30;
        _module.Settings.MiniBurst.Seconds = 20;
        Burst.Enabled = true;
        Burst.Slot = new QuickslotSlot(0, 5);
        Mini.Enabled = true;
        Mini.Slot = new QuickslotSlot(0, 6);
        var forBurst = _module.Settings.AddSkill("B")!;
        forBurst.BorderGlow = true;
        forBurst.BorderOnSkipOnly = false;
        forBurst.BorderInBurst = true;
        var forMini = _module.Settings.AddSkill("M")!;
        forMini.BorderGlow = true;
        forMini.BorderOnSkipOnly = false;
        forMini.BorderInMiniBurst = true;
        return (forBurst, forMini);
    }

    [Fact]
    public void Using_the_burst_darkens_the_mini_burst_too_and_is_only_a_burst()
    {
        var (forBurst, forMini) = BothButtonsTold();
        var at = TimeSpan.FromMinutes(5);
        Publish(new SkillUsed(Burst.Id, at));
        Publish(new SkillUsed(Mini.Id, at));
        Publish(new CooldownRead(Mini.Id, TimeSpan.FromSeconds(60), at + TimeSpan.FromMilliseconds(200))); // its full cooldown
        Publish(new CooldownRead(Burst.Id, TimeSpan.FromSeconds(119), at + TimeSpan.FromMilliseconds(250)));
        Publish(new SkillReady(forMini.Id, at + TimeSpan.FromSeconds(5)));
        Assert.Empty(_alerts.Borders);
        Publish(new SkillReady(forBurst.Id, at + TimeSpan.FromSeconds(5)));

        Assert.Single(_alerts.Borders);
    }

    [Fact]
    public void Using_the_mini_burst_darkens_the_burst_too_and_is_only_a_mini_burst()
    {
        var (forBurst, forMini) = BothButtonsTold();
        var at = TimeSpan.FromMinutes(5);
        Publish(new SkillUsed(Mini.Id, at));
        Publish(new SkillUsed(Burst.Id, at));
        Publish(new CooldownRead(Mini.Id, TimeSpan.FromSeconds(60), at + TimeSpan.FromMilliseconds(200)));
        Publish(new CooldownRead(Burst.Id, TimeSpan.FromSeconds(40), at + TimeSpan.FromMilliseconds(250))); // short: the mini's doing
        Publish(new SkillReady(forBurst.Id, at + TimeSpan.FromSeconds(5)));
        Assert.Empty(_alerts.Borders);
        Publish(new SkillReady(forMini.Id, at + TimeSpan.FromSeconds(5)));

        Assert.Single(_alerts.Borders);
    }

    [Fact]
    public void A_mini_burst_used_with_no_burst_slot_going_dark_is_a_mini_burst()
    {
        var (_, forMini) = BothButtonsTold();
        var at = TimeSpan.FromMinutes(5);
        Publish(new SkillUsed(Mini.Id, at));
        Publish(new CooldownRead(Mini.Id, TimeSpan.FromSeconds(60), at + TimeSpan.FromMilliseconds(200)));
        Publish(new SkillReady(forMini.Id, at + TimeSpan.FromSeconds(5)));

        Assert.Single(_alerts.Borders);
    }

    private void Cooldown(WatchedSkill skill, int seconds) =>
        Publish(new CooldownRead(skill.Id, TimeSpan.FromSeconds(seconds), _clock.Now));

    [Fact]
    public void The_banner_comes_early_once_per_cooldown_and_again_for_the_next()
    {
        Burst.Enabled = true;
        Burst.Slot = new QuickslotSlot(0, 5);
        Burst.BannerLeads = [10];

        Cooldown(Burst, 108);
        Cooldown(Burst, 12);
        Assert.Empty(_alerts.BurstBanner.Banners);
        Cooldown(Burst, 10);
        Assert.Equal(["Burst ready in 10s"], _alerts.BurstBanner.Banners);
        Cooldown(Burst, 9);
        Cooldown(Burst, 8);
        Assert.Single(_alerts.BurstBanner.Banners);

        Ready(Burst);
        Assert.Equal(["Burst ready in 10s", "Burst ready"], _alerts.BurstBanner.Banners);
        Cooldown(Burst, 108); // used again
        Cooldown(Burst, 10);

        Assert.Equal(["Burst ready in 10s", "Burst ready", "Burst ready in 10s"], _alerts.BurstBanner.Banners);
    }

    [Fact]
    public void The_banner_can_warn_at_several_times_each_once()
    {
        Burst.Enabled = true;
        Burst.Slot = new QuickslotSlot(0, 5);
        Burst.BannerLeads = [10, 30, 5, 30]; // kept biggest first, no repeats

        Assert.Equal([30, 10, 5], Burst.BannerLeads);
        Cooldown(Burst, 31);
        Cooldown(Burst, 30);
        Cooldown(Burst, 29);
        Cooldown(Burst, 10);
        Cooldown(Burst, 5);
        Cooldown(Burst, 5);

        Assert.Equal(["Burst ready in 30s", "Burst ready in 10s", "Burst ready in 5s"], _alerts.BurstBanner.Banners);
    }

    [Fact]
    public void The_sound_can_warn_at_several_times_with_its_own_sound_not_the_ready_one()
    {
        Burst.Enabled = true;
        Burst.Slot = new QuickslotSlot(0, 5);
        Burst.PlaySound = true;
        Burst.SoundPath = "ready.wav";
        Burst.WarnSoundPath = "warn.wav";
        Burst.SoundLeads = [20, 5];

        Cooldown(Burst, 21);
        Cooldown(Burst, 20);
        Cooldown(Burst, 19);
        Cooldown(Burst, 5);
        Cooldown(Burst, 4);

        Assert.Equal(["warn.wav", "warn.wav"], _alerts.PlayedSounds.Select(p => p.File));
    }

    [Fact]
    public void With_only_the_burst_on_the_mini_burst_gives_no_warnings_when_the_burst_is_close()
    {
        _module.Settings.MiniBurstGapSeconds = 10;
        Burst.Enabled = true;
        Burst.Slot = new QuickslotSlot(0, 5);
        Mini.Enabled = true;
        Mini.Slot = new QuickslotSlot(0, 6);
        Burst.PlaySound = Mini.PlaySound = true;
        Burst.SoundLeads = Mini.SoundLeads = [10];
        Burst.CountdownSeconds = Mini.CountdownSeconds = 3;

        Cooldown(Burst, 14);
        Cooldown(Mini, 11);  // 3 s from the burst: close
        Cooldown(Mini, 10);
        Cooldown(Mini, 5);
        Assert.Empty(_alerts.PlayedSounds);
        Assert.Empty(_alerts.BurstBanner.Banners);

        Cooldown(Burst, 10); // the burst still warns
        Assert.Single(_alerts.PlayedSounds);
    }

    [Fact]
    public void The_countdown_shows_each_second_once_with_the_tick_sound_when_on()
    {
        Burst.Enabled = true;
        Burst.Slot = new QuickslotSlot(0, 5);
        Burst.CountdownSeconds = 3;
        Burst.TickSound = true;
        Burst.TickSoundPath = "tick.wav";
        Burst.PlaySound = false;

        Cooldown(Burst, 4);
        Assert.Empty(_alerts.BurstBanner.Banners);
        Cooldown(Burst, 3);
        Cooldown(Burst, 3); // read again in the same second
        Cooldown(Burst, 2);
        Cooldown(Burst, 1);

        Assert.Equal(["Burst ready in 3s", "Burst ready in 2s", "Burst ready in 1s"], _alerts.BurstBanner.Banners);
        Assert.Equal(3, _alerts.PlayedSounds.Count(p => p.File == "tick.wav"));

        Cooldown(Burst, 100); // a new cooldown: it counts down again
        Cooldown(Burst, 3);
        Assert.Equal(4, _alerts.BurstBanner.Banners.Count);
    }

    [Fact]
    public void The_countdown_is_silent_without_the_tick_sound_and_off_by_default()
    {
        Mini.Enabled = true;
        Mini.Slot = new QuickslotSlot(0, 6);
        Cooldown(Mini, 2);
        Assert.Empty(_alerts.BurstBanner.Banners);

        Mini.CountdownSeconds = 5;
        Cooldown(Mini, 2);
        Assert.Equal(["Mini Burst ready in 2s"], _alerts.BurstBanner.Banners);
        Assert.Empty(_alerts.PlayedSounds);
    }

    [Fact]
    public void Burst_and_mini_burst_start_with_the_ready_glow_replacing_the_early_one()
    {
        foreach (var skill in new[] { Burst, Mini })
        {
            Assert.Equal(ReadyWithEarly.Replace, skill.GlowWithEarly);
        }

        var fresh = new SkillNotifierSettings();
        Assert.Equal(ReadyWithEarly.Replace, fresh.BurstReady.GlowWithEarly);
    }

    [Fact]
    public void A_saved_file_without_the_choice_loads_as_replace_and_a_saved_skip_stays_skip()
    {
        var none = System.Text.Json.JsonSerializer.Deserialize<WatchedSkill>("{}", SettingsJson.Options)!;
        Assert.Equal(ReadyWithEarly.Replace, none.GlowWithEarly);

        var skip = System.Text.Json.JsonSerializer.Deserialize<WatchedSkill>(
            "{\"glowWithEarly\":\"skip\",\"borderWithEarly\":\"skip\"}", SettingsJson.Options)!;
        Assert.Equal(ReadyWithEarly.Skip, skip.GlowWithEarly);

        var bad = new WatchedSkill { GlowWithEarly = (ReadyWithEarly)99 };
        Assert.Equal(ReadyWithEarly.Replace, bad.GlowWithEarly);
    }

    [Fact]
    public void An_older_single_early_time_is_kept_as_the_first_banner_time()
    {
        var skill = System.Text.Json.JsonSerializer.Deserialize<WatchedSkill>("{\"BannerLeadSeconds\":15}")!;
        Assert.Equal([15], skill.BannerLeads);
    }

    [Fact]
    public void Each_alert_has_its_own_early_time_and_one_that_is_off_stays_quiet()
    {
        Mini.Enabled = true;
        Mini.Slot = new QuickslotSlot(0, 6);
        Mini.ShowBanner = true;
        Mini.BannerLeads = []; // no early banner
        Mini.PlaySound = true;
        Mini.SoundLeads = [20];
        Mini.BorderGlow = true;
        Mini.BorderLeadSeconds = 5;
        Mini.Glow = false;
        Mini.GlowLeadSeconds = 15; // set, but the glow is off

        Cooldown(Mini, 21);
        Assert.Empty(_alerts.PlayedSounds);
        Cooldown(Mini, 20);
        Assert.Single(_alerts.PlayedSounds);
        Cooldown(Mini, 15);
        Assert.Empty(_alerts.Borders);
        Cooldown(Mini, 5);

        Assert.Single(_alerts.PlayedSounds);
        Assert.Single(_alerts.Borders);
        Assert.Empty(_alerts.BurstBanner.Banners);
        Assert.Equal(0, _alerts.Flashes);
    }

    private void SetUpTwoLayers(int frameLead, int effectLead)
    {
        Mini.Enabled = true;
        Mini.Slot = new QuickslotSlot(0, 6);
        Mini.BorderGlow = true;
        Mini.BorderPattern = ScreenGlowPattern.Edges;
        Mini.BorderMilliseconds = 2000;
        Mini.BorderLeadSeconds = frameLead;
        Mini.BorderSecond.Pattern = ScreenGlowPattern.Rain;
        Mini.BorderSecond.Milliseconds = 3000;
        Mini.BorderSecond.LeadSeconds = effectLead;
        Mini.BorderSecond.Enabled = true;
    }

    [Theory]
    [InlineData(0, 5, ScreenGlowPattern.Rain, 8, ScreenGlowPattern.Edges, 2)]
    [InlineData(5, 0, ScreenGlowPattern.Edges, 7, ScreenGlowPattern.Rain, 3)]
    public void Either_layer_can_start_early_and_the_other_joins_it_at_ready(
        int frameLead, int effectLead, ScreenGlowPattern first, int firstSeconds, ScreenGlowPattern then, int thenSeconds)
    {
        SetUpTwoLayers(frameLead, effectLead);

        Cooldown(Mini, 5);
        Assert.Equal(first, Assert.Single(_alerts.BorderLooks).Pattern);
        Ready(Mini);

        Assert.Equal([first, then], _alerts.BorderLooks.Select(l => l.Pattern));
        Assert.Equal([TimeSpan.FromSeconds(firstSeconds), TimeSpan.FromSeconds(thenSeconds)], _alerts.Borders.Select(b => b.Length));
        Assert.True(_alerts.BorderLooks[1].Layer);
    }

    [Fact]
    public void Two_layers_that_both_started_early_are_not_started_again_at_ready()
    {
        SetUpTwoLayers(3, 5);

        Cooldown(Mini, 5);
        Cooldown(Mini, 3);
        Ready(Mini);

        Assert.Equal([ScreenGlowPattern.Rain, ScreenGlowPattern.Edges], _alerts.BorderLooks.Select(l => l.Pattern));
        Assert.Equal([false, true], _alerts.BorderLooks.Select(l => l.Layer));
    }

    [Fact]
    public void A_saved_early_screen_glow_of_the_other_kind_becomes_a_layer_that_starts_early()
    {
        const string json = """{"borderWithEarly":"replace","borderPattern":"Edges","borderLeadSeconds":5,"earlyLook":{"borderPattern":"Rain","borderIntensity":0.9}}""";

        var skill = System.Text.Json.JsonSerializer.Deserialize<WatchedSkill>(json, SettingsJson.Options)!;

        Assert.True(skill.BorderSecond.Enabled);
        Assert.Equal(ScreenGlowPattern.Rain, skill.BorderSecond.Pattern);
        Assert.Equal(0.9, skill.BorderSecond.Intensity);
        Assert.Equal(5, skill.BorderSecond.LeadSeconds);
        Assert.Equal(0, skill.BorderLeadSeconds);
        Assert.DoesNotContain("borderWithEarly", System.Text.Json.JsonSerializer.Serialize(skill, SettingsJson.Options), StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void A_saved_early_screen_glow_of_the_same_kind_leaves_the_ready_look_starting_early()
    {
        const string json = """{"borderWithEarly":"skip","borderLeadSeconds":5,"earlyLook":{"borderPattern":"Vignette"}}""";

        var skill = System.Text.Json.JsonSerializer.Deserialize<WatchedSkill>(json, SettingsJson.Options)!;

        Assert.False(skill.BorderSecond.Enabled);
        Assert.Equal(5, skill.BorderLeadSeconds);
    }

    [Fact]
    public void A_start_between_two_seconds_waits_from_the_number_before_it()
    {
        SetUpTwoLayers(0, 5);
        Mini.BorderSecond.LeadSeconds = 4.5;
        var waits = new List<(TimeSpan Wait, Action Action)>();
        _module.Later = (wait, action) =>
        {
            waits.Add((wait, action));
            return new CancellationTokenSource();
        };

        Cooldown(Mini, 5);
        Assert.Empty(_alerts.Borders);
        var (wait, start) = Assert.Single(waits);
        Assert.Equal(TimeSpan.FromSeconds(0.5), wait);
        start();

        Assert.Equal(TimeSpan.FromSeconds(7.5), Assert.Single(_alerts.Borders).Length);
    }

    [Fact]
    public void The_test_button_brings_the_layers_in_their_timed_order()
    {
        SetUpTwoLayers(2, 5);
        var waits = new List<(TimeSpan Wait, Action Action)>();
        _module.Later = (wait, action) =>
        {
            waits.Add((wait, action));
            return new CancellationTokenSource();
        };

        _module.TestPart(Mini, "Border", "Ready");

        Assert.Equal([ScreenGlowPattern.Rain], _alerts.BorderLooks.Select(l => l.Pattern));
        var (wait, then) = Assert.Single(waits);
        Assert.Equal(TimeSpan.FromSeconds(3), wait);
        then();
        Assert.Equal([ScreenGlowPattern.Rain, ScreenGlowPattern.Edges], _alerts.BorderLooks.Select(l => l.Pattern));
        Assert.Equal([TimeSpan.FromSeconds(8), TimeSpan.FromSeconds(4)], _alerts.Borders.Select(b => b.Length));
        Assert.True(_alerts.BorderLooks[1].Layer);
    }

    [Theory]
    [InlineData("used")]
    [InlineData("detection paused")]
    [InlineData("module stopped")]
    [InlineData("fight ended")]
    public void A_screen_glow_that_started_early_is_stopped_like_any_other(string how)
    {
        Mini.Enabled = true;
        Mini.Slot = new QuickslotSlot(0, 6);
        Mini.BorderGlow = true;
        Mini.BorderLeadSeconds = 5;
        _module.Settings.BurstOnlyInBossFights = how == "fight ended";
        if (how == "fight ended")
        {
            Publish(new BossFightStarted(_clock.Now));
        }
        Cooldown(Mini, 5);
        Assert.Single(_alerts.Borders);
        Assert.Equal(0, _alerts.CancelledBorders);

        switch (how)
        {
            case "used":
                Publish(new SkillUsed(Mini.Id, _clock.Now));
                break;
            case "detection paused":
                Publish(new DetectionPaused(_clock.Now));
                break;
            case "module stopped":
                _module.Stop();
                break;
            default:
                Publish(new BossFightEnded(_clock.Now));
                break;
        }

        Assert.Equal(1, _alerts.CancelledBorders);
    }

    [Fact]
    public void The_early_look_is_saved_with_the_burst_and_restored_with_it()
    {
        Mini.EarlyLook!.BorderIntensity = 0.9;
        var json = System.Text.Json.JsonSerializer.Serialize(Mini);
        var back = System.Text.Json.JsonSerializer.Deserialize<WatchedSkill>(json)!;
        Assert.Equal(0.9, back.EarlyLook!.BorderIntensity);
        Assert.Null(back.EarlyLook.EarlyLook);
    }

    [Fact]
    public void The_test_button_tries_only_the_open_tab_and_part()
    {
        Mini.Enabled = true;
        Mini.Slot = new QuickslotSlot(0, 6);
        Mini.ShowBanner = true;
        Mini.PlaySound = true;
        Mini.BorderGlow = true;
        Mini.BorderIntensity = 0.4;

        _module.TestPart(Mini, "Border", "Ready");
        Assert.Equal([0.4], _alerts.Borders.Select(b => b.Intensity));
        Assert.Empty(_alerts.BurstBanner.Banners);
        Assert.Empty(_alerts.PlayedSounds);
        Assert.Equal(0, _alerts.Flashes);

        _module.TestPart(Mini, "Alerts", "Ready");
        Assert.Single(_alerts.PlayedSounds);
    }

    [Fact]
    public void The_ready_glow_can_show_over_the_early_one()
    {
        _images.Set(Mini.Id, FakeTemplateImages.Solid(10, 10, 1, 2, 3) with { Source = new ClientRect(100, 100, 10, 10) });
        Mini.Enabled = true;
        Mini.Slot = new QuickslotSlot(0, 6);
        Mini.Glow = true;
        Mini.GlowLeadSeconds = 5;
        Mini.GlowWithEarly = ReadyWithEarly.Overlap;

        Cooldown(Mini, 5);
        Ready(Mini);

        Assert.Equal([Mini.Id], _alerts.LayeredGlows);
    }

    [Fact]
    public void The_ready_glow_can_skip_when_the_early_one_is_showing()
    {
        _images.Set(Mini.Id, FakeTemplateImages.Solid(10, 10, 1, 2, 3) with { Source = new ClientRect(100, 100, 10, 10) });
        Mini.Enabled = true;
        Mini.Slot = new QuickslotSlot(0, 6);
        Mini.Glow = true;
        Mini.GlowLeadSeconds = 5;
        Mini.GlowWithEarly = ReadyWithEarly.Skip;

        Cooldown(Mini, 5);
        Ready(Mini);

        Assert.Equal([Mini.Id], _alerts.KeptGlows);
        Assert.Empty(_alerts.LayeredGlows);
    }

    [Fact]
    public void An_entry_that_is_off_gives_no_early_warning()
    {
        Burst.Enabled = false;
        Burst.BannerLeads = [10];

        Cooldown(Burst, 10);

        Assert.Empty(_alerts.BurstBanner.Banners);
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
