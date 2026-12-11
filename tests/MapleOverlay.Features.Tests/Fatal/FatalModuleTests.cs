using System.Runtime.ExceptionServices;
using System.Windows;
using MapleOverlay.Core;
using MapleOverlay.Core.Calibration;
using MapleOverlay.Core.Events;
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
        StartModule();

        Tick();

        Assert.False(_module.Widget.IsVisible);
    }

    [Fact]
    public void Shows_a_30_second_countdown_when_fatal_appears()
    {
        StartModule();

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
    public void Times_the_countdown_from_the_event_timestamp()
    {
        StartModule();
        var seenAt = _clock.Now;
        _clock.AdvanceSeconds(2); // event delivered late

        Publish(new BuffAppeared(FatalModule.FatalIconId, seenAt));

        Assert.Equal(28, _module.Widget.SecondsRemaining);
    }

    [Fact]
    public void Ignores_other_buffs()
    {
        StartModule();

        Publish(new BuffAppeared("some-other-buff", _clock.Now));

        Assert.False(_module.Widget.IsVisible);
    }

    [Fact]
    public void Each_new_trigger_resets_the_countdown()
    {
        StartModule();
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
        StartModule();
        Publish(new BuffAppeared(FatalModule.FatalIconId, _clock.Now));
        _clock.AdvanceSeconds(8);

        Publish(new BuffDisappeared(FatalModule.FatalIconId, _clock.Now));

        Assert.True(_module.Widget.IsVisible);
        Assert.Equal(22, _module.Widget.SecondsRemaining);
    }

    [Fact]
    public void Hides_when_fatal_stops_showing_up()
    {
        StartModule();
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
        _settings.PlaySoundAtZero = true;
        StartModule();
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
        StartModule();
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
        StartModule();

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
        StartModule();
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
        StartModule();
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

            StartModule();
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
        module.Initialize(new TestContext(_bus, _clock));

        module.Start();
        module.Stop();

        Assert.True(module.Settings.Enabled);
        Assert.False(module.Settings.PlaySoundAtZero);
    }

    private void StartModule()
    {
        _module.Initialize(new TestContext(_bus, _clock));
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

    private sealed class TestContext(IEventSubscriber events, IClock clock) : IModuleContext
    {
        public IEventSubscriber Events { get; } = events;

        public IClock Clock { get; } = clock;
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
