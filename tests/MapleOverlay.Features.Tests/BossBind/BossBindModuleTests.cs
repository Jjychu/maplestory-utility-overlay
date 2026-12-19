using System.Collections.ObjectModel;
using MapleOverlay.Core;
using MapleOverlay.Core.Alerts;
using MapleOverlay.Core.Events;
using MapleOverlay.Core.Settings;
using MapleOverlay.Features.BossBind;
using MapleOverlay.TestSupport;

namespace MapleOverlay.Features.Tests.BossBind;

public class BossBindModuleTests
{
    private readonly FakeClock _clock = new(TimeSpan.FromSeconds(100));
    private readonly ManualUiDispatcher _dispatcher = new();
    private readonly EventBus _bus;
    private readonly ManualTicker _ticker = new();
    private readonly FakeAlertServices _alerts = new();
    private readonly InMemorySettingsSection _section = new("boss-bind");
    private readonly BossBindSettings _settings = new();
    private readonly BossBindModule _module;

    public BossBindModuleTests()
    {
        _bus = new EventBus(_dispatcher);
        _module = new BossBindModule(_settings, () => _ticker);
    }

    [Fact]
    public void Asks_for_the_bind_icon_to_be_boxed_anywhere_and_needs_no_region()
    {
        var requirements = _module.CalibrationRequirements;

        Assert.Equal("boss-bind", _module.Id);
        Assert.Empty(requirements.Regions);
        var icon = Assert.Single(requirements.Icons);
        Assert.Equal(BossBindModule.IconId, icon.IconId);
        Assert.True(icon.Anywhere);
        Assert.False(icon.IsOptional);
    }

    [Fact]
    public void Alerts_once_at_each_early_warning_time_with_all_three_alerts()
    {
        Start(warn: [10, 3]);
        Bind(remaining: 20);

        _clock.AdvanceSeconds(9.9); // 10.1 s left by the estimate (the number read)
        Tick();
        Assert.Empty(_alerts.BossBindBanner.Banners);

        _clock.AdvanceSeconds(0.2);
        Tick();
        Tick();
        Assert.Equal(["Boss bind ending in 10s"], _alerts.BossBindBanner.Banners);
        Assert.Equal(1, _alerts.Sounds);
        Assert.Single(_alerts.Borders);

        _clock.AdvanceSeconds(7);
        Tick();
        Assert.Equal(["Boss bind ending in 10s", "Boss bind ending in 3s"], _alerts.BossBindBanner.Banners);
        Assert.Equal(2, _alerts.Sounds);
        Assert.Equal(2, _alerts.Borders.Count);
    }

    [Fact]
    public void Alerts_when_the_time_runs_out_and_not_again_when_the_icon_goes()
    {
        Start(warn: [3]);
        Bind(remaining: 5); // ends 5 s on

        _clock.AdvanceSeconds(5);
        Tick();
        Assert.Equal(["Boss bind ending in 3s"], _alerts.BossBindBanner.Banners);

        // The icon still shows (the game keeps it flashing after the bind ends): the end comes at the estimate plus its slack.
        _clock.AdvanceSeconds(0.4);
        Tick();
        Assert.Equal(["Boss bind ending in 3s", "Boss bind ended"], _alerts.BossBindBanner.Banners);

        Publish(new BossBindEnded(_clock.Now));
        Assert.Equal(2, _alerts.BossBindBanner.Banners.Count);
    }

    [Fact]
    public void The_number_going_before_the_end_does_not_alert_the_end_early()
    {
        // The last number (2) is read, then the number is gone while the icon flashes (its last second): nothing alerts the
        // end before the estimated end, at which it comes, though the icon is still showing.
        Start(warn: [3]);
        Bind(remaining: 2); // ends 2 s on
        _clock.AdvanceSeconds(1);
        Tick();
        Assert.Empty(_alerts.BossBindBanner.Banners); // 3 is past at the first read: skipped, not alerted late

        _clock.AdvanceSeconds(0.95); // the flash has started, 0.05 s before the end
        Tick();
        Assert.Empty(_alerts.BossBindBanner.Banners);
        _clock.AdvanceSeconds(0.2); // 0.15 s past the end, inside the slack
        Tick();
        Assert.Empty(_alerts.BossBindBanner.Banners);

        _clock.AdvanceSeconds(0.4); // 0.35 s past the estimated end, the icon still showing
        Tick();
        Assert.Equal(["Boss bind ended"], _alerts.BossBindBanner.Banners);

        _clock.AdvanceSeconds(1.5); // the icon goes later: no second alert
        Publish(new BossBindEnded(_clock.Now));
        Assert.Single(_alerts.BossBindBanner.Banners);
    }

    [Fact]
    public void The_icon_going_early_alerts_the_end_but_a_lost_bar_does_not()
    {
        Start(warn: []);
        Bind(remaining: 20);
        Publish(new BossBindEnded(_clock.Now));
        Assert.Equal(["Boss bind ended"], _alerts.BossBindBanner.Banners);

        Bind(remaining: 20);
        Publish(new BossBindEnded(_clock.Now, BarLost: true));
        Assert.Single(_alerts.BossBindBanner.Banners);
    }

    [Fact]
    public void The_end_can_be_left_out()
    {
        Start(warn: [3]);
        _settings.AlertAtEnd = false;
        Bind(remaining: 5);

        _clock.AdvanceSeconds(8);
        Tick();
        Publish(new BossBindEnded(_clock.Now));

        Assert.Equal(["Boss bind ending in 3s"], _alerts.BossBindBanner.Banners);
    }

    [Fact]
    public void A_warning_already_past_at_the_first_read_is_skipped_not_alerted_late()
    {
        Start(warn: [10, 3]);

        Bind(remaining: 5);
        Tick();
        Assert.Empty(_alerts.BossBindBanner.Banners);

        _clock.AdvanceSeconds(3.2);
        Tick();
        Assert.Equal(["Boss bind ending in 3s"], _alerts.BossBindBanner.Banners);
    }

    [Fact]
    public void A_later_read_corrects_the_end_time()
    {
        Start(warn: [3]);
        Bind(remaining: 10);

        _clock.AdvanceSeconds(3);
        Publish(new BossBindTimerRead(TimeSpan.FromSeconds(9), _clock.Now)); // the bind was refreshed to nearly its full length
        _clock.AdvanceSeconds(5);
        Tick();
        Assert.Empty(_alerts.BossBindBanner.Banners);

        _clock.AdvanceSeconds(2.1);
        Tick();
        Assert.Equal(["Boss bind ending in 3s"], _alerts.BossBindBanner.Banners);
    }

    [Fact]
    public void Each_alert_has_its_own_switch()
    {
        Start(warn: [3]);
        _settings.ShowBanner = false;
        _settings.ScreenGlow = false;
        Bind(remaining: 5);

        _clock.AdvanceSeconds(3.2);
        Tick();

        Assert.Empty(_alerts.BossBindBanner.Banners);
        Assert.Empty(_alerts.Borders);
        Assert.Equal(1, _alerts.Sounds);
    }

    [Fact]
    public void The_sound_and_glow_use_the_chosen_file_volume_and_colour()
    {
        Start(warn: [3]);
        _settings.SoundPath = "bind.wav";
        _settings.SoundVolume = 0.8;
        _settings.GlowColor = "#112233";
        Bind(remaining: 5);

        _clock.AdvanceSeconds(3.2);
        Tick();

        Assert.Equal(("bind.wav", 0.8), Assert.Single(_alerts.PlayedSounds));
        Assert.Equal("#112233", Assert.Single(_alerts.Borders).Color.ToHex());
    }

    [Fact]
    public void The_screen_glow_uses_the_chosen_pattern_motion_strength_max_duration_and_fade()
    {
        Start(warn: [3]);
        _settings.Pattern = ScreenGlowPattern.Vignette;
        _settings.Motion = ScreenGlowMotion.Heartbeat;
        _settings.Intensity = 0.4;
        _settings.Milliseconds = 4000;
        _settings.FadeMilliseconds = 0;
        _settings.MotionSpeed = 150;
        Bind(remaining: 5);

        _clock.AdvanceSeconds(3.2);
        Tick();

        var border = Assert.Single(_alerts.Borders);
        Assert.Equal((0.4, TimeSpan.FromSeconds(4)), (border.Intensity, border.Length));
        var look = Assert.Single(_alerts.BorderLooks);
        Assert.Equal((ScreenGlowPattern.Vignette, ScreenGlowMotion.Heartbeat, true, 1.5), (look.Pattern, look.Motion, look.NoFade, look.Speed));
    }

    [Fact]
    public void A_file_saved_before_the_screen_glow_options_keeps_its_colour_and_gets_the_shared_defaults()
    {
        var old = System.Text.Json.JsonSerializer.Deserialize<BossBindSettings>("{\"GlowColor\":\"#112233\",\"ScreenGlow\":true}")!;

        Assert.Equal("#112233", old.GlowColor);
        Assert.Equal((ScreenGlowPattern.Edges, ScreenGlowMotion.Steady, ScreenGlowLimits.DefaultIntensity, ScreenGlowLimits.DefaultMilliseconds),
            (old.Pattern, old.Motion, old.Intensity, old.Milliseconds));
    }

    [Fact]
    public void Copy_and_same_as_include_the_screen_glow_options()
    {
        var a = new BossBindSettings { Pattern = ScreenGlowPattern.Rain, Milliseconds = 3000 };
        var b = new BossBindSettings();
        Assert.False(b.SameAs(a));

        b.CopyFrom(a);

        Assert.True(b.SameAs(a));
    }

    [Fact]
    public void A_fight_ending_or_detection_pausing_forgets_the_bind()
    {
        Start(warn: [3]);
        Bind(remaining: 5);
        Publish(new BossFightEnded(_clock.Now));
        _clock.AdvanceSeconds(10);
        Tick();
        Publish(new BossBindEnded(_clock.Now));

        Assert.Empty(_alerts.BossBindBanner.Banners);
        Assert.False(_module.BindShowing);
    }

    [Fact]
    public void Stopped_it_alerts_nothing()
    {
        Start(warn: [3]);
        Bind(remaining: 5);
        _module.Stop();

        Publish(new BossBindEnded(_clock.Now));

        Assert.Empty(_alerts.BossBindBanner.Banners);
        Assert.False(_ticker.IsRunning);
    }

    [Fact]
    public void Test_shows_the_alerts_that_are_on()
    {
        Start(warn: [3]);
        _settings.PlaySound = false;

        _module.Test();

        Assert.Single(_alerts.BossBindBanner.Banners);
        Assert.Single(_alerts.Borders);
        Assert.Equal(0, _alerts.Sounds);
    }

    [Fact]
    public void The_countdown_is_off_by_default_and_saved_with_the_settings()
    {
        var fresh = new BossBindSettings();
        Assert.Equal(0, fresh.CountdownSeconds);
        Assert.False(fresh.TickSound);

        var a = new BossBindSettings { CountdownSeconds = 99, TickSound = true, TickSoundPath = " t.wav ", TickSoundVolume = 0.8 };
        Assert.Equal(BossBindSettings.MaxCountdownSeconds, a.CountdownSeconds);
        var b = new BossBindSettings();
        Assert.False(b.SameAs(a));
        b.CopyFrom(a);
        Assert.True(b.SameAs(a));
        Assert.Equal("t.wav", b.TickSoundOptions.SoundPath);
        Assert.True(b.TickSoundOptions.IsTick);
    }

    [Fact]
    public void The_countdown_shows_each_second_once_and_the_warning_inside_it_adds_no_banner_of_its_own()
    {
        Start(warn: [3], countdown: 5, tick: true);
        Bind(remaining: 20);

        _clock.AdvanceSeconds(14.5); // 5.5 s left: not yet
        Tick();
        Assert.Empty(_alerts.BossBindBanner.Banners);

        _clock.AdvanceSeconds(0.6); // 4.9 s left: "5"
        Tick();
        Tick();
        Assert.Equal(["Boss bind ending in 5s"], _alerts.BossBindBanner.Banners);

        _clock.AdvanceSeconds(1); // 3.9 s: "4"
        Tick();
        _clock.AdvanceSeconds(1); // 2.9 s: "3", and the warning at 3 (a sound and glow, no second banner)
        Tick();
        Assert.Equal(["Boss bind ending in 5s", "Boss bind ending in 4s", "Boss bind ending in 3s"], _alerts.BossBindBanner.Banners);
        Assert.Equal(3, _alerts.PlayedSounds.Count(played => played.File == "tick.wav"));
        Assert.Single(_alerts.Borders);

        _clock.AdvanceSeconds(1);
        Tick();
        _clock.AdvanceSeconds(1);
        Tick();
        Assert.Equal(
            ["Boss bind ending in 5s", "Boss bind ending in 4s", "Boss bind ending in 3s", "Boss bind ending in 2s", "Boss bind ending in 1s"],
            _alerts.BossBindBanner.Banners);
    }

    [Fact]
    public void The_countdown_starts_at_the_time_left_when_the_bind_is_first_read_with_less_than_it_and_has_no_ticks_when_off()
    {
        Start(warn: [], countdown: 10, tick: false);
        Bind(remaining: 3);
        Tick();

        Assert.Equal(["Boss bind ending in 3s"], _alerts.BossBindBanner.Banners);
        Assert.Equal(0, _alerts.Sounds);
    }

    [Fact]
    public void Without_a_countdown_nothing_counts_and_a_warning_shows_its_banner()
    {
        Start(warn: [3]);
        Bind(remaining: 5);
        _clock.AdvanceSeconds(2.5);
        Tick();
        Tick();

        Assert.Equal(["Boss bind ending in 3s"], _alerts.BossBindBanner.Banners);
    }

    [Fact]
    public void Settings_default_to_a_3_second_warning_with_every_alert_on_and_save_globally()
    {
        var fresh = new BossBindSettings();
        Assert.Equal([3], fresh.WarnSeconds);
        Assert.True(fresh.ShowBanner && fresh.PlaySound && fresh.ScreenGlow && fresh.AlertAtEnd);

        Start(warn: [3]);
        _settings.AddWarning(8);

        var saved = _section.Get<BossBindSettings>();
        Assert.Equal([8, 3], saved.WarnSeconds);
    }

    [Fact]
    public void Times_are_kept_sorted_in_range_and_at_most_four()
    {
        var settings = new BossBindSettings { WarnSeconds = new ObservableCollection<int>([2, 0, 99, 5, 5, 30, 1, 4]) };

        Assert.Equal([30, 5, 4, 2], settings.WarnSeconds);
        Assert.False(settings.AddWarning(10));
        Assert.True(settings.RemoveWarning(5));
        Assert.True(settings.AddWarning(10));
        Assert.False(settings.AddWarning(10));
        Assert.Equal([30, 10, 4, 2], settings.WarnSeconds);
    }

    [Fact]
    public void A_bad_colour_loads_as_the_default()
    {
        var settings = new BossBindSettings { GlowColor = "nope" };

        Assert.Equal(BossBindSettings.DefaultGlowColor, settings.GlowColor);
    }

    private void Start(int[] warn, int countdown = 0, bool tick = false)
    {
        var section = new InMemorySettingsSection("boss-bind");
        section.Set(new BossBindSettings
        {
            WarnSeconds = new ObservableCollection<int>(warn), CountdownSeconds = countdown, TickSound = tick, TickSoundPath = "tick.wav",
            EndDelayMilliseconds = 300, // the tests below are timed for a 0.3 s delay; the default is tested on its own
        });
        _module.Initialize(new TestContext(_bus, _clock, _section.Seed(section.Get<BossBindSettings>()), _alerts));
        _module.Start();
    }

    // A bind showing with this much time read on its icon, now.
    [Fact]
    public void A_bind_extended_while_counting_down_alerts_again()
    {
        Start(warn: [3]);
        Bind(remaining: 5);
        _clock.AdvanceSeconds(2);
        Publish(new BossBindTimerRead(TimeSpan.FromSeconds(3), _clock.Now)); // the number follows the clock: same bind
        Assert.Equal(["Boss bind ending in 3s"], _alerts.BossBindBanner.Banners);

        // Bound again with the icon still up: the number jumps to 10.
        _clock.AdvanceSeconds(1);
        Publish(new BossBindTimerRead(TimeSpan.FromSeconds(10), _clock.Now));
        Tick();
        Assert.Single(_alerts.BossBindBanner.Banners);

        _clock.AdvanceSeconds(7);
        Publish(new BossBindTimerRead(TimeSpan.FromSeconds(3), _clock.Now));
        Assert.Equal(["Boss bind ending in 3s", "Boss bind ending in 3s"], _alerts.BossBindBanner.Banners);

        _clock.AdvanceSeconds(3.4);
        Tick();
        Assert.Equal(3, _alerts.BossBindBanner.Banners.Count);
        Assert.Equal("Boss bind ended", _alerts.BossBindBanner.Banners[^1]);
    }

    [Fact]
    public void A_bind_extended_after_its_end_alert_alerts_the_new_end()
    {
        Start(warn: []);
        Bind(remaining: 2);
        _clock.AdvanceSeconds(2.4);
        Tick();
        Assert.Equal(["Boss bind ended"], _alerts.BossBindBanner.Banners); // the icon still shows (it lingers)

        Publish(new BossBindTimerRead(TimeSpan.FromSeconds(8), _clock.Now));
        _clock.AdvanceSeconds(8.4);
        Tick();
        Assert.Equal(["Boss bind ended", "Boss bind ended"], _alerts.BossBindBanner.Banners);
    }

    [Fact]
    public void The_end_delay_starts_at_0_7_s_stays_in_range_and_in_steps_of_50_ms()
    {
        var settings = new BossBindSettings();
        Assert.Equal(700, settings.EndDelayMilliseconds);
        Assert.Equal(700, BossBindSettings.DefaultEndDelayMilliseconds);

        settings.EndDelayMilliseconds = 5000;
        Assert.Equal(BossBindSettings.MaxEndDelayMilliseconds, settings.EndDelayMilliseconds);
        settings.EndDelayMilliseconds = -20;
        Assert.Equal(0, settings.EndDelayMilliseconds);
        settings.EndDelayMilliseconds = 130;
        Assert.Equal(150, settings.EndDelayMilliseconds);
    }

    [Fact]
    public void The_end_delay_is_copied_compared_and_saved()
    {
        var a = new BossBindSettings { EndDelayMilliseconds = 600 };
        var b = new BossBindSettings();
        Assert.False(b.SameAs(a));
        b.CopyFrom(a);
        Assert.Equal(600, b.EndDelayMilliseconds);
        Assert.True(b.SameAs(a));

        var json = System.Text.Json.JsonSerializer.Serialize(a);
        Assert.Equal(600, System.Text.Json.JsonSerializer.Deserialize<BossBindSettings>(json)!.EndDelayMilliseconds);
        Assert.Equal(700, System.Text.Json.JsonSerializer.Deserialize<BossBindSettings>("{}")!.EndDelayMilliseconds);
    }

    [Theory]
    [InlineData(0, 2.05)]
    [InlineData(700, 2.75)]
    [InlineData(1000, 3.05)]
    public void The_end_alert_comes_the_set_delay_after_the_estimated_end(int delayMilliseconds, double seconds)
    {
        Start(warn: []);
        _settings.EndDelayMilliseconds = delayMilliseconds;
        Bind(remaining: 2); // ends 2 s on

        _clock.AdvanceSeconds(seconds - 0.1);
        Tick();
        Assert.Empty(_alerts.BossBindBanner.Banners);

        _clock.AdvanceSeconds(0.15);
        Tick();
        Assert.Equal(["Boss bind ended"], _alerts.BossBindBanner.Banners);
    }

    private void Bind(int remaining)
    {
        Publish(new BossBindAppeared(_clock.Now));
        Publish(new BossBindTimerRead(TimeSpan.FromSeconds(remaining), _clock.Now));
    }

    private void Publish(IOverlayEvent evt)
    {
        _bus.Publish(evt);
        _dispatcher.RunPending();
    }

    private void Tick() => _ticker.Fire();

    private sealed class TestContext(IEventSubscriber events, IClock clock, ISettingsSection settings, FakeAlertServices alerts) : IModuleContext
    {
        public IEventSubscriber Events { get; } = events;

        public IClock Clock { get; } = clock;

        public ISettingsSection Settings { get; } = settings;

        public IAlertServices Alerts { get; } = alerts;

        public ITemplateImages TemplateImages { get; } = new FakeTemplateImages();
    }

    private sealed class ManualTicker : IBindTicker
    {
        private Action? _onTick;

        public bool IsRunning => _onTick is not null;

        public IDisposable Start(Action onTick)
        {
            _onTick = onTick;
            return new Stopper(this);
        }

        public void Fire() => _onTick?.Invoke();

        private sealed class Stopper(ManualTicker owner) : IDisposable
        {
            public void Dispose() => owner._onTick = null;
        }
    }
}

internal static class SectionExtensions
{
    public static InMemorySettingsSection Seed(this InMemorySettingsSection section, BossBindSettings settings)
    {
        section.Set(settings);
        return section;
    }
}
