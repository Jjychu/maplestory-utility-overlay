using System.Runtime.ExceptionServices;
using System.Windows;
using MapleOverlay.Core;
using MapleOverlay.Core.Alerts;
using MapleOverlay.Core.Calibration;
using MapleOverlay.Core.Events;
using MapleOverlay.Core.Settings;
using MapleOverlay.Features.Common;
using MapleOverlay.Features.Fatal;
using MapleOverlay.TestSupport;

namespace MapleOverlay.Features.Tests.Fatal;

public class FatalModuleTests
{
    private readonly FakeClock _clock = new(TimeSpan.FromSeconds(100));
    private readonly ManualUiDispatcher _dispatcher = new();
    private readonly EventBus _bus;
    private readonly ManualTicker _ticker = new();
    private readonly FakeAlertServices _alerts = new();
    private readonly FatalSettings _settings = new();
    private readonly InMemorySettingsSection _section = new("fatal");
    private readonly FakeTemplateImages _images = new();
    private readonly FatalModule _module;

    public FatalModuleTests()
    {
        _bus = new EventBus(_dispatcher);
        _module = new FatalModule(_settings, () => _ticker);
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
    public void Digit_style_and_colour_default_to_classic_gold_and_reach_the_widget()
    {
        var old = System.Text.Json.JsonSerializer.Deserialize<FatalSettings>(
            "{\"digitStyleId\":\"no-such-style\"}", new System.Text.Json.JsonSerializerOptions(System.Text.Json.JsonSerializerDefaults.Web));
        Assert.Equal(("classic", "#FFE23A"), (old!.DigitStyleId, old.DigitColorHex));

        StartModule(FatalDisplayMode.HideWhenStopped);
        _settings.DigitStyleId = "block";
        _settings.DigitColorHex = "#C864FA";
        Assert.Equal(("block", "#C864FA"), (_module.Widget.DigitStyleId, _module.Widget.DigitColorHex));

        var copy = new FatalSettings();
        Assert.False(copy.SameAs(_settings));
        copy.CopyFrom(_settings);
        Assert.Equal(("block", "#C864FA"), (copy.DigitStyleId, copy.DigitColorHex));
    }

    [Fact]
    public void Digit_size_defaults_to_45_percent_for_old_files_is_clamped_and_follows_the_setting()
    {
        var old = System.Text.Json.JsonSerializer.Deserialize<FatalSettings>(
            "{\"iconSize\":80}", new System.Text.Json.JsonSerializerOptions(System.Text.Json.JsonSerializerDefaults.Web));
        Assert.Equal(FatalSettings.DefaultDigitSizePercent, old!.DigitSizePercent);
        Assert.Equal(45, FatalSettings.DefaultDigitSizePercent);

        StartModule(FatalDisplayMode.HideWhenStopped);
        Assert.Equal(45, _module.Widget.DigitSizePercent);
        _settings.DigitSizePercent = 55;
        Assert.Equal(55, _module.Widget.DigitSizePercent);
        _settings.DigitSizePercent = 5;
        Assert.Equal(FatalSettings.MinDigitSizePercent, _settings.DigitSizePercent);
        _settings.DigitSizePercent = 500;
        Assert.Equal(FatalSettings.MaxDigitSizePercent, _module.Widget.DigitSizePercent);

        var copy = new FatalSettings();
        copy.CopyFrom(_settings);
        Assert.Equal(FatalSettings.MaxDigitSizePercent, copy.DigitSizePercent);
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
        var legacy = new FatalModule(new FatalSettings(), () => new ManualTicker());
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
        _settings.PlaySound = true;
        Publish(new BuffAppeared(FatalModule.FatalIconId, _clock.Now));
        _clock.AdvanceSeconds(8);
        Publish(new BuffDisappeared(FatalModule.FatalIconId, _clock.Now));

        _clock.AdvanceSeconds(21.9);
        Tick();
        Assert.Equal(0, _alerts.Sounds);

        _clock.AdvanceSeconds(0.1);
        Tick();
        Tick();
        _clock.AdvanceSeconds(0.1);
        Tick();
        Assert.Equal(1, _alerts.Sounds);

        _settings.PlaySoundAtZero = false;
        Publish(new BuffAppeared(FatalModule.FatalIconId, _clock.Now));
        _clock.AdvanceSeconds(30);
        Tick();
        Assert.Equal(1, _alerts.Sounds);
    }

    [Fact]
    public void The_sound_switch_silences_every_time_and_keeps_them()
    {
        StartModule(FatalDisplayMode.HideWhenStopped);
        _settings.LeadAlertSeconds = [5];
        _settings.PlaySound = false;
        Publish(new BuffAppeared(FatalModule.FatalIconId, _clock.Now));
        Tick();
        _clock.AdvanceSeconds(26);
        Tick();

        Assert.Equal(0, _alerts.Sounds);
        Assert.Equal([5], _settings.LeadAlertSeconds);
    }

    [Theory]
    [InlineData("""{"PlaySoundAtZero":true}""", true)]
    [InlineData("""{"LeadAlertSeconds":[5]}""", true)]
    [InlineData("{}", false)]
    public void Settings_saved_before_the_sound_switch_turn_it_on_only_with_a_time_chosen(string json, bool on)
    {
        Assert.Equal(on, System.Text.Json.JsonSerializer.Deserialize<FatalSettings>(json)!.PlaySound);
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
    public void A_warning_time_is_picked_when_added_and_dragging_moves_it_in_one_second_steps()
    {
        RunOnSta(() =>
        {
            StartModule(FatalDisplayMode.HideWhenStopped);
            _settings.PlaySound = true;
            _settings.PlaySoundAtZero = true;
            var view = Assert.IsType<FatalSettingsView>(_module.CreateSettingsView());
            var timeline = (AlertTimeline)((System.Windows.Controls.StackPanel)view.FindName("TimeHost")).Children[0];

            timeline.Add(5); // a double click on the line
            Assert.Equal([5], _settings.LeadAlertSeconds);
            Assert.Equal(5, timeline.Selected);

            Assert.True(timeline.Move(5, 6));
            Assert.True(timeline.Move(6, 7));

            Assert.Equal([7], _settings.LeadAlertSeconds);
            Assert.Equal(7, timeline.Selected);
            Assert.True(_settings.PlaySoundAtZero);
            Assert.False(timeline.Move(7, 0)); // the time at 0 is already there: two never merge
        });
    }

    [Fact]
    public void Default_constructor_starts_and_stops()
    {
        var module = new FatalModule();
        module.Initialize(new TestContext(_bus, _clock, new InMemorySettingsSection("fatal")));

        module.Start();
        module.Stop();

        Assert.False(module.Settings.PlaySoundAtZero);
    }

    [Fact]
    public void Settings_round_trip_through_the_settings_section()
    {
        var section = new InMemorySettingsSection("fatal");
        section.Set(new FatalSettings { IconSize = 72, PlaySoundAtZero = true });

        var loaded = section.Get<FatalSettings>();

        Assert.Equal(72, loaded.IconSize);
        Assert.True(loaded.PlaySoundAtZero);
    }

    [Fact]
    public void Empty_section_gives_default_settings()
    {
        StartModule();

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
        Assert.Equal(1, _alerts.Sounds);
    }

    [Fact]
    public void Changes_from_the_settings_view_are_saved()
    {
        StartModule();

        _settings.IconSize = 96;
        _settings.PlaySoundAtZero = true;

        Assert.Equal(2, _section.SaveCount);
        var saved = _section.Get<FatalSettings>();
        Assert.Equal(96, saved.IconSize);
        Assert.True(saved.PlaySoundAtZero);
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

        var next = new FatalModule(new FatalSettings(), () => new ManualTicker());
        next.Initialize(new TestContext(_bus, _clock, _section));

        Assert.Equal(100, next.Settings.IconSize);
    }

    [Fact]
    public void Old_settings_files_without_lead_alerts_or_with_the_old_icon_size_still_load()
    {
        var section = new InMemorySettingsSection("fatal");
        section.Set(new FatalSettings { IconSize = 80, PlaySoundAtZero = true });

        _module.Initialize(new TestContext(_bus, _clock, section, _images, _alerts));
        _module.Start();

        Assert.Empty(_settings.LeadAlertSeconds);
        Assert.True(_settings.PlaySoundAtZero);
        Assert.Equal(80, _module.Widget.Size); // the old icon size is the widget's starting size
    }

    [Fact]
    public void Lead_alert_list_is_kept_distinct_in_range_sorted_and_saved()
    {
        StartModule();

        Assert.True(_settings.AddLeadAlert(5));
        Assert.True(_settings.AddLeadAlert(10));
        Assert.False(_settings.AddLeadAlert(10));
        Assert.True(_settings.AddLeadAlert(100)); // clamped to 29
        Assert.True(_settings.AddLeadAlert(0)); // clamped to 1

        Assert.Equal(new[] { 29, 10, 5, 1 }, _settings.LeadAlertSeconds);
        Assert.Equal(new[] { 29, 10, 5, 1 }, _section.Get<FatalSettings>().LeadAlertSeconds);

        Assert.True(_settings.RemoveLeadAlert(10));
        Assert.False(_settings.RemoveLeadAlert(10));
        Assert.Equal(new[] { 29, 5, 1 }, _section.Get<FatalSettings>().LeadAlertSeconds);

        _section.Set(new FatalSettings { LeadAlertSeconds = [3, 3, 0, 30, 12, -4] });
        Assert.Equal(new[] { 12, 3 }, _section.Get<FatalSettings>().LeadAlertSeconds);
    }

    [Fact]
    public void Adding_a_lead_alert_saves_once()
    {
        StartModule();
        var before = _section.SaveCount;

        _settings.AddLeadAlert(7);

        Assert.Equal(before + 1, _section.SaveCount);
    }

    [Fact]
    public void Each_lead_alert_plays_once_per_cycle()
    {
        _section.Set(new FatalSettings { LeadAlertSeconds = [10, 3] });
        StartModule();
        Publish(new BuffAppeared(FatalModule.FatalIconId, _clock.Now));
        Publish(new BuffDisappeared(FatalModule.FatalIconId, _clock.Now));

        _clock.AdvanceSeconds(19.9);
        Tick();
        Assert.Equal(0, _alerts.Sounds);

        _clock.AdvanceSeconds(0.2); // 9.9 s left: the 10 s alert
        Tick();
        Tick();
        Assert.Equal(1, _alerts.Sounds);

        _clock.AdvanceSeconds(6.8); // 3.1 s left
        Tick();
        Assert.Equal(1, _alerts.Sounds);

        _clock.AdvanceSeconds(0.2); // 2.9 s left: the 3 s alert
        Tick();
        Tick();
        Assert.Equal(2, _alerts.Sounds);

        _clock.AdvanceSeconds(5); // zero passes; the alert at 0 is off
        Tick();
        Assert.Equal(2, _alerts.Sounds);
    }

    [Fact]
    public void Lead_alerts_and_the_alert_at_zero_are_independent()
    {
        _section.Set(new FatalSettings { LeadAlertSeconds = [2], PlaySoundAtZero = true });
        StartModule();
        Publish(new BuffAppeared(FatalModule.FatalIconId, _clock.Now));

        _clock.AdvanceSeconds(28.5);
        Tick();
        Assert.Equal(1, _alerts.Sounds);

        _clock.AdvanceSeconds(1.5);
        Tick();
        Tick();
        Assert.Equal(2, _alerts.Sounds);
    }

    [Fact]
    public void A_lead_alert_added_during_a_cycle_fires_only_if_it_is_still_ahead()
    {
        StartModule();
        Publish(new BuffAppeared(FatalModule.FatalIconId, _clock.Now));
        Publish(new BuffDisappeared(FatalModule.FatalIconId, _clock.Now));
        _clock.AdvanceSeconds(15);
        Tick();

        _settings.AddLeadAlert(20); // 15 s left: longer than what remains, never fires this cycle
        _settings.AddLeadAlert(5);
        _clock.AdvanceSeconds(5);
        Tick();
        Assert.Equal(0, _alerts.Sounds);

        _clock.AdvanceSeconds(5.5); // 4.5 s left
        Tick();
        Assert.Equal(1, _alerts.Sounds);

        // Next cycle: both fire.
        Publish(new BuffAppeared(FatalModule.FatalIconId, _clock.Now));
        Publish(new BuffDisappeared(FatalModule.FatalIconId, _clock.Now));
        Tick();
        _clock.AdvanceSeconds(10.5); // 19.5 s left
        Tick();
        Assert.Equal(2, _alerts.Sounds);
        _clock.AdvanceSeconds(15);
        Tick();
        Assert.Equal(3, _alerts.Sounds);
    }

    [Fact]
    public void Removing_a_lead_alert_stops_it()
    {
        _section.Set(new FatalSettings { LeadAlertSeconds = [5] });
        StartModule();
        Publish(new BuffAppeared(FatalModule.FatalIconId, _clock.Now));

        _settings.RemoveLeadAlert(5);
        _clock.AdvanceSeconds(26);
        Tick();

        Assert.Equal(0, _alerts.Sounds);
    }

    [Fact]
    public void A_new_trigger_resets_the_lead_alerts()
    {
        _section.Set(new FatalSettings { LeadAlertSeconds = [5] });
        StartModule();
        Publish(new BuffAppeared(FatalModule.FatalIconId, _clock.Now));
        _clock.AdvanceSeconds(26);
        Tick();
        Assert.Equal(1, _alerts.Sounds);

        // Fatal triggers again 4 s early; the alert fires again in the new cycle, not twice in the old one.
        Publish(new BuffAppeared(FatalModule.FatalIconId, _clock.Now));
        Tick();
        _clock.AdvanceSeconds(24);
        Tick();
        Assert.Equal(1, _alerts.Sounds);
        _clock.AdvanceSeconds(2);
        Tick();
        Assert.Equal(2, _alerts.Sounds);
    }

    [Fact]
    public void Lead_alerts_keep_playing_when_the_buff_is_gone_but_stop_once_fatal_stopped()
    {
        _section.Set(new FatalSettings { LeadAlertSeconds = [4] });
        StartModule();
        Publish(new BuffAppeared(FatalModule.FatalIconId, _clock.Now));
        _clock.AdvanceSeconds(3);
        Publish(new BuffDisappeared(FatalModule.FatalIconId, _clock.Now));

        _clock.AdvanceSeconds(23.5); // 3.5 s left
        Tick();
        Assert.Equal(1, _alerts.Sounds);

        _clock.AdvanceSeconds(3.5 + FatalTracker.MissedTriggerGrace.TotalSeconds + 1);
        Tick();
        Assert.False(_module.Widget.ShowDigits);
        _clock.AdvanceSeconds(60);
        Tick();
        Assert.Equal(1, _alerts.Sounds);
    }

    [Fact]
    public void Plays_through_the_shared_alert_sound_service()
    {
        _section.Set(new FatalSettings { PlaySoundAtZero = true });
        StartModule();
        Publish(new BuffAppeared(FatalModule.FatalIconId, _clock.Now));
        _clock.AdvanceSeconds(30);
        Tick();

        Assert.Equal(1, _alerts.Sounds);
        Assert.Equal(0, _alerts.Flashes);
        Assert.Empty(_alerts.Banners);
    }

    [Theory]
    [InlineData(FatalDisplayMode.BossFightsOnly, false, false)]
    [InlineData(FatalDisplayMode.HideWhenStopped, false, false)]
    [InlineData(FatalDisplayMode.AlwaysOn, true, false)]
    public void Edit_layout_shows_a_sample_and_closing_it_puts_back_what_was_there(FatalDisplayMode mode, bool visible, bool digits)
    {
        StartModule(mode);

        _module.SetLayoutPreview(true);
        Tick();

        Assert.True(_module.Widget.IsVisible && _module.Widget.ShowDigits);
        Assert.Equal("20", _module.Widget.CountdownText);

        _module.SetLayoutPreview(false);

        Assert.Equal(visible, _module.Widget.IsVisible);
        Assert.Equal(digits, _module.Widget.IsVisible && _module.Widget.ShowDigits);
    }

    [Fact]
    public void What_happens_during_edit_layout_shows_once_it_closes()
    {
        StartModule(FatalDisplayMode.BossFightsOnly);
        _module.SetLayoutPreview(true);

        Publish(new BossFightStarted(_clock.Now));
        Publish(new BuffAppeared(FatalModule.FatalIconId, _clock.Now));
        _clock.AdvanceSeconds(3);
        Tick();
        Assert.Equal("20", _module.Widget.CountdownText);

        _module.SetLayoutPreview(false);
        Assert.True(_module.Widget.IsVisible);
        Assert.Equal("27", _module.Widget.CountdownText);

        _module.SetLayoutPreview(true);
        Publish(new BossFightEnded(_clock.Now));
        Assert.True(_module.Widget.IsVisible);
        _module.SetLayoutPreview(false);
        Assert.False(_module.Widget.IsVisible);
    }

    [Fact]
    public void Turned_on_during_edit_layout_it_shows_the_sample()
    {
        StartModule(FatalDisplayMode.BossFightsOnly);
        _module.Stop();
        _module.SetLayoutPreview(true);
        Assert.False(_module.Widget.IsVisible);

        _module.Start();

        Assert.True(_module.Widget.IsVisible);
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
        _module.Initialize(new TestContext(_bus, _clock, section, _images, _alerts));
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

    private sealed class TestContext(IEventSubscriber events, IClock clock, ISettingsSection settings, ITemplateImages? images = null, FakeAlertServices? alerts = null) : IModuleContext
    {
        public IEventSubscriber Events { get; } = events;

        public IClock Clock { get; } = clock;

        public ISettingsSection Settings { get; } = settings;

        public IAlertServices Alerts { get; } = alerts ?? new FakeAlertServices();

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
}
