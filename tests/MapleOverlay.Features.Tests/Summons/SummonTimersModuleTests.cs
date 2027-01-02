using System.Runtime.ExceptionServices;
using System.Windows;
using System.Windows.Controls;
using MapleOverlay.Core;
using MapleOverlay.Core.Alerts;
using MapleOverlay.Core.Calibration;
using MapleOverlay.Core.Events;
using MapleOverlay.Core.Settings;
using MapleOverlay.Features.Common;
using MapleOverlay.Features.Summons;
using MapleOverlay.TestSupport;

namespace MapleOverlay.Features.Tests.Summons;

public class SummonTimersModuleTests
{
    private const string Janus = SummonSettings.JanusId;
    private static readonly QuickslotSlot Slot = new(0, 1);

    private readonly FakeClock _clock = new(TimeSpan.FromSeconds(100));
    private readonly ManualUiDispatcher _dispatcher = new();
    private readonly EventBus _bus;
    private readonly FakeAlertServices _alerts = new();
    private readonly InMemorySettingsSection _section = new(SummonTimersModule.ModuleId);
    private readonly FakeTemplateImages _images = new();
    private readonly FakeQuickslots _quickslots = new();
    private readonly FakeCharacter _character = new();
    private readonly SummonTimersModule _module;
    private Action _tick = () => { };
    private double _now;

    public SummonTimersModuleTests()
    {
        _bus = new EventBus(_dispatcher);
        _quickslots.SetUp(10);
        _module = new SummonTimersModule((_, tick) =>
        {
            _tick = tick;
            return new NoTimer();
        });
    }

    [Fact]
    public void Janus_and_Erda_Shower_are_offered_switched_off_and_need_nothing_calibrated()
    {
        Start();

        Assert.Equal(["Janus", "Erda Shower", "Ring of Restraint"], _module.Settings.Summons.Select(s => s.Name));
        Assert.All(_module.Settings.Summons, s => Assert.False(s.Enabled));
        Assert.Empty(_module.CountdownIconIds);
        Assert.Same(CalibrationRequirements.None, _module.CalibrationRequirements);
    }

    [Fact]
    public void The_Home_list_has_only_summons_that_are_on_with_an_alert_and_says_which_cannot_fire_yet()
    {
        Start();
        Assert.Empty(_module.ActiveAlerts);

        Enable(Janus);
        var summon = _module.Settings.Find(Janus)!;
        (summon.ShowBanner, summon.PlaySound, summon.Glow, summon.BorderGlow) = (true, true, false, false);

        var alert = Assert.Single(_module.ActiveAlerts);
        Assert.Equal(AlertKinds.Banner | AlertKinds.Sound, alert.Kinds);
        Assert.False(alert.Ready); // its icon isn't calibrated

        (summon.ShowBanner, summon.PlaySound) = (false, false);
        Assert.Empty(_module.ActiveAlerts);
    }

    [Fact]
    public void Each_summon_that_is_on_needs_its_icon_in_the_buff_bar_or_favorites()
    {
        Start();
        Enable(Janus);
        var spider = _module.Settings.AddClassSummon("Spider")!;

        var needed = _module.CalibrationRequirements;

        Assert.Equal([Janus, spider.Id], needed.Icons.Select(i => i.IconId));
        Assert.Equal("summon-1", spider.Id);
        Assert.All(needed.Icons, i => Assert.Equal([KnownRegions.BuffBar, KnownRegions.BuffFavorites], i.SearchRegionIds));
        Assert.All(needed.Icons, i => Assert.Contains("Record", i.Hint));
        Assert.Equal([KnownRegions.BuffBar, KnownRegions.BuffFavorites], needed.Regions.Select(r => r.RegionId));
        Assert.All(needed.Icons, i => Assert.True(_module.OwnsIcon(i.IconId)));
        Assert.False(_module.OwnsIcon("fatal"));
        Assert.False(_module.OwnsIcon("skill-notifier-1"));
    }

    [Fact]
    public void A_switched_off_summon_can_still_be_calibrated_from_its_page()
    {
        Start();

        var offered = _module.RequestableCalibration;

        Assert.Equal(_module.Settings.Summons.Select(s => s.Id), offered.Icons.Select(i => i.IconId));
        Assert.Contains(offered.Regions, r => r.RegionId == KnownRegions.BuffBar);
    }

    [Fact]
    public void Turning_a_summon_on_or_off_changes_the_icons_to_read()
    {
        Start();
        var changes = 0;
        _module.CountdownIconsChanged += (_, _) => changes++;

        Enable(Janus);
        Assert.Equal([Janus], _module.CountdownIconIds);
        Enable(Janus, false);
        Assert.Empty(_module.CountdownIconIds);
        Assert.Equal(2, changes);
    }

    [Fact]
    public void It_warns_once_per_cast_when_the_number_reaches_the_warning_time()
    {
        Start();
        Enable(Janus);

        Read(Janus, 13, 12, 11);
        Assert.Empty(_alerts.Banners);
        Read(Janus, 10, 9, 8, 7, 6, 5);

        Assert.Equal(["Janus ending in 10s"], _alerts.Banners);
        Assert.Equal([Janus], _alerts.BannerKeys);
        Assert.Equal(1, _alerts.Sounds);
    }

    [Fact]
    public void A_class_summon_set_to_boss_fights_only_stays_quiet_until_a_fight_and_does_not_catch_up()
    {
        Start();
        var spider = _module.Settings.AddClassSummon("Spider")!;
        spider.Enabled = true;
        spider.OnlyInBossFights = true;
        spider.CountdownSeconds = 3;

        Read(spider.Id, 13, 12, 11, 10, 9, 8, 7, 6, 5, 4, 3, 2); // the warning at 10 s and the countdown pass unheard
        Assert.Empty(_alerts.Banners);
        Assert.Equal(0, _alerts.Sounds);

        Publish(new BossFightStarted(Now));
        Read(spider.Id, 1);
        Assert.Equal(["Spider ending in 1s"], _alerts.Banners); // what is still ahead sounds; nothing late for what went by

        Read(spider.Id, 25, 24, 23, 22, 21, 20, 19, 18, 17, 16, 15, 14, 13, 12, 11, 10); // recast during the fight
        Assert.Equal(["Spider ending in 1s", "Spider ending in 10s"], _alerts.Banners);

        Publish(new BossFightEnded(Now));
        Read(spider.Id, 9, 8, 7, 6, 5, 4, 3);
        Assert.Equal(["Spider ending in 1s", "Spider ending in 10s"], _alerts.Banners); // the fight is over: quiet again
    }

    [Fact]
    public void Janus_ignores_the_boss_fight_switch_and_the_test_button_ignores_it_too()
    {
        Start();
        Enable(Janus);
        Find(Janus).OnlyInBossFights = true; // not offered for Janus, but an old file may hold it
        var spider = _module.Settings.AddClassSummon("Spider")!;
        spider.OnlyInBossFights = true;

        Read(Janus, 13, 12, 11, 10);
        Assert.Equal(["Janus ending in 10s"], _alerts.Banners);

        _module.Test(spider);
        Assert.Equal(2, _alerts.Banners.Count);
    }

    [Fact]
    public void The_boss_fight_switch_is_saved_and_restored_with_the_summon()
    {
        Start();
        var spider = _module.Settings.AddClassSummon("Spider")!;
        spider.OnlyInBossFights = true;

        var copy = System.Text.Json.JsonSerializer.Deserialize<Summon>(System.Text.Json.JsonSerializer.Serialize(spider))!;

        Assert.True(copy.OnlyInBossFights);
        Assert.True(copy.WaitsForBossFight);
    }

    [Fact]
    public void The_countdown_shows_each_second_once_with_the_tick_and_covers_the_warning_banner()
    {
        Start();
        Enable(Janus);
        var janus = Find(Janus);
        janus.PlaySound = false;
        janus.CountdownSeconds = 3;
        janus.TickSound = true;
        janus.TickSoundPath = "tick.wav";

        Read(Janus, 12, 10, 4); // 10 is the warning time but is outside the countdown
        Assert.Equal(["Janus ending in 10s"], _alerts.Banners);
        Read(Janus, 3, 3, 2, 1);

        Assert.Equal(
            ["Janus ending in 10s", "Janus ending in 3s", "Janus ending in 2s", "Janus ending in 1s"], _alerts.Banners);
        Assert.Equal(3, _alerts.PlayedSounds.Count(p => p.File == "tick.wav"));

        Read(Janus, 100, 3); // recast: counts down again
        Assert.Equal(5, _alerts.Banners.Count);
    }

    [Fact]
    public void A_warning_inside_the_countdown_gives_its_sound_but_not_a_second_banner()
    {
        Start();
        Enable(Janus);
        var janus = Find(Janus);
        janus.CountdownSeconds = 10;
        janus.PlaySound = true;

        Read(Janus, 11, 10, 9);

        Assert.Equal(["Janus ending in 10s", "Janus ending in 9s"], _alerts.Banners);
        Assert.Equal(1, _alerts.Sounds);
    }

    [Fact]
    public void The_screen_glow_flashes_at_each_warning_with_its_own_look()
    {
        Start();
        Enable(Janus);
        var janus = Find(Janus);
        janus.BorderGlow = true;
        janus.BorderColor = "#33B5FF";
        janus.BorderPattern = ScreenGlowPattern.Vignette;
        janus.BorderMotion = ScreenGlowMotion.Pulse;
        janus.BorderFadeMilliseconds = 0;
        janus.BorderMilliseconds = 1500;

        Read(Janus, 11, 10, 9);

        var border = Assert.Single(_alerts.Borders);
        Assert.Equal(TimeSpan.FromMilliseconds(1500), border.Length);
        var look = Assert.Single(_alerts.BorderLooks);
        Assert.Equal((ScreenGlowPattern.Vignette, ScreenGlowMotion.Pulse, true), (look.Pattern, look.Motion, look.NoFade));
    }

    [Fact]
    public void The_screen_glow_also_has_a_speed_and_a_ramp_time_and_the_shared_options_follow_the_summon()
    {
        Start();
        Enable(Janus);
        var janus = Find(Janus);
        janus.BorderGlow = true;
        janus.BorderMotion = ScreenGlowMotion.Ramp;
        janus.BorderRampMilliseconds = 2500;
        janus.BorderMotionSpeed = 200;
        janus.BorderGlowOptions.Intensity = 0.3;

        Read(Janus, 11, 10, 9);

        Assert.Equal(0.3, Assert.Single(_alerts.Borders).Intensity);
        var look = Assert.Single(_alerts.BorderLooks);
        Assert.Equal((2500, 2.0), (look.RampMilliseconds, look.Speed));
        Assert.Equal(0.3, janus.BorderIntensity);
    }

    [Fact]
    public void The_screen_glow_speed_and_ramp_time_survive_saving_and_old_files_get_the_defaults()
    {
        var a = new Summon { BorderMotionSpeed = 250, BorderRampMilliseconds = 1200, BorderCycles = 3, BorderAfter = ScreenGlowAfter.RampDown };
        var b = System.Text.Json.JsonSerializer.Deserialize<Summon>(System.Text.Json.JsonSerializer.Serialize(a))!;

        Assert.Equal((250, 1200, 3, ScreenGlowAfter.RampDown), (b.BorderMotionSpeed, b.BorderRampMilliseconds, b.BorderCycles, b.BorderAfter));
        var old = System.Text.Json.JsonSerializer.Deserialize<Summon>("{\"BorderGlow\":true}")!;
        Assert.Equal((100, 3000, 0), (old.BorderMotionSpeed, old.BorderRampMilliseconds, old.BorderCycles));
    }

    [Fact]
    public void The_screen_glow_stays_quiet_when_it_is_off()
    {
        Start();
        Enable(Janus);

        Read(Janus, 11, 10, 9);

        Assert.Empty(_alerts.Borders);
    }

    [Fact]
    public void Every_warning_time_warns_once_per_cast()
    {
        Start();
        Enable(Janus);
        AddWarnings(Janus, 30, 5);

        Read(Janus, 31, 30, 29, 11, 10, 9, 6, 5, 5);
        Read(Janus, 116, 30);
        _images.Set(Janus, FakeTemplateImages.Solid(32, 32, 1, 2, 3));

        Assert.Equal(
            ["Janus ending in 30s", "Janus ending in 10s", "Janus ending in 5s", "Janus ending in 30s"], _alerts.Banners);
        Assert.Equal("Warns at 30, 10, 5 s", Find(Janus).Status);
    }

    [Fact]
    public void Times_passed_together_warn_once()
    {
        Start();
        Enable(Janus);
        AddWarnings(Janus, 30);

        Read(Janus, 8, 7);

        Assert.Single(_alerts.Banners);
    }

    [Fact]
    public void There_is_room_for_three_more_warnings()
    {
        var summon = new Summon();
        for (var i = 0; i < 5; i++)
        {
            summon.AddWarning();
        }

        Assert.Equal(Summon.MaxExtraWarnings, summon.ExtraWarnings.Count);
        Assert.False(summon.CanAddWarning);
    }

    [Fact]
    public void A_glow_waiting_for_the_cooldown_starts_when_the_slot_is_ready_and_stops_when_it_is_used()
    {
        Start();
        Enable(Janus);
        Pick(Janus);
        var changes = 0;
        _module.QuickslotWatchesChanged += (_, _) => changes++;
        Assert.Empty(_module.QuickslotWatches);

        Find(Janus).GlowWhenReady = true;

        var watch = Assert.Single(_module.QuickslotWatches);
        Assert.Equal((Janus, (QuickslotSlot?)Slot), (watch.SkillId, watch.Slot));
        Assert.True(changes > 0);

        Read(Janus, 10);
        Assert.Single(_alerts.Banners);
        Assert.Empty(_alerts.Glows);

        Publish(new SkillReady(Janus, Now));
        Assert.Equal([(TimeSpan?)TimeSpan.FromSeconds(10)], _alerts.GlowLengths);
        Publish(new SkillUsed(Janus, Now));
        Assert.Equal([Janus], _alerts.CancelledGlows);
    }

    [Fact]
    public void A_glow_until_the_recast_pauses_while_the_quickslot_bar_is_gone_and_a_recast_ends_it_after()
    {
        Start();
        Enable(Janus);
        Pick(Janus);
        Read(Janus, 10); // at 101: glows for at most 10 s
        Assert.Equal([(TimeSpan?)TimeSpan.FromSeconds(10)], _alerts.GlowLengths);

        Publish(new QuickslotBarHidden(At(104)));
        Assert.Equal([Janus], _alerts.CancelledGlows);
        Publish(new QuickslotBarShown(At(114)));
        Assert.Equal(TimeSpan.FromSeconds(7), _alerts.GlowLengths[1]);
        Assert.Single(_alerts.Banners);

        Read(Janus, 40); // recast
        Assert.Equal([Janus, Janus], _alerts.CancelledGlows);
    }

    [Fact]
    public void A_summon_glow_paused_longer_than_30_seconds_does_not_come_back()
    {
        Start();
        Enable(Janus);
        Pick(Janus);
        Read(Janus, 10);

        Publish(new QuickslotBarHidden(At(102)));
        Publish(new QuickslotBarShown(At(140)));

        Assert.Single(_alerts.Glows);
    }

    [Fact]
    public void A_summon_glow_that_starts_while_the_quickslot_bar_is_gone_shows_when_it_is_back()
    {
        Start();
        Enable(Janus);
        Pick(Janus);
        Publish(new QuickslotBarHidden(At(100)));

        Read(Janus, 10);
        Assert.Single(_alerts.Banners); // the banner isn't on the bar
        Assert.Empty(_alerts.Glows);

        Publish(new QuickslotBarShown(At(105)));
        Assert.Equal([(TimeSpan?)TimeSpan.FromSeconds(10)], _alerts.GlowLengths);
    }

    private static TimeSpan At(double seconds) => TimeSpan.FromSeconds(seconds);

    [Fact]
    public void A_glow_at_the_warning_watches_no_slot_and_ignores_the_ready_flash()
    {
        Start();
        Enable(Janus);
        Pick(Janus);

        Publish(new SkillReady(Janus, Now));

        Assert.Empty(_module.QuickslotWatches);
        Assert.Empty(_alerts.Glows);
    }

    [Fact]
    public void A_skipped_reading_still_warns()
    {
        Start();
        Enable(Janus);

        Read(Janus, 12);
        Read(Janus, 8);

        Assert.Single(_alerts.Banners);
    }

    [Fact]
    public void A_summon_first_seen_under_its_warning_time_warns_once()
    {
        Start();
        Enable(Janus);

        Read(Janus, 7, 6);

        Assert.Single(_alerts.Banners);
    }

    [Fact]
    public void A_recast_after_the_warning_warns_again_for_the_new_cast()
    {
        Start();
        Enable(Janus);
        Pick(Janus);
        Read(Janus, 10, 9);

        Read(Janus, 116, 115);
        Assert.Equal([Janus], _alerts.CancelledGlows); // the glow stops on the recast
        Read(Janus, 10, 9);

        Assert.Equal(2, _alerts.Banners.Count);
    }

    [Fact]
    public void A_recast_before_the_warning_gives_exactly_one_warning()
    {
        Start();
        Enable(Janus);

        Read(Janus, 14, 13, 60, 59, 10, 9);

        Assert.Single(_alerts.Banners);
    }

    [Fact]
    public void The_same_value_read_again_after_the_detectors_are_rebuilt_does_not_warn_twice()
    {
        Start();
        Enable(Janus);
        Read(Janus, 9);

        Publish(new DetectionPaused(Now));
        Read(Janus, 9, 8);

        Assert.Single(_alerts.Banners);
    }

    [Fact]
    public void A_reading_long_after_the_old_cast_ended_is_a_new_cast()
    {
        Start();
        Enable(Janus);
        Read(Janus, 9);

        _now += 60; // nothing seen for a minute
        Read(Janus, 8);

        Assert.Equal(2, _alerts.Banners.Count);
    }

    [Fact]
    public void Each_summon_has_its_own_warning_time_and_a_summon_that_is_off_is_silent()
    {
        Start();
        Enable(Janus);
        Find(Janus).WarnSeconds = 30;

        Read(Janus, 30);
        Read(SummonSettings.ErdaShowerId, 5);

        Assert.Equal(["Janus ending in 30s"], _alerts.Banners);
    }

    [Theory]
    [InlineData(-100, -30)]
    [InlineData(-5, -5)]
    [InlineData(500, 30)]
    public void The_warning_time_is_between_minus_30_and_30_seconds(int set, int kept)
    {
        Assert.Equal(kept, new Summon { WarnSeconds = set }.WarnSeconds);
    }

    [Fact]
    public void The_glow_is_on_the_picked_quickslot_for_at_most_10_seconds_by_default()
    {
        Start();
        Enable(Janus);
        Pick(Janus);

        Read(Janus, 10);

        Assert.Equal(FakeQuickslots.Box(Slot), Assert.Single(_alerts.Glows).Target);
        Assert.Equal([Janus], _alerts.GlowSkillIds);
        Assert.Equal([(TimeSpan?)TimeSpan.FromSeconds(10)], _alerts.GlowLengths);
    }

    [Fact]
    public void Warnings_under_5_seconds_and_after_the_end_are_counted_from_the_last_number()
    {
        Start();
        Enable(Janus);
        Find(Janus).WarnSeconds = 2;
        AddWarnings(Janus, -5);

        Read(Janus, 6, 5);
        Wait(2);
        Assert.Empty(_alerts.Banners);
        Wait(1);
        Wait(7);
        Wait(30);

        Assert.Equal(["Janus ending in 2s", "Janus ended 5s ago"], _alerts.Banners);
    }

    [Fact]
    public void A_buff_that_ends_with_its_icon_is_not_ended_while_the_icon_lingers_and_counts_from_when_it_goes()
    {
        Start();
        Enable(Janus);
        Find(Janus).EndsWithIcon = true;
        Find(Janus).WarnSeconds = 2;
        AddWarnings(Janus, 0, -5);

        Read(Janus, 6, 5);
        for (var i = 0; i < 30; i++)
        {
            Wait(1);
        }
        Assert.Equal(["Janus ending in 2s"], _alerts.Banners);

        Publish(new BuffDisappeared(Janus, Now));
        for (var i = 0; i < 10; i++)
        {
            Wait(1);
        }

        Assert.Equal(["Janus ending in 2s", "Janus has ended", "Janus ended 5s ago"], _alerts.Banners);
    }

    [Fact]
    public void It_repeats_at_the_interval_until_recast()
    {
        Start();
        Enable(Janus);
        Find(Janus).RepeatUntilRecast = true;
        Find(Janus).RepeatSeconds = 10;

        Read(Janus, 11, 10);
        for (var i = 0; i < 20; i++)
        {
            Wait(1);
        }
        Read(Janus, 116);
        Wait(20);

        Assert.Equal(["Janus ending in 10s", "Janus has ended", "Janus ended 10s ago"], _alerts.Banners);
    }

    [Fact]
    public void Repeats_stop_after_5_minutes()
    {
        Start();
        Enable(Janus);
        Find(Janus).RepeatUntilRecast = true;
        Read(Janus, 10);

        Wait(400);

        Assert.Single(_alerts.Banners);
    }

    [Fact]
    public void The_icon_showing_again_after_the_end_is_a_recast()
    {
        Start();
        Enable(Janus);
        Pick(Janus);
        Find(Janus).RepeatUntilRecast = true;
        Read(Janus, 10);

        Wait(12);
        Publish(new BuffAppeared(Janus, Now));
        _alerts.Banners.Clear();
        Wait(30);

        Assert.Empty(_alerts.Banners);
        Assert.Equal([Janus], _alerts.CancelledGlows);
    }

    [Theory]
    [InlineData("dismissed")]
    [InlineData("paused")]
    public void Nothing_is_counted_on_for_a_summon_that_was_dismissed_or_cannot_be_seen(string how)
    {
        Start();
        Enable(Janus);
        Find(Janus).WarnSeconds = -5;
        Read(Janus, 60);

        Publish(how == "paused" ? new DetectionPaused(Now) : new BuffDisappeared(Janus, Now));
        Wait(70);

        Assert.Empty(_alerts.Banners);
    }

    [Fact]
    public void A_glow_lasts_the_max_duration_unless_recast_first()
    {
        Start();
        Enable(Janus);
        Pick(Janus);
        Find(Janus).GlowSeconds = 8;

        Read(Janus, 10, 116);

        Assert.Equal([(TimeSpan?)TimeSpan.FromSeconds(8)], _alerts.GlowLengths);
        Assert.Equal([Janus], _alerts.CancelledGlows);
    }

    [Fact]
    public void Older_files_carry_the_at_most_or_the_set_time_over_as_the_max_duration()
    {
        T Load<T>(string json) => System.Text.Json.JsonSerializer.Deserialize<T>(json, SettingsJson.Options)!;

        Assert.Equal(12, Load<Summon>("""{ "glowTimed": false, "glowLimitSeconds": 12, "glowSeconds": 30 }""").GlowSeconds);
        Assert.Equal(30, Load<Summon>("""{ "glowTimed": true, "glowLimitSeconds": 12, "glowSeconds": 30 }""").GlowSeconds);
        Assert.Equal(Summon.DefaultGlowSeconds, Load<Summon>("{}").GlowSeconds);
        Assert.Equal(7.3, new Summon { GlowSeconds = 7.3000000001 }.GlowSeconds);
        var saved = System.Text.Json.JsonSerializer.Serialize(Load<Summon>("""{ "glowLimitSeconds": 12 }"""), SettingsJson.Options);
        Assert.DoesNotContain("glowLimitSeconds", saved, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("glowTimed", saved, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void A_summon_glow_has_its_own_strength_fade_and_speed_and_flashes_with_them()
    {
        Start();
        Enable(Janus);
        Pick(Janus);
        var summon = Find(Janus);
        summon.GlowIntensity = 0.4;
        summon.GlowStopFadeMilliseconds = 120;
        summon.GlowSpeedPercent = 150;
        summon.GlowPlayOnce = true;

        Read(Janus, 10, 116);

        var tuning = Assert.Single(_alerts.GlowTunings);
        Assert.True(tuning!.PlayOnce);
        Assert.Equal((0.4, 120, 150), (tuning!.Intensity, tuning.StopFadeMilliseconds, tuning.SpeedPercent));
    }

    [Fact]
    public void The_glow_options_are_off_until_a_slot_is_picked()
    {
        Start();
        Enable(Janus);
        Assert.False(Find(Janus).CanToggleGlow);
        Assert.False(Find(Janus).GlowOptionsOn);

        Pick(Janus);

        Assert.True(Find(Janus).CanToggleGlow);
        Assert.True(Find(Janus).GlowOptionsOn);
    }

    [Fact]
    public void Without_a_slot_or_with_the_glow_off_there_is_no_glow()
    {
        Start();
        Enable(Janus);
        Read(Janus, 10);
        Pick(Janus);
        Find(Janus).Glow = false;
        Read(Janus, 100, 10);

        Assert.Empty(_alerts.Glows);
        Assert.Equal(2, _alerts.Banners.Count);
    }

    [Theory]
    [InlineData("paused")]
    [InlineData("summon off")]
    [InlineData("glow off")]
    [InlineData("other slot")]
    [InlineData("calibration")]
    [InlineData("bar")]
    [InlineData("character")]
    [InlineData("stop")]
    public void The_glow_stops(string how)
    {
        Start();
        Enable(Janus);
        Pick(Janus);
        Read(Janus, 10);

        switch (how)
        {
            case "paused": Publish(new DetectionPaused(Now)); break;
            case "summon off": Enable(Janus, false); break;
            case "glow off": Find(Janus).Glow = false; break;
            case "other slot": Find(Janus).Slot = new QuickslotSlot(1, 1); break;
            case "calibration": _images.Clear(); break;
            case "bar": _quickslots.SetUp(12); break;
            case "character": _character.Switch("b"); break;
            case "stop": _module.Stop(); break;
        }

        Assert.Equal([Janus], _alerts.CancelledGlows);
    }

    [Fact]
    public void The_test_button_fires_the_alerts_with_the_usual_glow_length()
    {
        Start();
        Pick(Janus);

        _module.Test(Find(Janus));

        Assert.Single(_alerts.Banners);
        Assert.Equal([(TimeSpan?)null], _alerts.GlowLengths);
        Assert.Equal(1, _alerts.Sounds);
    }

    [Fact]
    public void Each_character_keeps_its_own_summons_and_the_numbers_are_never_reused()
    {
        Start();
        Enable(Janus);
        Find(Janus).WarnSeconds = 20;
        var first = _module.Settings.AddClassSummon("Spider")!;

        _character.Switch("b");
        Assert.False(Find(Janus).Enabled);
        Assert.Equal(Summon.DefaultWarnSeconds, Find(Janus).WarnSeconds);
        Assert.Equal(0, _module.Settings.ClassSummons);
        var second = _module.Settings.AddClassSummon()!;
        Assert.NotEqual(first.Id, second.Id);
        _module.Settings.RemoveSummon(second);
        Assert.NotEqual(second.Id, _module.Settings.AddClassSummon()!.Id);

        _character.Switch("a");
        Assert.True(Find(Janus).Enabled);
        Assert.Equal(20, Find(Janus).WarnSeconds);
        Assert.Equal("Spider", Find(first.Id).Name);
    }

    [Fact]
    public void Switching_character_lets_the_next_one_be_warned()
    {
        Start();
        Enable(Janus);
        Read(Janus, 9);
        _character.Switch("b");
        Enable(Janus);

        Read(Janus, 9);

        Assert.Equal(2, _alerts.Banners.Count);
    }

    [Fact]
    public void Renaming_a_character_does_not_warn_the_same_cast_twice()
    {
        Start();
        Enable(Janus);
        _character.Switch("a");
        Enable(Janus);
        Read(Janus, 9);

        _character.Touch();
        Read(Janus, 8);

        Assert.Single(_alerts.Banners);
    }

    [Fact]
    public void Settings_survive_a_restart()
    {
        Start();
        Enable(Janus);
        Pick(Janus);
        Find(Janus).GlowStyle = GlowStyle.Orbit;
        Find(Janus).GlowWhenReady = true;
        Find(Janus).Picture = SlotPicture.From(FakeTemplateImages.Solid(4, 4, 1, 2, 3));
        AddWarnings(Janus, 25);
        var spider = _module.Settings.AddClassSummon("Spider")!;

        var again = new SummonTimersModule();
        again.Initialize(Context());

        Assert.Equal([Janus, spider.Id], again.CountdownIconIds);
        var janus = again.Settings.Find(Janus)!;
        Assert.Equal((Slot, GlowStyle.Orbit), (janus.Slot!.Value, janus.GlowStyle!.Value));
        Assert.Equal([25, 10], janus.WarnTimes);
        Assert.True(janus.GlowWhenReady);
        Assert.Equal(4, Assert.Single(again.QuickslotWatches).Icon!.Width);
    }

    [Fact]
    public void Presets_keep_their_own_summons_and_survive_a_restart()
    {
        Start();
        Enable(Janus);
        Pick(Janus);
        Read(Janus, 10);

        Assert.True(_module.Settings.AddPreset());
        Assert.Equal([Janus], _alerts.CancelledGlows);
        Assert.Equal(Slot, Find(Janus).Slot);
        Find(Janus).Slot = new QuickslotSlot(1, 3);
        _module.Settings.AddClassSummon("Spider");
        _module.Settings.PresetName = "Bossing";

        var again = new SummonTimersModule();
        again.Initialize(Context());
        Assert.Equal("Bossing", again.Settings.PresetName);
        Assert.Equal(new QuickslotSlot(1, 3), again.Settings.Find(Janus)!.Slot);
        again.Settings.SelectPreset(0);
        Assert.Equal(Slot, again.Settings.Find(Janus)!.Slot);
        Assert.Equal(0, again.Settings.ClassSummons);
        again.Settings.SelectPreset(1);
        again.Settings.ClearPreset();
        Assert.False(again.Settings.Find(Janus)!.Enabled);
        Assert.Equal(0, again.Settings.ClassSummons);
        Assert.True(again.Settings.RemovePreset());
        Assert.True(again.Settings.Find(Janus)!.Enabled);
        Assert.False(again.Settings.RemovePreset());
    }

    [Fact]
    public void A_universal_summon_is_on_every_character_until_it_is_taken_off_or_deleted()
    {
        var first = new SummonSettings();
        var spider = first.AddClassSummon("Spider")!;
        first.AddClassSummon("Own");
        spider.Universal = true;
        spider.WarnSeconds = 25;

        var other = new SummonSettings { SharedSummons = first.SharedSummons };
        other.Replace([]);
        var theirs = other.Summons.Single(s => s.IsClassSummon);
        Assert.Equal(("Spider", 25, true), (theirs.Name, theirs.WarnSeconds, theirs.Universal));

        other.RemoveSummon(theirs);
        var back = new SummonSettings { SharedSummons = other.SharedSummons };
        back.Replace([.. first.Summons]);
        Assert.Equal(["Own"], back.Summons.Where(s => s.IsClassSummon).Select(s => s.Name));
    }

    [Fact]
    public void Built_in_summons_cannot_be_removed()
    {
        Assert.False(_module.Settings.RemoveSummon(Find(Janus)));
        Assert.Equal(3, _module.Settings.Summons.Count);
    }

    [Fact]
    public void Status_says_when_an_icon_needs_calibrating()
    {
        Start();
        Enable(Janus);
        Assert.True(Find(Janus).IsMissing);

        _images.Set(Janus, FakeTemplateImages.Solid(32, 32, 1, 2, 3));

        Assert.False(Find(Janus).IsMissing);
        Assert.Equal("Warns at 10 s", Find(Janus).Status);
    }

    [Fact]
    public void The_settings_page_builds_with_every_card_open()
    {
        ExceptionDispatchInfo? error = null;
        var thread = new Thread(() =>
        {
            try
            {
                var settings = new SummonSettings();
                settings.AddClassSummon("Spider");
                var view = new SummonSettingsView(settings, _ => { });
                view.Measure(new Size(500, 2000));
                view.Arrange(new Rect(0, 0, 500, 2000));
                view.UpdateLayout();
                Assert.IsAssignableFrom<UserControl>(view);
            }
            catch (Exception ex)
            {
                error = ExceptionDispatchInfo.Capture(ex);
            }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();
        error?.Throw();
    }

    [Fact]
    public void Warning_times_are_dots_on_one_timeline_that_can_be_added_and_removed_and_the_last_one_stays()
    {
        OnSta(() =>
        {
            var settings = new SummonSettings();
            var janus = settings.Summons[0];
            janus.AddWarning();
            janus.ExtraWarnings[0].Seconds = -5;
            var view = new SummonSettingsView(settings, _ => { });
            var timeline = Timeline(view);

            Assert.Equal([10, -5], timeline.Times);

            timeline.Select(10);
            timeline.Remove(10);

            Assert.Equal(-5, janus.WarnSeconds); // the extra one took its place
            Assert.Empty(janus.ExtraWarnings);
            Assert.Equal([-5], timeline.Times);
            timeline.Select(-5);
            Assert.False(timeline.CanRemove(-5)); // the last one stays
        });
    }

    [Fact]
    public void Glow_choices_show_only_once_a_slot_is_picked()
    {
        OnSta(() =>
        {
            var settings = new SummonSettings();
            var view = new SummonSettingsView(settings, _ => { });
            var host = (ContentControl)view.FindName("DetailHost");
            var options = (FrameworkElement)LogicalTreeHelper.FindLogicalNode((DependencyObject)host.Content, "GlowOptions");
            Assert.Equal(Visibility.Collapsed, options.Visibility);

            settings.Summons[0].Slot = Slot;
            view.Select(settings.Summons[0]);

            Assert.Equal(Visibility.Visible, options.Visibility);
        });
    }

    [Fact]
    public void Undo_puts_one_summon_or_every_summon_back()
    {
        OnSta(() =>
        {
            var settings = new SummonSettings();
            settings.AddClassSummon("Spider");
            var view = new SummonSettingsView(settings, _ => { });
            var janus = settings.Summons[0];
            var spider = settings.Summons.Single(x => x.Name == "Spider");

            janus.WarnSeconds = 25;
            janus.AddWarning();
            spider.Name = "Changed";
            view.Select(janus);
            view.UndoSelectedSummon();

            Assert.Equal((10, 0, "Changed"), (janus.WarnSeconds, janus.ExtraWarnings.Count, spider.Name));

            settings.RemoveSummon(spider);
            view.UndoChanges();

            Assert.Equal("Spider", settings.Summons[^1].Name);
        });
    }

    [Fact]
    public void A_summon_that_is_off_can_be_calibrated_and_the_button_says_whether_there_is_an_icon()
    {
        OnSta(() =>
        {
            var settings = new SummonSettings();
            var asked = new List<(string, bool)>();
            var view = new SummonSettingsView(settings, _ => { }, actions: new Calibrations(asked), iconIdOf: _ => "shared");
            var janus = settings.Summons[0];
            view.Measure(new Size(500, 2000));
            view.Arrange(new Rect(0, 0, 500, 2000));
            view.UpdateLayout();
            var host = (ContentControl)view.FindName("DetailHost");
            var button = (Button)LogicalTreeHelper.FindLogicalNode((DependencyObject)host.Content, "CalibrateSummonButton");

            Assert.False(janus.Enabled);
            Assert.True(button.IsEnabled);
            Assert.Equal("Calibrate Icon", button.Content);
            button.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));

            janus.Icon = FakeTemplateImages.Solid(32, 32, 1, 2, 3);
            view.Select(janus);
            Assert.Equal("Recalibrate Icon", button.Content);
            button.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));

            Assert.Equal([("shared", false), ("shared", true)], asked);
        });
    }

    private sealed class Calibrations(List<(string, bool)> asked) : IAppActions
    {
        public void Calibrate()
        {
        }

        public void Calibrate(string stepId, bool redraw) => asked.Add((stepId, redraw));

        public void EditLayout()
        {
        }
    }

    private static AlertTimeline Timeline(SummonSettingsView view)
    {
        var host = (ContentControl)view.FindName("DetailHost");
        var tags = (StackPanel)LogicalTreeHelper.FindLogicalNode((DependencyObject)host.Content, "WarningTags");
        return (AlertTimeline)tags.Children[0];
    }

    private static void OnSta(Action test)
    {
        ExceptionDispatchInfo? error = null;
        var thread = new Thread(() =>
        {
            try
            {
                test();
            }
            catch (Exception ex)
            {
                error = ExceptionDispatchInfo.Capture(ex);
            }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();
        error?.Throw();
    }

    private TimeSpan Now => TimeSpan.FromSeconds(100 + _now);

    private Summon Find(string id) => _module.Settings.Find(id)!;

    private void Enable(string id, bool on = true) => Find(id).Enabled = on;

    private void Pick(string id) => Find(id).Slot = Slot;

    /// <summary>Time passes with no reading.</summary>
    private void Wait(int seconds)
    {
        _now += seconds;
        _clock.Advance(Now - _clock.Now);
        _tick();
    }

    private sealed class NoTimer : IDisposable
    {
        public void Dispose()
        {
        }
    }

    private void AddWarnings(string id, params int[] seconds)
    {
        foreach (var value in seconds)
        {
            Find(id).AddWarning();
            Find(id).ExtraWarnings[^1].Seconds = value;
        }
    }

    /// <summary>One reading a second, as the detector publishes them.</summary>
    private void Read(string id, params int[] seconds)
    {
        foreach (var value in seconds)
        {
            _now += 1;
            Publish(new BuffTimerRead(id, TimeSpan.FromSeconds(value), Now));
        }
    }

    private void Start()
    {
        _module.Initialize(Context());
        _module.Start();
    }

    private TestContext Context() => new(_bus, _clock, _section, _images, _alerts, _quickslots, _character);

    private void Publish(IOverlayEvent evt)
    {
        _bus.Publish(evt);
        _dispatcher.RunPending();
    }

    private sealed class FakeCharacter : ICharacterData
    {
        private readonly Dictionary<string, InMemorySettingsSection> _sections = [];
        private string _active = "a";

        public string Id => _active;

        public string Name => _active;

        public ISettingsSection Settings =>
            _sections.TryGetValue(_active, out var section) ? section : _sections[_active] = new InMemorySettingsSection(_active);

        public event EventHandler? Changed;

        /// <summary>What a rename, or a change to another character, looks like to a module.</summary>
        public void Touch() => Changed?.Invoke(this, EventArgs.Empty);

        public void Switch(string name)
        {
            _active = name;
            Changed?.Invoke(this, EventArgs.Empty);
        }
    }

    private sealed class TestContext(
        IEventSubscriber events, IClock clock, ISettingsSection settings, ITemplateImages images, IAlertServices alerts,
        IQuickslots quickslots, ICharacterData character) : IModuleContext
    {
        public IEventSubscriber Events { get; } = events;

        public IClock Clock { get; } = clock;

        public ISettingsSection Settings { get; } = settings;

        public IAlertServices Alerts { get; } = alerts;

        public ITemplateImages TemplateImages { get; } = images;

        public IQuickslots Quickslots { get; } = quickslots;

        public ICharacterData? Character { get; } = character;
    }
}
