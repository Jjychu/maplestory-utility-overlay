using System.Text.Json;
using MapleOverlay.Core;
using MapleOverlay.Core.Alerts;
using MapleOverlay.Core.Events;
using MapleOverlay.Core.Settings;
using MapleOverlay.Features.SkillNotifier;
using MapleOverlay.TestSupport;

namespace MapleOverlay.Features.Tests.SkillNotifier;

/// <summary>A slot that holds two skills: a skill and one alternative look of it, each with its own alerts.</summary>
public class AlternativeLookTests
{
    private static readonly QuickslotSlot Slot = new(0, 2);

    private readonly FakeClock _clock = new(TimeSpan.FromSeconds(100));
    private readonly ManualUiDispatcher _dispatcher = new();
    private readonly EventBus _bus;
    private readonly FakeAlertServices _alerts = new();
    private readonly InMemorySettingsSection _section = new(SkillNotifierModule.ModuleId);
    private readonly FakeQuickslots _quickslots = new();
    private readonly SkillNotifierModule _module = new();

    public AlternativeLookTests()
    {
        _bus = new EventBus(_dispatcher);
        _quickslots.SetUp(8);
    }

    private SkillNotifierSettings Settings => _module.Settings;

    private WatchedSkill AddOnSlot(string name, string colour, QuickslotSlot? slot = null, bool alternativeTo = false)
    {
        var skill = Settings.AddSkill(name)!;
        skill.Slot = slot ?? Slot;
        skill.GlowColor = colour;
        skill.Icon = new SkillIcon { Width = 2, Height = 2, Bgra = new byte[16] };
        if (alternativeTo)
        {
            skill.AlternativeOf = Settings.Skills.First(s => s != skill && s.Slot == skill.Slot).Id;
        }
        return skill;
    }

    private (WatchedSkill Main, WatchedSkill Look) Pair()
    {
        var main = AddOnSlot("Stance", "#FF0000");
        var look = AddOnSlot("Stance (alt look)", "#0000FF", alternativeTo: true);
        return (main, look);
    }

    [Fact]
    public void A_slot_with_two_skills_on_is_one_watch_listing_both_with_the_main_first()
    {
        var (main, look) = Pair();

        var watch = Assert.Single(_module.QuickslotWatches);

        Assert.Equal(main.Id, watch.SkillId);
        Assert.Equal([main.Id, look.Id], watch.Looks!.Select(l => l.SkillId));
        Assert.All(watch.Looks!, l => Assert.NotNull(l.Icon));
    }

    [Fact]
    public void A_slot_with_one_skill_on_is_watched_as_before_with_no_looks()
    {
        var (main, look) = Pair();
        look.Enabled = false;

        var watch = Assert.Single(_module.QuickslotWatches);
        Assert.Equal(main.Id, watch.SkillId);
        Assert.Null(watch.Looks);

        look.Enabled = true;
        main.Enabled = false; // only the alternative look is left: it is the slot's skill
        watch = Assert.Single(_module.QuickslotWatches);
        Assert.Equal(look.Id, watch.SkillId);
        Assert.Null(watch.Looks);
    }

    [Fact]
    public void The_cooldown_is_read_when_either_look_asks_for_it()
    {
        var (_, look) = Pair();
        look.ResetsMidCooldown = true;

        Assert.True(_module.QuickslotWatches.Single().ReadsCooldown);
    }

    [Fact]
    public void The_look_the_detector_names_owns_the_alert()
    {
        StartModule();
        var (main, look) = Pair();

        Publish(new SkillReady(look.Id, _clock.Now));
        Publish(new SkillReady(main.Id, _clock.Now + TimeSpan.FromSeconds(30)));

        Assert.Equal(["#0000FF", "#FF0000"], _alerts.Glows.Select(g => g.Color.ToHex()[..7]));
        Assert.Equal([look.Id, main.Id], _alerts.GlowSkillIds);
        Assert.Equal(2, _alerts.BannerIcons.Count);
    }

    [Fact]
    public void Switching_off_one_look_alerts_nothing_for_it_and_leaves_the_other()
    {
        StartModule();
        var (main, look) = Pair();
        look.Enabled = false;

        Publish(new SkillReady(look.Id, _clock.Now));
        Assert.Empty(_alerts.Glows);

        Publish(new SkillReady(main.Id, _clock.Now));
        Assert.Single(_alerts.Glows);
    }

    [Fact]
    public void A_use_ends_only_the_glow_of_the_look_that_was_ready()
    {
        StartModule();
        var (main, look) = Pair();
        main.GlowUntilUsed = look.GlowUntilUsed = true;

        Publish(new SkillReady(look.Id, _clock.Now));
        Publish(new SkillUsed(look.Id, _clock.Now + TimeSpan.FromSeconds(5)));

        Assert.Equal([look.Id], _alerts.CancelledGlows);
    }

    [Fact]
    public void Ready_as_the_other_look_ends_the_glow_the_first_one_still_had()
    {
        StartModule();
        var (main, look) = Pair();
        main.GlowUntilUsed = look.GlowUntilUsed = true;

        Publish(new SkillReady(main.Id, _clock.Now));
        Publish(new SkillReady(look.Id, _clock.Now + TimeSpan.FromSeconds(8))); // a cooldown reset: the slot now shows the other look

        Assert.Contains(main.Id, _alerts.CancelledGlows);
        Assert.Equal([main.Id, look.Id], _alerts.GlowSkillIds);
    }

    [Fact]
    public void The_alternative_look_follows_its_main_skill_to_another_slot()
    {
        var (main, look) = Pair();

        main.Slot = new QuickslotSlot(1, 4);

        Assert.Equal(new QuickslotSlot(1, 4), look.Slot);
    }

    [Fact]
    public void Removing_the_main_skill_leaves_the_look_as_a_skill_of_its_own_on_the_slot()
    {
        var (main, look) = Pair();

        Settings.RemoveSkill(main);

        Assert.Null(look.AlternativeOf);
        Assert.Equal(Slot, look.Slot);
        Assert.Equal(look.Id, Assert.Single(_module.QuickslotWatches).SkillId);
    }

    [Fact]
    public void Removing_the_alternative_look_leaves_the_main_skill_alone()
    {
        var (main, look) = Pair();

        Settings.RemoveSkill(look);

        Assert.Null(Settings.AlternativeLookOf(main));
        Assert.Null(Assert.Single(_module.QuickslotWatches).Looks);
    }

    [Fact]
    public void A_slot_takes_one_alternative_look_and_a_burst_entry_none()
    {
        var (main, look) = Pair();
        var single = AddOnSlot("Other", "#00FF00", new QuickslotSlot(1, 0));
        Settings.BurstReady.Slot = new QuickslotSlot(1, 1);

        Assert.Null(Settings.OpenToAlternative(Slot)); // full
        Assert.Same(single, Settings.OpenToAlternative(new QuickslotSlot(1, 0)));
        Assert.Null(Settings.OpenToAlternative(new QuickslotSlot(1, 1))); // the burst button's
        Assert.Null(Settings.OpenToAlternative(new QuickslotSlot(1, 2))); // empty
        Assert.Same(main, Settings.OpenToAlternative(Slot, except: look)); // the look itself may keep its place
    }

    [Fact]
    public void The_link_is_saved_and_copied()
    {
        var (main, look) = Pair();

        var json = JsonSerializer.Serialize(Settings);
        var loaded = JsonSerializer.Deserialize<SkillNotifierSettings>(json)!;
        var copy = new SkillNotifierSettings();
        copy.CopyFrom(Settings);

        Assert.Equal(main.Id, loaded.Skills.Single(s => s.Id == look.Id).AlternativeOf);
        Assert.Equal(main.Id, copy.Skills.Single(s => s.Id == look.Id).AlternativeOf);
        Assert.DoesNotContain("AlternativeOf", JsonSerializer.Serialize(main));
    }

    [Fact]
    public void A_broken_link_is_dropped_when_skills_are_loaded()
    {
        var (main, look) = Pair();
        var third = AddOnSlot("Third", "#00FF00", Slot);
        third.AlternativeOf = main.Id; // a second look on one slot
        var orphan = AddOnSlot("Orphan", "#00FF00", new QuickslotSlot(1, 0));
        orphan.AlternativeOf = "skill-notifier-99"; // its main is gone
        var chain = AddOnSlot("Chain", "#00FF00", new QuickslotSlot(1, 1));
        chain.AlternativeOf = look.Id; // a look of a look

        var copy = new SkillNotifierSettings();
        copy.CopyFrom(Settings);

        Assert.Equal(main.Id, copy.Skills.Single(s => s.Id == look.Id).AlternativeOf);
        Assert.All(new[] { third, orphan, chain }, s => Assert.Null(copy.Skills.Single(c => c.Id == s.Id).AlternativeOf));
    }

    [Fact]
    public void The_status_names_the_main_skill()
    {
        StartModule();
        var (_, look) = Pair();

        Assert.Equal("Alternative look of \"Stance\" on row 1, column 3.", look.Status);
    }

    private void StartModule()
    {
        _module.Initialize(new TestContext(_bus, _clock, _section, new FakeTemplateImages(), _alerts, _quickslots));
        _module.Start();
    }

    private void Publish(IOverlayEvent evt)
    {
        _bus.Publish(evt);
        _dispatcher.RunPending();
    }

    private sealed class TestContext(
        IEventSubscriber events, IClock clock, ISettingsSection settings, ITemplateImages images, IAlertServices alerts,
        IQuickslots quickslots) : IModuleContext
    {
        public IEventSubscriber Events { get; } = events;

        public IClock Clock { get; } = clock;

        public ISettingsSection Settings { get; } = settings;

        public IAlertServices Alerts { get; } = alerts;

        public ITemplateImages TemplateImages { get; } = images;

        public IQuickslots Quickslots { get; } = quickslots;
    }
}

/// <summary>The screen glow defaults include "Only during" the burst or the mini burst.</summary>
public class ScreenGlowDuringDefaultsTests
{
    [Fact]
    public void A_new_skill_starts_with_the_only_during_defaults()
    {
        var settings = new SkillNotifierSettings { ScreenGlowInBurst = true, ScreenGlowInMiniBurst = false };

        var skill = settings.AddSkill("A")!;

        Assert.True(skill.BorderInBurst);
        Assert.False(skill.BorderInMiniBurst);
    }

    [Fact]
    public void The_defaults_start_off_are_copied_with_the_settings_and_reset_to_off()
    {
        var settings = new SkillNotifierSettings();
        Assert.False(settings.ScreenGlowInBurst || settings.ScreenGlowInMiniBurst);

        settings.ScreenGlowInMiniBurst = true;
        var copy = new SkillNotifierSettings();
        copy.CopyFrom(settings);
        Assert.True(copy.ScreenGlowInMiniBurst);

        var skill = copy.AddSkill("A")!;
        skill.BorderInBurst = true;
        copy.ResetScreenGlow(skill);
        Assert.False(skill.BorderInBurst);
        Assert.True(skill.BorderInMiniBurst);
    }
}
