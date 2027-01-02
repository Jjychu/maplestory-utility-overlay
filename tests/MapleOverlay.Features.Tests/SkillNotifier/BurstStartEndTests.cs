using System.Text.Json;
using MapleOverlay.Core;
using MapleOverlay.Core.Alerts;
using MapleOverlay.Core.Events;
using MapleOverlay.Core.Settings;
using MapleOverlay.Features.SkillNotifier;
using MapleOverlay.TestSupport;

namespace MapleOverlay.Features.Tests.SkillNotifier;

/// <summary>What starts a burst and what ends it are picked apart, in every combination, and older files keep working.</summary>
public class BurstStartEndTests
{
    private static readonly TimeSpan At = TimeSpan.FromMinutes(5);
    private static readonly string Icon = BurstSettings.IconId(null, mini: false);
    private static readonly string MiniIcon = BurstSettings.IconId(null, mini: true);

    private readonly ManualUiDispatcher _dispatcher = new();
    private readonly EventBus _bus;
    private readonly FakeAlertServices _alerts = new();
    private readonly InMemorySettingsSection _section = new(SkillNotifierModule.ModuleId);
    private readonly FakeTemplateImages _images = new();

    public BurstStartEndTests() => _bus = new EventBus(_dispatcher);

    private SkillNotifierModule Started(BurstSource source, BurstLength ends, int seconds = 30)
    {
        var module = new SkillNotifierModule();
        module.Initialize(new Context(_bus, _section, _images, _alerts));
        module.Start();
        (module.Settings.Burst.Source, module.Settings.Burst.Lasts, module.Settings.Burst.Seconds) = (source, ends, seconds);
        module.Settings.BurstReady.Slot = new QuickslotSlot(0, 5);
        Waiting(module).BorderInBurst = true;
        return module;
    }

    private static WatchedSkill Waiting(SkillNotifierModule module)
    {
        var skill = module.Settings.AddSkill("W")!;
        (skill.BorderGlow, skill.BorderOnSkipOnly) = (true, false);
        return skill;
    }

    private void Publish(IOverlayEvent evt)
    {
        _bus.Publish(evt);
        _dispatcher.RunPending();
    }

    private static TimeSpan After(double seconds) => At + TimeSpan.FromSeconds(seconds);

    private void Use(SkillNotifierModule module, double after = 0)
    {
        Publish(new SkillUsed(module.Settings.BurstReady.Id, After(after)));
        Publish(new CooldownRead(module.Settings.BurstReady.Id, TimeSpan.FromSeconds(119), After(after + 0.2)));
    }

    private bool IsOn(SkillNotifierModule module, double after)
    {
        var before = _alerts.Borders.Count;
        Publish(new SkillReady(module.Settings.Skills[0].Id, After(after)));
        return _alerts.Borders.Count > before;
    }

    [Fact]
    public void A_new_setup_starts_with_the_button_and_ends_after_30_and_15_seconds()
    {
        var settings = new SkillNotifierSettings();

        Assert.Equal((BurstSource.Slot, BurstLength.Timer, 30), (settings.Burst.Source, settings.Burst.Lasts, settings.Burst.Seconds));
        Assert.Equal((BurstSource.Slot, BurstLength.Timer, 15), (settings.MiniBurst.Source, settings.MiniBurst.Lasts, settings.MiniBurst.Seconds));
    }

    [Fact]
    public void Button_and_time_ignore_the_icon()
    {
        var module = Started(BurstSource.Slot, BurstLength.Timer);

        Publish(new BuffAppeared(Icon, After(-5)));
        Assert.False(IsOn(module, -4));
        Use(module);
        Publish(new BuffDisappeared(Icon, After(10)));
        Assert.True(IsOn(module, 29));
        Assert.False(IsOn(module, 31));
    }

    [Fact]
    public void Button_and_icon_run_from_the_use_until_the_icon_goes_however_long_that_is()
    {
        var module = Started(BurstSource.Slot, BurstLength.WhileShown);

        Use(module);
        Assert.True(IsOn(module, 1)); // before the icon is read
        Publish(new BuffAppeared(Icon, After(3)));
        Assert.True(IsOn(module, 35)); // past the set time
        Publish(new BuffDisappeared(Icon, After(40)));
        Assert.False(IsOn(module, 41));
    }

    [Fact]
    public void Button_and_icon_end_early_with_the_icon()
    {
        var module = Started(BurstSource.Slot, BurstLength.WhileShown);

        Use(module);
        Publish(new BuffAppeared(Icon, After(1)));
        Publish(new BuffDisappeared(Icon, After(20)));

        Assert.False(IsOn(module, 21));
    }

    [Fact]
    public void Button_and_icon_end_after_the_set_time_when_the_icon_is_never_seen()
    {
        var module = Started(BurstSource.Slot, BurstLength.WhileShown);

        Use(module);

        Assert.True(IsOn(module, 29));
        Assert.False(IsOn(module, 31));
        Publish(new BuffAppeared(Icon, After(40))); // no use before it
        Assert.False(IsOn(module, 41));
    }

    [Fact]
    public void Button_and_icon_survive_a_flicker_but_an_icon_alone_starts_nothing()
    {
        var module = Started(BurstSource.Slot, BurstLength.WhileShown);

        Publish(new BuffAppeared(Icon, After(-50)));
        Assert.False(IsOn(module, -49));
        Publish(new BuffDisappeared(Icon, After(-40)));

        Use(module);
        Publish(new BuffAppeared(Icon, After(1)));
        Publish(new BuffDisappeared(Icon, After(5)));
        Publish(new BuffAppeared(Icon, After(6)));
        Assert.True(IsOn(module, 7));
        Publish(new BuffDisappeared(Icon, After(35)));
        Publish(new BuffAppeared(Icon, After(100)));
        Assert.False(IsOn(module, 101));
    }

    [Theory]
    [InlineData(110, true)]
    [InlineData(53, false)]
    public void The_mini_bursts_cooldown_shown_for_a_moment_doesnt_rule_the_burst_out(double then, bool burst)
    {
        var module = Started(BurstSource.Slot, BurstLength.Timer);

        Publish(new SkillUsed(module.Settings.BurstReady.Id, At));
        Publish(new CooldownRead(module.Settings.BurstReady.Id, TimeSpan.FromSeconds(54), At));
        Publish(new CooldownRead(module.Settings.BurstReady.Id, TimeSpan.FromSeconds(then), After(burst ? 0.1 : 1)));

        Assert.Equal(burst, IsOn(module, 5));
    }

    private void BurstNumber(SkillNotifierModule module, double left, double after) =>
        Publish(new CooldownRead(module.Settings.BurstReady.Id, TimeSpan.FromSeconds(left), After(after)));

    /// <summary>A mini burst used by pressing the burst too early: both slots go dark and the burst's shows 54.</summary>
    private SkillNotifierModule PressedTooEarly(double until)
    {
        var module = Started(BurstSource.Slot, BurstLength.Timer);
        module.Settings.MiniBurstReady.Slot = new QuickslotSlot(0, 6);
        Publish(new SkillUsed(module.Settings.BurstReady.Id, At));
        Publish(new SkillUsed(module.Settings.MiniBurstReady.Id, At));
        for (var after = 0.2; after < until; after++)
        {
            BurstNumber(module, 54 - Math.Floor(after), after);
        }
        Assert.False(IsOn(module, until - 0.01));
        return module;
    }

    [Theory]
    [InlineData(3)]
    [InlineData(20)]
    public void A_burst_pressed_again_after_a_mini_burst_counts_from_the_second_press(double again)
    {
        var module = PressedTooEarly(again);

        BurstNumber(module, 110, again);
        Assert.False(IsOn(module, again + 0.5)); // it may be misread
        BurstNumber(module, 109, again + 1);

        Assert.True(IsOn(module, again + 29));
        Assert.False(IsOn(module, again + 30.5));
    }

    [Fact]
    public void The_burst_pressed_again_ends_the_mini_burst()
    {
        var module = Started(BurstSource.Slot, BurstLength.Timer);
        (module.Settings.Skills[0].BorderInBurst, module.Settings.Skills[0].BorderInMiniBurst) = (false, true);
        module.Settings.MiniBurstReady.Slot = new QuickslotSlot(0, 6);
        Publish(new SkillUsed(module.Settings.MiniBurstReady.Id, At));
        BurstNumber(module, 54, 0.2);
        BurstNumber(module, 53, 1);
        Assert.True(IsOn(module, 1.5));

        BurstNumber(module, 110, 2);
        BurstNumber(module, 109, 3);

        Assert.False(IsOn(module, 4));
    }

    [Fact]
    public void One_higher_number_that_doesnt_count_down_is_no_second_press()
    {
        var module = PressedTooEarly(3);

        BurstNumber(module, 110, 3);
        BurstNumber(module, 50, 4);
        BurstNumber(module, 49, 5);

        Assert.False(IsOn(module, 6));
    }

    [Fact]
    public void A_higher_number_long_after_the_last_is_no_second_press()
    {
        var module = PressedTooEarly(3);

        BurstNumber(module, 110, 12); // the bar was covered meanwhile
        BurstNumber(module, 109, 13);

        Assert.False(IsOn(module, 14));
    }

    [Theory]
    [InlineData(8, true)]
    [InlineData(3.8, false)] // gone again at once: misread
    public void A_burst_pressed_again_is_told_by_whole_minutes_too(double until, bool burst)
    {
        var module = PressedTooEarly(3);

        for (var after = 3.0; after < until; after += 0.25)
        {
            Publish(new CooldownMinutesRead(module.Settings.BurstReady.Id, 1, After(after)));
        }
        if (!burst)
        {
            BurstNumber(module, 50, 4);
        }

        Assert.Equal(burst, IsOn(module, 9));
        Assert.False(IsOn(module, 33.5)); // counted once, from the first minute shown
    }

    [Fact]
    public void A_burst_used_as_usual_after_its_last_seconds_is_counted_once()
    {
        var module = Started(BurstSource.Slot, BurstLength.Timer);
        BurstNumber(module, 1, -1);
        Publish(new SkillUsed(module.Settings.BurstReady.Id, At));
        for (var after = 0.2; after < 8; after += 0.25)
        {
            Publish(new CooldownMinutesRead(module.Settings.BurstReady.Id, 1, After(after)));
        }

        Assert.True(IsOn(module, 29));
        Assert.False(IsOn(module, 30.1));
    }

    [Fact]
    public void Button_and_icon_go_on_when_the_icon_was_up_before_the_use_was_settled_or_the_detectors_start_over()
    {
        var module = Started(BurstSource.Slot, BurstLength.WhileShown);

        Publish(new SkillUsed(module.Settings.BurstReady.Id, At));
        Publish(new BuffAppeared(Icon, After(0.1)));
        Publish(new CooldownRead(module.Settings.BurstReady.Id, TimeSpan.FromSeconds(119), After(0.2)));
        Assert.True(IsOn(module, 32));

        Publish(new DetectionPaused(After(33), Resumes: true));
        Publish(new BuffAppeared(Icon, After(34)));
        Assert.True(IsOn(module, 35));
    }

    [Fact]
    public void Icon_and_icon_need_no_button()
    {
        var module = Started(BurstSource.BuffIcon, BurstLength.WhileShown);

        Use(module);
        Assert.False(IsOn(module, 1));
        Publish(new BuffAppeared(Icon, After(2)));
        Assert.True(IsOn(module, 45));
        Publish(new BuffDisappeared(Icon, After(46)));
        Assert.False(IsOn(module, 47));
    }

    [Fact]
    public void Icon_and_time_last_the_set_time_from_the_icon()
    {
        var module = Started(BurstSource.BuffIcon, BurstLength.Timer);

        Use(module);
        Assert.False(IsOn(module, 1));
        Publish(new BuffAppeared(Icon, After(2)));
        Publish(new BuffDisappeared(Icon, After(3)));
        Assert.True(IsOn(module, 31));
        Assert.False(IsOn(module, 33));
    }

    [Theory]
    [InlineData(BurstSource.Slot, BurstLength.Timer, false)]
    [InlineData(BurstSource.Slot, BurstLength.WhileShown, true)]
    [InlineData(BurstSource.BuffIcon, BurstLength.Timer, true)]
    [InlineData(BurstSource.BuffIcon, BurstLength.WhileShown, true)]
    public void The_icon_is_asked_for_only_when_the_start_or_the_end_uses_it(BurstSource source, BurstLength ends, bool asked)
    {
        var module = Started(source, ends);

        Assert.Equal(asked, module.CalibrationRequirements.Icons.Any(i => i.IconId == Icon));
    }

    [Fact]
    public void The_button_is_watched_with_its_alerts_off_only_while_a_skill_waits_for_its_burst()
    {
        var module = Started(BurstSource.Slot, BurstLength.Timer);
        var id = module.Settings.BurstReady.Id;

        Assert.False(module.Settings.BurstReady.Enabled);
        Assert.Contains(module.QuickslotWatches, w => w.SkillId == id);
        Assert.True(module.WatchedItems.Single(i => i.Id == id && !i.IsBuff).IsOn);

        module.Settings.Burst.Source = BurstSource.BuffIcon;
        Assert.DoesNotContain(module.QuickslotWatches, w => w.SkillId == id);

        module.Settings.Burst.Source = BurstSource.Slot;
        module.Settings.Skills[0].BorderInBurst = false;
        Assert.DoesNotContain(module.QuickslotWatches, w => w.SkillId == id);
    }

    [Fact]
    public void A_burst_watched_with_its_alerts_off_keeps_no_mini_burst_quiet()
    {
        var module = Started(BurstSource.Slot, BurstLength.Timer);
        (module.Settings.MiniBurstReady.Enabled, module.Settings.MiniBurstReady.Slot) = (true, new QuickslotSlot(0, 6));

        Publish(new CooldownRead(module.Settings.BurstReady.Id, TimeSpan.FromSeconds(3), At));
        Publish(new SkillReady(module.Settings.BurstReady.Id, At));
        Publish(new SkillReady(module.Settings.MiniBurstReady.Id, At));

        Assert.Equal(["Mini Burst ready"], _alerts.BurstBanner.Banners);
    }

    [Fact]
    public void A_burst_told_by_its_icon_still_tells_its_use_from_a_mini_bursts()
    {
        var module = Started(BurstSource.BuffIcon, BurstLength.WhileShown);
        module.Settings.MiniBurstReady.Slot = new QuickslotSlot(0, 6);
        module.Settings.Skills[0].BorderInBurst = false;
        module.Settings.Skills[0].BorderInMiniBurst = true;
        Assert.Contains(module.QuickslotWatches, w => w.SkillId == module.Settings.BurstReady.Id);

        Publish(new SkillUsed(module.Settings.BurstReady.Id, At));
        Publish(new SkillUsed(module.Settings.MiniBurstReady.Id, At)); // the burst darkens both
        Publish(new CooldownRead(module.Settings.MiniBurstReady.Id, TimeSpan.FromSeconds(60), After(0.2)));
        Publish(new CooldownRead(module.Settings.BurstReady.Id, TimeSpan.FromSeconds(119), After(0.25)));

        Assert.False(IsOn(module, 5));
    }

    private SkillNotifierModule Loaded(string burst, string mini)
    {
        _section.Set(JsonSerializer.Deserialize<SkillNotifierSettings>($$"""{"burst":{{burst}},"miniBurst":{{mini}}}""", SettingsJson.Options)!);
        var module = new SkillNotifierModule();
        module.Initialize(new Context(_bus, _section, _images, _alerts));
        return module;
    }

    [Fact]
    public void An_older_button_setup_keeps_its_time()
    {
        // The button's end was always a set time then, whatever "lasts" said.
        var settings = Loaded("""{"lasts":"whileShown","source":"slot","seconds":25}""", """{"lasts":"whileShown","source":"slot","seconds":20}""").Settings;

        Assert.Equal((BurstSource.Slot, BurstLength.Timer, 25), (settings.Burst.Source, settings.Burst.Lasts, settings.Burst.Seconds));
        Assert.Equal((BurstSource.Slot, BurstLength.Timer, 20), (settings.MiniBurst.Source, settings.MiniBurst.Lasts, settings.MiniBurst.Seconds));
    }

    [Fact]
    public void An_older_icon_setup_stays_if_the_icon_is_calibrated_and_gets_the_defaults_if_not()
    {
        _images.Set(Icon, FakeTemplateImages.Solid(32, 32, 1, 2, 3));
        var old = """{"lasts":"whileShown","source":"buffIcon","seconds":20}""";

        var settings = Loaded(old, old).Settings;

        Assert.Equal((BurstSource.BuffIcon, BurstLength.WhileShown, 20), (settings.Burst.Source, settings.Burst.Lasts, settings.Burst.Seconds));
        Assert.Equal((BurstSource.Slot, BurstLength.Timer, 15), (settings.MiniBurst.Source, settings.MiniBurst.Lasts, settings.MiniBurst.Seconds));

        // Decided once: calibrating the icon later doesn't bring the old setup back.
        _images.Set(MiniIcon, FakeTemplateImages.Solid(32, 32, 1, 2, 3));
        var again = new SkillNotifierModule();
        again.Initialize(new Context(_bus, _section, _images, _alerts));
        Assert.Equal(BurstSource.Slot, again.Settings.MiniBurst.Source);
        Assert.Equal(BurstSource.BuffIcon, again.Settings.Burst.Source);
    }

    private sealed class Context(IEventSubscriber events, ISettingsSection settings, ITemplateImages images, IAlertServices alerts) : IModuleContext
    {
        public IEventSubscriber Events { get; } = events;

        public IClock Clock { get; } = new FakeClock(At);

        public ISettingsSection Settings { get; } = settings;

        public ITemplateImages TemplateImages { get; } = images;

        public IAlertServices Alerts { get; } = alerts;
    }
}
