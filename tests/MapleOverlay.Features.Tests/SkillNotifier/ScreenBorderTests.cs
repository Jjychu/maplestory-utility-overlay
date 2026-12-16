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

        Assert.Equal(new ScreenGlowLook(ScreenGlowPattern.Vignette, ScreenGlowMotion.Pulse, FadeMilliseconds: WatchedSkill.DefaultBorderFadeMilliseconds), Assert.Single(_alerts.BorderLooks));
    }

    [Fact]
    public void The_screen_glow_until_used_limit_defaults_to_10_seconds_and_new_skills_and_resets_follow_it()
    {
        var settings = _module.Settings;
        Assert.Equal(10, settings.ScreenGlowUntilUsedSeconds);
        Assert.Equal(10, settings.AddSkill("A")!.BorderUntilUsedSeconds);

        settings.ScreenGlowUntilUsedSeconds = 25;
        var skill = settings.AddSkill("B")!;
        Assert.Equal(25, skill.BorderUntilUsedSeconds);

        skill.BorderUntilUsedSeconds = 90;
        settings.ResetScreenGlow(skill);
        Assert.Equal(25, skill.BorderUntilUsedSeconds);

        settings.ScreenGlowUntilUsedSeconds = 500; // clamped to the slider's range
        Assert.Equal(WatchedSkill.MaxBorderUntilUsedSeconds, settings.ScreenGlowUntilUsedSeconds);
    }

    [Fact]
    public void Until_used_holds_to_its_own_limit_and_ends_when_the_skill_is_used()
    {
        var skill = _module.Settings.AddSkill("A")!;
        skill.BorderGlow = true;
        skill.BorderOnSkipOnly = false;
        skill.BorderUntilUsed = true;
        skill.BorderUntilUsedSeconds = 45;
        _module.Settings.GlowUntilUsedLimitSeconds = 90; // the normal glow's limit is separate

        Publish(new SkillReady(skill.Id, _clock.Now));
        Assert.Equal(TimeSpan.FromSeconds(45), Assert.Single(_alerts.Borders).Length);
        Assert.True(Assert.Single(_alerts.BorderLooks).Hold);
        Assert.Equal(0, _alerts.CancelledBorders);
        Publish(new SkillUsed(skill.Id, _clock.Now));

        Assert.Equal(1, _alerts.CancelledBorders);
    }

    [Fact]
    public void A_set_time_screen_glow_also_ends_when_the_skill_is_used()
    {
        var skill = _module.Settings.AddSkill("A")!;
        skill.BorderGlow = true;
        skill.BorderOnSkipOnly = false;
        skill.BorderUntilUsed = false;

        Publish(new SkillReady(skill.Id, _clock.Now));
        Publish(new SkillUsed(skill.Id, _clock.Now));

        Assert.Equal(1, _alerts.CancelledBorders);
        Assert.False(Assert.Single(_alerts.BorderLooks).Hold);
    }

    [Fact]
    public void Other_screen_glow_settings_are_given_to_new_skills_and_saved()
    {
        _module.Settings.ScreenGlowPattern = ScreenGlowPattern.Vignette;
        _module.Settings.ScreenGlowMotion = ScreenGlowMotion.Heartbeat;
        _module.Settings.ScreenGlowUntilUsed = true;

        var skill = _module.Settings.AddSkill("A")!;

        Assert.Equal((ScreenGlowPattern.Vignette, ScreenGlowMotion.Heartbeat, true), (skill.BorderPattern, skill.BorderMotion, skill.BorderUntilUsed));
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
        _module.Settings.MiniBurst.Lasts = BurstLength.Timer;
        _module.Settings.Burst.Seconds = 45;

        var saved = _section.Get<SkillNotifierSettings>();

        Assert.Equal((45, BurstLength.Timer), (saved.Burst.Seconds, saved.MiniBurst.Lasts));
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
