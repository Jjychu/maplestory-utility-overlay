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
