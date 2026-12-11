using System.Runtime.ExceptionServices;
using System.Windows;
using MapleOverlay.Core;
using MapleOverlay.Core.Alerts;
using MapleOverlay.Core.Calibration;
using MapleOverlay.Core.Events;
using MapleOverlay.Core.Settings;
using MapleOverlay.Features.Fatal;
using MapleOverlay.TestSupport;

namespace MapleOverlay.Features.Tests.Fatal;

public class FatalModuleTests
{
    private readonly FakeClock _clock = new(TimeSpan.FromSeconds(100));
    private readonly ManualUiDispatcher _dispatcher = new();
    private readonly EventBus _bus;
    private readonly ManualTicker _ticker = new();
    private readonly CountingSound _sound = new();
    private readonly FatalSettings _settings = new();
    private readonly InMemorySettingsSection _section = new("fatal");
    private readonly FakeTemplateImages _images = new();
    private readonly FatalModule _module;

    public FatalModuleTests()
    {
        _bus = new EventBus(_dispatcher);
        _module = new FatalModule(_settings, () => _ticker, _sound);
    }

    [Fact]
    public void Declares_buff_bar_optional_favorites_and_the_fatal_icon()
    {
        var requirements = _module.CalibrationRequirements;

        Assert.Equal("fatal", _module.Id);
        Assert.Contains(requirements.Regions, r => r.RegionId == KnownRegions.BuffBar && !r.IsOptional);
        Assert.Contains(requirements.Regions, r => r.RegionId == KnownRegions.BuffFavorites && r.IsOptional);
        var icon = Assert.Single(requirements.Icons);
        Assert.Equal(FatalModule.FatalIconId, icon.IconId);
        Assert.Equal(new[] { KnownRegions.BuffBar, KnownRegions.BuffFavorites }, icon.SearchRegionIds);
    }

    [Fact]
    public void Start_before_initialize_throws()
    {
        Assert.Throws<InvalidOperationException>(_module.Start);
    }

    [Fact]
    public void Hidden_until_fatal_appears()
    {
        StartModule(FatalDisplayMode.HideWhenStopped);

        Tick();

        Assert.False(_module.Widget.IsVisible);
    }

    [Fact]
    public void Shows_a_30_second_countdown_when_fatal_appears()
    {
        StartModule(FatalDisplayMode.HideWhenStopped);

        Publish(new BuffAppeared(FatalModule.FatalIconId, _clock.Now));

        Assert.True(_module.Widget.IsVisible);
        Assert.Equal(30, _module.Widget.SecondsRemaining);
        Assert.Equal("30", _module.Widget.CountdownText);

        _clock.AdvanceSeconds(8);
        Publish(new BuffDisappeared(FatalModule.FatalIconId, _clock.Now));
        _clock.AdvanceSeconds(2.5);
        Tick();
        Assert.Equal(20, _module.Widget.SecondsRemaining);

        _clock.AdvanceSeconds(19.5);
        Tick();
        Assert.Equal(0, _module.Widget.SecondsRemaining);
    }

    [Fact]
    public void Darkens_from_the_bottom_up_over_the_countdown_and_resets_on_a_new_trigger()
    {
        StartModule(FatalDisplayMode.HideWhenStopped);
        var size = _module.Widget.Size;

        Publish(new BuffAppeared(FatalModule.FatalIconId, _clock.Now));
        Assert.Equal(0, _module.Widget.DarkFraction);
        Assert.Equal(0, _module.Widget.DarkHeight);

        _clock.AdvanceSeconds(15);
        Tick();
        Assert.Equal(0.5, _module.Widget.DarkFraction, 3);
        Assert.Equal(size / 2, _module.Widget.DarkHeight, 3);

        _clock.AdvanceSeconds(7.5);
        Tick();
        Assert.Equal(0.75, _module.Widget.DarkFraction, 3);

        Publish(new BuffAppeared(FatalModule.FatalIconId, _clock.Now));
        Assert.Equal(0, _module.Widget.DarkFraction);
        Publish(new BuffDisappeared(FatalModule.FatalIconId, _clock.Now));

        _clock.AdvanceSeconds(30);
        Tick();
        Assert.Equal(1, _module.Widget.DarkFraction, 3);
        Assert.Equal(size, _module.Widget.DarkHeight, 3);
    }

    [Fact]
    public void Default_display_mode_is_always_on_and_old_settings_files_load_with_it()
    {
        Assert.Equal(FatalDisplayMode.AlwaysOn, new FatalSettings().DisplayMode);
        var section = new InMemorySettingsSection("fatal");
        section.Set(new FatalSettings { IconSize = 80 });
        Assert.Equal(FatalDisplayMode.AlwaysOn, section.Get<FatalSettings>().DisplayMode);
        section.Set(new FatalSettings { DisplayMode = FatalDisplayMode.BossFightsOnly });
        Assert.Equal(FatalDisplayMode.BossFightsOnly, section.Get<FatalSettings>().DisplayMode);
    }

    [Fact]
    public void Always_on_shows_the_dark_icon_without_digits_before_the_first_trigger()
    {
        StartModule();

        Assert.True(_module.Widget.IsVisible);
        Assert.False(_module.Widget.ShowDigits);
        Assert.Equal(1, _module.Widget.DarkFraction);
    }

    [Fact]
    public void Always_on_stays_after_the_countdown_runs_out_and_restarts_on_a_new_trigger()
    {
        StartModule();
        Publish(new BuffAppeared(FatalModule.FatalIconId, _clock.Now));
        Assert.True(_module.Widget.ShowDigits);
        Publish(new BuffDisappeared(FatalModule.FatalIconId, _clock.Now));

        _clock.AdvanceSeconds(30);
        Tick();
        Assert.True(_module.Widget.IsVisible);
        Assert.Equal(0, _module.Widget.SecondsRemaining);

        _clock.AdvanceSeconds(FatalTracker.MissedTriggerGrace.TotalSeconds + 1);
        Tick();
        Assert.True(_module.Widget.IsVisible);
        Assert.False(_module.Widget.ShowDigits);
        Assert.Equal(1, _module.Widget.DarkFraction);

        Publish(new BuffAppeared(FatalModule.FatalIconId, _clock.Now));
        Assert.True(_module.Widget.ShowDigits);
        Assert.Equal(30, _module.Widget.SecondsRemaining);
        Assert.Equal(0, _module.Widget.DarkFraction);
    }

    [Fact]
    public void Hide_when_stopped_hides_after_the_grace_period()
    {
        StartModule(FatalDisplayMode.HideWhenStopped);
        Assert.False(_module.Widget.IsVisible);
        Publish(new BuffAppeared(FatalModule.FatalIconId, _clock.Now));
        Publish(new BuffDisappeared(FatalModule.FatalIconId, _clock.Now));

        _clock.AdvanceSeconds(30);
        Tick();
        Assert.True(_module.Widget.IsVisible);

        _clock.AdvanceSeconds(FatalTracker.MissedTriggerGrace.TotalSeconds + 1);
        Tick();
        Assert.False(_module.Widget.IsVisible);
    }

    [Fact]
    public void Boss_fights_only_is_hidden_outside_a_fight_even_while_counting()
    {
        StartModule(FatalDisplayMode.BossFightsOnly);
        Assert.False(_module.Widget.IsVisible);

        Publish(new BuffAppeared(FatalModule.FatalIconId, _clock.Now));
        Assert.False(_module.Widget.IsVisible);
    }

    [Fact]
    public void Boss_fights_only_shows_while_a_fight_is_in_progress_and_hides_when_it_ends()
    {
        StartModule(FatalDisplayMode.BossFightsOnly);

        Publish(new BossFightStarted(_clock.Now));
        Assert.True(_module.Widget.IsVisible);
        Assert.False(_module.Widget.ShowDigits); // no trigger yet: dark, no digits

        Publish(new BuffAppeared(FatalModule.FatalIconId, _clock.Now));
        Publish(new BuffDisappeared(FatalModule.FatalIconId, _clock.Now));
        _clock.AdvanceSeconds(10);
        Tick();
        Assert.True(_module.Widget.ShowDigits);
        Assert.Equal(20, _module.Widget.SecondsRemaining);

        // The fight ends while visible: gone, even though a countdown is running.
        Publish(new BossFightEnded(_clock.Now));
        Assert.False(_module.Widget.IsVisible);

        // Fight starts again: back, countdown not restarted.
        Publish(new BossFightStarted(_clock.Now));
        Assert.True(_module.Widget.IsVisible);
        Assert.Equal(20, _module.Widget.SecondsRemaining);
    }

    [Fact]
    public void Boss_fight_events_do_not_hide_always_on_or_show_hide_when_stopped()
    {
        StartModule();
        Publish(new BossFightStarted(_clock.Now));
        Publish(new BossFightEnded(_clock.Now));
        Assert.True(_module.Widget.IsVisible);

        _module.Stop();
        var legacy = new FatalModule(new FatalSettings(), () => new ManualTicker(), new CountingSound());
        var section = new InMemorySettingsSection("fatal");
        section.Set(new FatalSettings { DisplayMode = FatalDisplayMode.HideWhenStopped });
        legacy.Initialize(new TestContext(_bus, _clock, section));
        legacy.Start();
        Publish(new BossFightStarted(_clock.Now));
        Assert.False(legacy.Widget.IsVisible);
    }

    [Fact]
    public void Changing_the_display_mode_takes_effect_at_once()
    {
        StartModule();
        Assert.True(_module.Widget.IsVisible);

        _settings.DisplayMode = FatalDisplayMode.HideWhenStopped;
        Assert.False(_module.Widget.IsVisible);

        _settings.DisplayMode = FatalDisplayMode.AlwaysOn;
        Assert.True(_module.Widget.IsVisible);
    }

    [Fact]
    public void Shows_the_placeholder_until_a_fatal_template_exists()
    {
        StartModule(FatalDisplayMode.AlwaysOn);

        Assert.False(_module.Widget.HasIcon);
        Assert.Null(_module.Widget.Icon);
    }

    [Fact]
    public void Uses_the_players_fatal_template_as_the_icon()
    {
        _images.Set(FatalModule.FatalIconId, FakeTemplateImages.Solid(4, 3, 10, 20, 30));

        StartModule(FatalDisplayMode.AlwaysOn);

        Assert.True(_module.Widget.HasIcon);
        var icon = Assert.IsAssignableFrom<System.Windows.Media.Imaging.BitmapSource>(_module.Widget.Icon);
        Assert.Equal(4, icon.PixelWidth);
        Assert.Equal(3, icon.PixelHeight);
    }

    [Fact]
    public void Ignores_other_templates()
    {
        _images.Set("something-else", FakeTemplateImages.Solid(4, 4, 1, 2, 3));

        StartModule(FatalDisplayMode.AlwaysOn);

        Assert.False(_module.Widget.HasIcon);
    }

    [Fact]
    public void Updates_the_icon_when_the_profile_changes_without_restarting_the_countdown()
    {
        StartModule(FatalDisplayMode.HideWhenStopped);
        Publish(new BuffAppeared(FatalModule.FatalIconId, _clock.Now));
        _clock.AdvanceSeconds(10);
        Tick();
        Assert.False(_module.Widget.HasIcon);

        _images.Set(FatalModule.FatalIconId, FakeTemplateImages.Solid(8, 8, 1, 2, 3));

        Assert.True(_module.Widget.HasIcon);
        Assert.Equal(20, _module.Widget.SecondsRemaining);
        Assert.Equal(10.0 / 30, _module.Widget.DarkFraction, 3);

        _images.Clear();
        Assert.False(_module.Widget.HasIcon);
        Assert.Equal(20, _module.Widget.SecondsRemaining);
    }

    [Fact]
    public void Stops_listening_for_profile_changes_when_stopped()
    {
        StartModule(FatalDisplayMode.HideWhenStopped);
        _module.Stop();

        _images.Set(FatalModule.FatalIconId, FakeTemplateImages.Solid(4, 4, 1, 2, 3));

        Assert.False(_module.Widget.HasIcon);
    }

    [Fact]
    public void Times_the_countdown_from_the_event_timestamp()
    {
        StartModule(FatalDisplayMode.HideWhenStopped);
        var seenAt = _clock.Now;
        _clock.AdvanceSeconds(2); // event delivered late

        Publish(new BuffAppeared(FatalModule.FatalIconId, seenAt));

        Assert.Equal(28, _module.Widget.SecondsRemaining);
    }

    [Fact]
    public void Ignores_other_buffs()
    {
        StartModule(FatalDisplayMode.HideWhenStopped);

        Publish(new BuffAppeared("some-other-buff", _clock.Now));

        Assert.False(_module.Widget.IsVisible);
    }

    [Fact]
    public void Each_new_trigger_resets_the_countdown()
    {
        StartModule(FatalDisplayMode.HideWhenStopped);
        Publish(new BuffAppeared(FatalModule.FatalIconId, _clock.Now));
        _clock.AdvanceSeconds(8);
        Publish(new BuffDisappeared(FatalModule.FatalIconId, _clock.Now));
        _clock.AdvanceSeconds(22);
        Tick();
        Assert.Equal(0, _module.Widget.SecondsRemaining);

        _clock.AdvanceSeconds(0.3);
        Publish(new BuffAppeared(FatalModule.FatalIconId, _clock.Now));

        Assert.True(_module.Widget.IsVisible);
        Assert.Equal(30, _module.Widget.SecondsRemaining);
    }

    [Fact]
    public void Stays_visible_between_triggers_while_the_buff_is_gone()
    {
        StartModule(FatalDisplayMode.HideWhenStopped);
        Publish(new BuffAppeared(FatalModule.FatalIconId, _clock.Now));
        _clock.AdvanceSeconds(8);

        Publish(new BuffDisappeared(FatalModule.FatalIconId, _clock.Now));

        Assert.True(_module.Widget.IsVisible);
        Assert.Equal(22, _module.Widget.SecondsRemaining);
    }

    [Fact]
    public void Hides_when_fatal_stops_showing_up()
    {
        StartModule(FatalDisplayMode.HideWhenStopped);
        Publish(new BuffAppeared(FatalModule.FatalIconId, _clock.Now));
        _clock.AdvanceSeconds(8);
        Publish(new BuffDisappeared(FatalModule.FatalIconId, _clock.Now));

        _clock.AdvanceSeconds(22);
        Tick();
        Assert.True(_module.Widget.IsVisible);

        _clock.Advance(FatalTracker.MissedTriggerGrace);
        Tick();
        Assert.False(_module.Widget.IsVisible);
    }

    [Fact]
    public void Plays_the_sound_once_at_zero_only_when_enabled()
    {
        StartModule(FatalDisplayMode.HideWhenStopped);
        _settings.PlaySoundAtZero = true;
        Publish(new BuffAppeared(FatalModule.FatalIconId, _clock.Now));
        _clock.AdvanceSeconds(8);
        Publish(new BuffDisappeared(FatalModule.FatalIconId, _clock.Now));

        _clock.AdvanceSeconds(21.9);
        Tick();
        Assert.Equal(0, _sound.Plays);

        _clock.AdvanceSeconds(0.1);
        Tick();
        Tick();
        _clock.AdvanceSeconds(0.1);
        Tick();
        Assert.Equal(1, _sound.Plays);

        _settings.PlaySoundAtZero = false;
        Publish(new BuffAppeared(FatalModule.FatalIconId, _clock.Now));
        _clock.AdvanceSeconds(30);
        Tick();
        Assert.Equal(1, _sound.Plays);
    }

    [Fact]
    public void Disabling_hides_the_widget_and_ignores_events()
    {
        StartModule(FatalDisplayMode.HideWhenStopped);
        Publish(new BuffAppeared(FatalModule.FatalIconId, _clock.Now));

        _settings.Enabled = false;
        Assert.False(_module.Widget.IsVisible);

        Publish(new BuffAppeared(FatalModule.FatalIconId, _clock.Now));
        Tick();
        Assert.False(_module.Widget.IsVisible);

        _settings.Enabled = true;
        Publish(new BuffAppeared(FatalModule.FatalIconId, _clock.Now));
        Assert.True(_module.Widget.IsVisible);
    }

    [Fact]
    public void Icon_size_follows_the_setting_and_is_clamped()
    {
        StartModule(FatalDisplayMode.HideWhenStopped);

        _settings.IconSize = 64;
        Assert.Equal(64, _module.Widget.Size);

        _settings.IconSize = 1000;
        Assert.Equal(FatalSettings.MaxIconSize, _module.Widget.Size);

        _settings.IconSize = 1;
        Assert.Equal(FatalSettings.MinIconSize, _module.Widget.Size);
    }

    [Fact]
    public void Stop_hides_the_widget_unsubscribes_and_stops_the_ticker()
    {
        StartModule(FatalDisplayMode.HideWhenStopped);
        Publish(new BuffAppeared(FatalModule.FatalIconId, _clock.Now));

        _module.Stop();

        Assert.False(_module.IsRunning);
        Assert.False(_module.Widget.IsVisible);
        Assert.False(_ticker.IsRunning);

        Publish(new BuffAppeared(FatalModule.FatalIconId, _clock.Now));
        Assert.False(_module.Widget.IsVisible);

        _settings.IconSize = 100;
        Assert.NotEqual(100, _module.Widget.Size);
    }

    [Fact]
    public void Can_restart_after_stop()
    {
        StartModule(FatalDisplayMode.HideWhenStopped);
        _module.Stop();

        _module.Start();
        Publish(new BuffAppeared(FatalModule.FatalIconId, _clock.Now));

        Assert.True(_module.Widget.IsVisible);
        Assert.True(_ticker.IsRunning);
    }

    [Fact]
    public void Creates_its_widget_and_settings_view()
    {
        RunOnSta(() =>
        {
            var widget = Assert.IsType<FatalWidget>(_module.CreateWidget());
            Assert.Same(_module.Widget, widget.DataContext);
            Assert.False(widget.IsHitTestVisible);
            FlushBindings();
            Assert.Equal(Visibility.Collapsed, widget.Visibility);

            StartModule(FatalDisplayMode.HideWhenStopped);
            Publish(new BuffAppeared(FatalModule.FatalIconId, _clock.Now));
            FlushBindings();
            Assert.Equal(Visibility.Visible, widget.Visibility);

            var view = Assert.IsType<FatalSettingsView>(_module.CreateSettingsView());
            Assert.Same(_module.Settings, view.DataContext);
        });
    }

    [Fact]
    public void Default_constructor_starts_and_stops()
    {
        var module = new FatalModule();
        module.Initialize(new TestContext(_bus, _clock, new InMemorySettingsSection("fatal")));

        module.Start();
        module.Stop();

        Assert.True(module.Settings.Enabled);
        Assert.False(module.Settings.PlaySoundAtZero);
    }

    [Fact]
    public void Settings_round_trip_through_the_settings_section()
    {
        var section = new InMemorySettingsSection("fatal");
        section.Set(new FatalSettings { Enabled = false, IconSize = 72, PlaySoundAtZero = true });

        var loaded = section.Get<FatalSettings>();

        Assert.False(loaded.Enabled);
        Assert.Equal(72, loaded.IconSize);
        Assert.True(loaded.PlaySoundAtZero);
    }

    [Fact]
    public void Empty_section_gives_default_settings()
    {
        StartModule();

        Assert.True(_settings.Enabled);
        Assert.Equal(FatalSettings.DefaultIconSize, _settings.IconSize);
        Assert.False(_settings.PlaySoundAtZero);
        Assert.Equal(0, _section.SaveCount);
    }

    [Fact]
    public void Saved_settings_are_applied_on_start()
    {
        _section.Set(new FatalSettings { IconSize = 80, PlaySoundAtZero = true });
        var savesBefore = _section.SaveCount;

        StartModule();

        Assert.Same(_settings, _module.Settings);
        Assert.Equal(80, _settings.IconSize);
        Assert.True(_settings.PlaySoundAtZero);
        Assert.Equal(80, _module.Widget.Size);
        Assert.Equal(savesBefore, _section.SaveCount); // loading doesn't write the file back

        Publish(new BuffAppeared(FatalModule.FatalIconId, _clock.Now));
        _clock.AdvanceSeconds(30);
        Tick();
        Assert.Equal(1, _sound.Plays);
    }

    [Fact]
    public void Saved_disabled_setting_keeps_the_widget_hidden()
    {
        _section.Set(new FatalSettings { Enabled = false });

        StartModule();
        Publish(new BuffAppeared(FatalModule.FatalIconId, _clock.Now));

        Assert.False(_module.Widget.IsVisible);
    }

    [Fact]
    public void Changes_from_the_settings_view_are_saved()
    {
        StartModule();

        _settings.IconSize = 96;
        _settings.PlaySoundAtZero = true;
        _settings.Enabled = false;

        Assert.Equal(3, _section.SaveCount);
        var saved = _section.Get<FatalSettings>();
        Assert.Equal(96, saved.IconSize);
        Assert.True(saved.PlaySoundAtZero);
        Assert.False(saved.Enabled);
    }

    [Fact]
    public void Changes_are_saved_while_stopped_and_unchanged_values_are_not()
    {
        StartModule();
        _module.Stop();

        _settings.IconSize = 64;
        _settings.IconSize = 64;

        Assert.Equal(1, _section.SaveCount);
        Assert.Equal(64, _section.Get<FatalSettings>().IconSize);
    }

    [Fact]
    public void Saved_settings_survive_a_new_module_instance()
    {
        StartModule();
        _settings.IconSize = 100;
        _settings.Enabled = false;

        var next = new FatalModule(new FatalSettings(), () => new ManualTicker(), new CountingSound());
        next.Initialize(new TestContext(_bus, _clock, _section));

        Assert.Equal(100, next.Settings.IconSize);
        Assert.False(next.Settings.Enabled);
    }

    [Fact]
    public void Initialize_twice_throws()
    {
        StartModule();

        Assert.Throws<InvalidOperationException>(() => _module.Initialize(new TestContext(_bus, _clock, _section)));
    }

    /// <summary>Starts the module. With <paramref name="mode"/> the saved settings get that display mode (in their own section, so <see cref="_section"/> counts stay clean).</summary>
    private void StartModule(FatalDisplayMode? mode = null)
    {
        var section = _section;
        if (mode is { } m)
        {
            section = new InMemorySettingsSection("fatal");
            section.Set(new FatalSettings { DisplayMode = m });
        }
        _module.Initialize(new TestContext(_bus, _clock, section, _images));
        _module.Start();
    }

    private void Publish(IOverlayEvent evt)
    {
        _bus.Publish(evt);
        _dispatcher.RunPending();
    }

    private void Tick() => _ticker.Fire();

    private static void FlushBindings() =>
        System.Windows.Threading.Dispatcher.CurrentDispatcher.Invoke(() => { }, System.Windows.Threading.DispatcherPriority.ApplicationIdle);

    private static void RunOnSta(Action action)
    {
        ExceptionDispatchInfo? failure = null;
        var thread = new Thread(() =>
        {
            try
            {
                action();
            }
            catch (Exception ex)
            {
                failure = ExceptionDispatchInfo.Capture(ex);
            }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();
        failure?.Throw();
    }

    private sealed class TestContext(IEventSubscriber events, IClock clock, ISettingsSection settings, ITemplateImages? images = null) : IModuleContext
    {
        public IEventSubscriber Events { get; } = events;

        public IClock Clock { get; } = clock;

        public ISettingsSection Settings { get; } = settings;

        public IAlertServices Alerts { get; } = new FakeAlertServices();

        public ITemplateImages TemplateImages { get; } = images ?? new FakeTemplateImages();
    }

    private sealed class ManualTicker : ICountdownTicker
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

    private sealed class CountingSound : IFatalAlertSound
    {
        public int Plays { get; private set; }

        public void Play() => Plays++;
    }
}
