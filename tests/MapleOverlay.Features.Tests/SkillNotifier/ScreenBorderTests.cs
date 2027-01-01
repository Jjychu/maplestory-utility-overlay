using MapleOverlay.Core;
using MapleOverlay.Core.Alerts;
using MapleOverlay.Core.Settings;
using MapleOverlay.Core.Calibration;
using MapleOverlay.Core.Events;
using MapleOverlay.Features.SkillNotifier;
using MapleOverlay.TestSupport;

namespace MapleOverlay.Features.Tests.SkillNotifier;

public class ScreenBorderTests
{
    private readonly FakeClock _clock = new(TimeSpan.FromSeconds(100));
    private readonly ManualUiDispatcher _dispatcher = new();
    private readonly EventBus _bus;
    private readonly FakeAlertServices _alerts = new();
    private readonly InMemorySettingsSection _section = new(SkillNotifierModule.ModuleId);
    private readonly SkillNotifierModule _module = new();

    public ScreenBorderTests()
    {
        _bus = new EventBus(_dispatcher);
        _module.Initialize(new TestContext(_bus, _clock, _section, new FakeTemplateImages(), _alerts));
        _module.Start();
    }

    [Fact]
    public void It_is_shown_in_the_chosen_pattern_and_pulse()
    {
        var skill = _module.Settings.AddSkill("A")!;
        skill.BorderGlow = true;
        skill.BorderOnSkipOnly = false;
        skill.BorderPattern = ScreenGlowPattern.Vignette;
        skill.BorderMotion = ScreenGlowMotion.Pulse;

        Publish(new SkillReady(skill.Id, _clock.Now));

        Assert.Equal(new ScreenGlowLook(ScreenGlowPattern.Vignette, ScreenGlowMotion.Pulse, Hold: true, FadeMilliseconds: WatchedSkill.DefaultBorderFadeMilliseconds, FadeInMilliseconds: ScreenGlowLimits.DefaultFadeInMilliseconds, PatternSpeed: 1), Assert.Single(_alerts.BorderLooks));
    }

    [Fact]
    public void The_motion_speed_goes_into_the_look_as_a_multiple()
    {
        var skill = _module.Settings.AddSkill("A")!;
        skill.BorderGlow = true;
        skill.BorderOnSkipOnly = false;
        skill.BorderMotion = ScreenGlowMotion.Swell;
        skill.BorderMotionSpeed = 150;

        Publish(new SkillReady(skill.Id, _clock.Now));

        var look = Assert.Single(_alerts.BorderLooks);
        Assert.Equal(ScreenGlowMotion.Swell, look.Motion);
        Assert.Equal(1.5, look.Speed);
    }

    [Fact]
    public void The_motion_speed_starts_at_100_percent_stays_in_range_and_new_skills_and_resets_follow_the_defaults()
    {
        var settings = _module.Settings;
        Assert.Equal(100, settings.ScreenGlowMotionSpeed);
        Assert.Equal(100, settings.AddSkill("A")!.BorderMotionSpeed);

        settings.ScreenGlowMotionSpeed = 200;
        var skill = settings.AddSkill("B")!;
        Assert.Equal(200, skill.BorderMotionSpeed);

        skill.BorderMotionSpeed = 5000;
        Assert.Equal(WatchedSkill.MaxBorderMotionSpeed, skill.BorderMotionSpeed);
        skill.BorderMotionSpeed = 1;
        Assert.Equal(WatchedSkill.MinBorderMotionSpeed, skill.BorderMotionSpeed);
        settings.ResetScreenGlow(skill);
        Assert.Equal(200, skill.BorderMotionSpeed);

        settings.ScreenGlowMotionSpeed = 0;
        Assert.Equal(WatchedSkill.MinBorderMotionSpeed, settings.ScreenGlowMotionSpeed);
    }

    [Fact]
    public void Only_the_repeating_motions_have_a_speed_to_set()
    {
        var skill = _module.Settings.AddSkill("A")!;
        var shown = new List<string?>();
        skill.PropertyChanged += (_, e) => shown.Add(e.PropertyName);

        foreach (var (motion, repeats) in new[]
        {
            (ScreenGlowMotion.Steady, false), (ScreenGlowMotion.Ramp, false), (ScreenGlowMotion.RampDown, false), (ScreenGlowMotion.Pulse, true),
            (ScreenGlowMotion.Heartbeat, true), (ScreenGlowMotion.Swell, true), (ScreenGlowMotion.Wander, true),
        })
        {
            skill.BorderMotion = motion;
            Assert.Equal(repeats, skill.BorderMotionRepeats);
        }
        Assert.Contains(nameof(WatchedSkill.BorderMotionRepeats), shown);
    }

    [Theory]
    [InlineData("{\"BorderMotion\":3}")]
    [InlineData("{\"BorderMotion\":\"DoubleFlash\"}")]
    public void A_saved_double_flash_loads_as_steady_and_the_other_motions_keep_their_numbers(string json)
    {
        var skill = System.Text.Json.JsonSerializer.Deserialize<WatchedSkill>(json)!;
        Assert.Equal(ScreenGlowMotion.Steady, skill.BorderMotion);

        Assert.Equal(4, (int)ScreenGlowMotion.Ramp);
        Assert.Equal(2, (int)ScreenGlowMotion.Heartbeat);
        Assert.Equal(7, (int)ScreenGlowMotion.RampDown);
        Assert.False(Enum.IsDefined((ScreenGlowMotion)3));
    }

    [Fact]
    public void The_motion_speed_is_saved_and_an_old_file_without_it_loads_at_100_percent()
    {
        var skill = new WatchedSkill { BorderMotionSpeed = 175 };
        var back = System.Text.Json.JsonSerializer.Deserialize<WatchedSkill>(System.Text.Json.JsonSerializer.Serialize(skill))!;
        Assert.Equal(175, back.BorderMotionSpeed);

        Assert.Equal(100, System.Text.Json.JsonSerializer.Deserialize<WatchedSkill>("{}")!.BorderMotionSpeed);
    }

    [Fact]
    public void Older_files_with_until_used_carry_their_at_most_over_as_the_max_duration()
    {
        var until = System.Text.Json.JsonSerializer.Deserialize<WatchedSkill>("{\"BorderUntilUsed\":true,\"BorderUntilUsedSeconds\":20,\"BorderMilliseconds\":1000}")!;
        Assert.Equal(20000, until.BorderMilliseconds);

        var tooLong = System.Text.Json.JsonSerializer.Deserialize<WatchedSkill>("{\"BorderUntilUsed\":true,\"BorderUntilUsedSeconds\":90}")!;
        Assert.Equal(WatchedSkill.MaxBorderMilliseconds, tooLong.BorderMilliseconds);

        var setTime = System.Text.Json.JsonSerializer.Deserialize<WatchedSkill>("{\"BorderUntilUsed\":false,\"BorderUntilUsedSeconds\":45,\"BorderMilliseconds\":2500}")!;
        Assert.Equal(2500, setTime.BorderMilliseconds);
        Assert.DoesNotContain("BorderUntilUsed", System.Text.Json.JsonSerializer.Serialize(until));
    }

    [Fact]
    public void Older_shared_defaults_with_until_used_carry_their_at_most_over_as_the_max_duration()
    {
        var shared = System.Text.Json.JsonSerializer.Deserialize<SkillNotifierSharedSettings>(
            "{\"ScreenGlowUntilUsed\":true,\"ScreenGlowUntilUsedSeconds\":15,\"ScreenGlowMilliseconds\":1000}")!;
        Assert.Equal(15000, shared.ScreenGlowMilliseconds);
        var kept = System.Text.Json.JsonSerializer.Deserialize<SkillNotifierSharedSettings>(
            "{\"ScreenGlowUntilUsed\":false,\"ScreenGlowUntilUsedSeconds\":15,\"ScreenGlowMilliseconds\":1000}")!;
        Assert.Equal(1000, kept.ScreenGlowMilliseconds);
    }

    [Fact]
    public void The_screen_glow_holds_for_its_max_duration_and_ends_when_the_skill_is_used()
    {
        var skill = _module.Settings.AddSkill("A")!;
        skill.BorderGlow = true;
        skill.BorderOnSkipOnly = false;
        skill.BorderMilliseconds = 25000;

        Publish(new SkillReady(skill.Id, _clock.Now));
        Assert.Equal(TimeSpan.FromSeconds(25), Assert.Single(_alerts.Borders).Length);
        Assert.True(Assert.Single(_alerts.BorderLooks).Hold);
        Assert.Equal(0, _alerts.CancelledBorders);
        Publish(new SkillUsed(skill.Id, _clock.Now));

        Assert.Equal(1, _alerts.CancelledBorders);
    }

    [Fact]
    public void A_short_max_duration_screen_glow_also_ends_when_the_skill_is_used()
    {
        var skill = _module.Settings.AddSkill("A")!;
        skill.BorderGlow = true;
        skill.BorderOnSkipOnly = false;
        skill.BorderMilliseconds = 1000;

        Publish(new SkillReady(skill.Id, _clock.Now));
        Publish(new SkillUsed(skill.Id, _clock.Now));

        Assert.Equal(1, _alerts.CancelledBorders);
        Assert.True(Assert.Single(_alerts.BorderLooks).Hold);
    }

    [Fact]
    public void Other_screen_glow_settings_are_given_to_new_skills_and_saved()
    {
        _module.Settings.ScreenGlowPattern = ScreenGlowPattern.Vignette;
        _module.Settings.ScreenGlowMotion = ScreenGlowMotion.Heartbeat;

        var skill = _module.Settings.AddSkill("A")!;

        Assert.Equal((ScreenGlowPattern.Vignette, ScreenGlowMotion.Heartbeat), (skill.BorderPattern, skill.BorderMotion));
    }

    [Fact]
    public void How_often_the_motion_plays_is_given_to_new_skills_saved_and_shown()
    {
        (_module.Settings.ScreenGlowMotion, _module.Settings.ScreenGlowCycles, _module.Settings.ScreenGlowAfter) = (ScreenGlowMotion.Heartbeat, 2, ScreenGlowAfter.RampDown);

        var skill = _module.Settings.AddSkill("A")!;
        Assert.Equal((2, ScreenGlowAfter.RampDown), (skill.BorderCycles, skill.BorderAfter));
        var back = System.Text.Json.JsonSerializer.Deserialize<WatchedSkill>(System.Text.Json.JsonSerializer.Serialize(skill))!;
        Assert.Equal((2, ScreenGlowAfter.RampDown), (back.BorderCycles, back.BorderAfter));
        Assert.Equal(0, System.Text.Json.JsonSerializer.Deserialize<WatchedSkill>("{}")!.BorderCycles);

        (skill.BorderGlow, skill.BorderRampMilliseconds) = (true, 2000);
        Publish(new SkillReady(skill.Id, _clock.Now, Skipped: true));
        var look = Assert.Single(_alerts.BorderLooks);
        Assert.Equal((2, ScreenGlowAfter.RampDown, 2000), (look.Cycles, look.After, look.RampMilliseconds));
    }

    [Fact]
    public void It_is_off_until_switched_on()
    {
        var skill = _module.Settings.AddSkill("A")!;

        Publish(new SkillReady(skill.Id, _clock.Now, Skipped: true));

        Assert.False(skill.BorderGlow);
        Assert.Empty(_alerts.Borders);
    }

    [Theory]
    [InlineData(true, false, 0)]
    [InlineData(true, true, 1)]
    [InlineData(false, false, 1)]
    [InlineData(false, true, 1)]
    public void It_shows_on_skips_only_or_every_time(bool onSkipOnly, bool skipped, int expected)
    {
        var skill = _module.Settings.AddSkill("A")!;
        skill.BorderGlow = true;
        skill.BorderOnSkipOnly = onSkipOnly;
        skill.BorderColor = "#FF0000";
        skill.BorderIntensity = 0.5;
        skill.BorderMilliseconds = 1500;

        Publish(new SkillReady(skill.Id, _clock.Now, Skipped: skipped));

        Assert.Equal(expected, _alerts.Borders.Count);
        Assert.All(_alerts.Borders, b => Assert.Equal((new AlertColor(255, 0, 0), 0.5, TimeSpan.FromMilliseconds(1500)), b));
    }

    [Fact]
    public void It_works_without_the_cell_glow_and_a_pause_or_switching_it_off_cancels_it()
    {
        var skill = _module.Settings.AddSkill("A")!;
        skill.Glow = false;
        skill.BorderGlow = true;
        skill.BorderOnSkipOnly = false;
        Publish(new SkillReady(skill.Id, _clock.Now));
        Assert.Single(_alerts.Borders);

        Publish(new DetectionPaused(_clock.Now));
        Assert.Equal(1, _alerts.CancelledBorders);

        Publish(new SkillReady(skill.Id, _clock.Now));
        skill.BorderGlow = false;
        Assert.Equal(2, _alerts.CancelledBorders);
    }

    [Fact]
    public void A_timed_burst_lasts_its_time_from_when_the_buff_is_first_seen()
    {
        var skill = _module.Settings.AddSkill("W")!;
        skill.BorderGlow = true;
        skill.BorderOnSkipOnly = false;
        skill.BorderInBurst = true;
        _module.Settings.Burst.Source = BurstSource.BuffIcon;
        _module.Settings.Burst.Lasts = BurstLength.Timer;
        _module.Settings.Burst.Seconds = 30;
        var icon = BurstSettings.IconId(null, mini: false);
        Assert.Contains(_module.CalibrationRequirements.Icons, i => i.IconId == icon);

        Publish(new SkillReady(skill.Id, _clock.Now));
        Assert.Empty(_alerts.Borders);

        Publish(new BuffAppeared(icon, _clock.Now));
        Publish(new BuffDisappeared(icon, _clock.Now)); // the timer runs on
        Publish(new BuffAppeared(icon, _clock.Now + TimeSpan.FromSeconds(10))); // no restart
        Publish(new SkillReady(skill.Id, _clock.Now + TimeSpan.FromSeconds(29)));
        Publish(new SkillReady(skill.Id, _clock.Now + TimeSpan.FromSeconds(31)));
        Assert.Single(_alerts.Borders);
    }

    [Fact]
    public void Limited_to_a_mini_burst_buff_it_shows_while_the_buff_does()
    {
        var skill = _module.Settings.AddSkill("W")!;
        skill.BorderGlow = true;
        skill.BorderOnSkipOnly = false;
        skill.BorderInMiniBurst = true;
        (_module.Settings.MiniBurst.Source, _module.Settings.MiniBurst.Lasts) = (BurstSource.BuffIcon, BurstLength.WhileShown);
        var icon = BurstSettings.IconId(null, mini: true);
        Assert.Contains(_module.CalibrationRequirements.Icons, i => i.IconId == icon);

        Publish(new BuffAppeared(icon, _clock.Now));
        Publish(new SkillReady(skill.Id, _clock.Now));
        Publish(new BuffDisappeared(icon, _clock.Now));
        Publish(new SkillReady(skill.Id, _clock.Now));

        Assert.Single(_alerts.Borders);
    }

    [Fact]
    public void Burst_settings_are_saved()
    {
        _module.Settings.MiniBurst.Lasts = BurstLength.WhileShown;
        _module.Settings.Burst.Seconds = 45;

        var saved = _section.Get<SkillNotifierSettings>();

        Assert.Equal((45, BurstLength.WhileShown), (saved.Burst.Seconds, saved.MiniBurst.Lasts));
    }

    [Fact]
    public void A_new_skill_starts_with_the_screen_glow_defaults_and_they_are_saved()
    {
        var settings = _module.Settings;
        settings.ScreenGlowColor = "#00FF00";
        settings.ScreenGlowOnSkipOnly = false;
        settings.ScreenGlowIntensity = 0.4;
        settings.ScreenGlowMilliseconds = 2000;

        var skill = settings.AddSkill("A")!;

        Assert.Equal(("#00FF00", false, 0.4, 2000), (skill.BorderColor, skill.BorderOnSkipOnly, skill.BorderIntensity, skill.BorderMilliseconds));
        var saved = _section.Get<SkillNotifierSettings>();
        Assert.Equal(("#00FF00", false, 0.4, 2000),
            (saved.ScreenGlowColor, saved.ScreenGlowOnSkipOnly, saved.ScreenGlowIntensity, saved.ScreenGlowMilliseconds));
    }

    [Fact]
    public void A_copy_keeps_the_border_settings()
    {
        var skill = _module.Settings.AddSkill("A")!;
        skill.BorderGlow = true;
        skill.BorderOnSkipOnly = false;
        skill.BorderColor = "#3BFF8C";

        _module.Settings.AddPreset();

        var copy = Assert.Single(_module.Settings.Skills);
        Assert.Equal((true, false, "#3BFF8C"), (copy.BorderGlow, copy.BorderOnSkipOnly, copy.BorderColor));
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
