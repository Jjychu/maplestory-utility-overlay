using MapleOverlay.Core;
using MapleOverlay.Core.Alerts;
using MapleOverlay.Core.Events;
using MapleOverlay.Core.Settings;
using MapleOverlay.Core.Threading;
using MapleOverlay.Features.Charges;
using MapleOverlay.TestSupport;

namespace MapleOverlay.Features.Tests.Charges;

public class ChargeTrackerModuleTests
{
    private readonly ManualUiDispatcher _dispatcher = new();
    private readonly InMemorySettingsSection _settings = new();
    private readonly EventBus _bus;
    private readonly FakeTemplateImages _images = new();

    public ChargeTrackerModuleTests() => _bus = new EventBus(_dispatcher);

    private ChargeTrackerModule Started()
    {
        var module = new ChargeTrackerModule();
        module.Initialize(new TestContext(_bus, new FakeClock(), _settings, _images));
        module.Start();
        return module;
    }

    private void Publish(IOverlayEvent evt)
    {
        _bus.Publish(evt);
        _dispatcher.RunPending();
    }

    [Fact]
    public void A_quickslot_skill_and_a_buff_are_each_watched()
    {
        var module = Started();

        var skill = module.AddQuickslotSkill(new QuickslotSlot(0, 2), null)!;
        var buff = module.AddBuff()!;

        Assert.Equal(
            [new ChargeWatch(skill.Id, new QuickslotSlot(0, 2)), new ChargeWatch(buff.Id, null)], module.ChargeWatches);
        Assert.True(module.OwnsChargeIcon(buff.Id));
        Assert.Equal([buff.Id], module.CalibrationRequirements.Icons.Where(i => !i.IsOptional).Select(i => i.IconId));
        Assert.Equal(
            [skill.CleanIconId, buff.CleanIconId],
            module.CalibrationRequirements.Icons.Where(i => i is { IsOptional: true, Anywhere: true }).Select(i => i.IconId));
    }

    [Fact]
    public void A_glow_speed_is_saved_clamped_and_unset_follows_the_shared_one()
    {
        var module = Started();
        var alert = module.AddQuickslotSkill(new QuickslotSlot(0, 0), null)!.Alert;
        Assert.Null(alert.GlowSpeed);
        var before = module.Snapshot();

        alert.GlowSpeed = 1000;

        Assert.Equal(AlertSettings.MaxGlowSpeedPercent, alert.GlowSpeed);
        Assert.NotEqual(before, module.Snapshot());
    }

    [Fact]
    public void Restoring_a_snapshot_puts_the_skills_and_look_back_without_reusing_numbers()
    {
        var module = Started();
        var kept = module.AddQuickslotSkill(new QuickslotSlot(0, 0), null)!;
        var before = module.Snapshot();
        module.Rename(module.Skills[0], "Renamed");
        var added = module.AddBuff()!;
        module.DigitSizePercent = 60;

        module.Restore(before);

        Assert.Equal([kept.Id], module.Skills.Select(s => s.Id));
        Assert.NotEqual("Renamed", module.Skills[0].Name);
        Assert.Equal(ChargeSharedSettings.DefaultDigitSizePercent, module.DigitSizePercent);
        Assert.Equal(before, module.Snapshot());
        Assert.NotEqual(added.Id, module.AddBuff()!.Id);
    }

    [Fact]
    public void The_last_number_stays_when_none_can_be_read_unless_none_means_zero()
    {
        var alerts = new FakeAlertServices();
        var module = new ChargeTrackerModule();
        module.Initialize(new TestContext(_bus, new FakeClock(), _settings, _images, alerts));
        module.Start();
        var skill = module.AddQuickslotSkill(new QuickslotSlot(0, 0), null)!;
        (skill.Alert.At, skill.Alert.Banner) = (0, true);

        Publish(new ChargeCountRead(skill.Id, 7, TimeSpan.Zero));
        Publish(new ChargeCountRead(skill.Id, 0, TimeSpan.Zero, NoNumber: true));
        Assert.Equal(7, module.Model(skill.Id).Count);
        Assert.Empty(alerts.Banners);

        module.SetNoNumberIsZero(skill, true);
        Publish(new ChargeCountRead(skill.Id, 0, TimeSpan.Zero, NoNumber: true));
        Assert.Equal(0, module.Model(skill.Id).Count);
        Assert.Single(alerts.Banners);
    }

    [Fact]
    public void A_quickslot_skill_is_named_to_other_features_once_its_count_tells_its_uses()
    {
        var module = new ChargeTrackerModule();
        module.Initialize(new TestContext(_bus, new FakeClock(), _settings, _images));
        var skill = module.AddQuickslotSkill(new QuickslotSlot(0, 2), null)!;
        var buff = module.AddBuff()!;
        Assert.Equal(buff.Id, Assert.Single(module.WatchedItems).Id);

        module.SetUsed(skill, ChargeUse.AtNumber, 8);
        module.SetUsed(buff, ChargeUse.BackToZero, 8);
        Assert.Equal([(new QuickslotSlot(0, 2), new CountRule(8, false)), ((QuickslotSlot?)null, new CountRule(null, false))], module.WatchedItems.Select(i => (i.Slot, i.UsedBy!)));
        module.SetEnabled(skill, false);
        Assert.Equal((null, new QuickslotSlot(0, 2), false), (module.WatchedItems[0].Slot, module.WatchedItems[0].OffSlot!.Value, module.WatchedItems[0].IsOn));
    }

    [Fact]
    public void Reaching_the_number_alerts_once_and_the_glow_follows_the_count()
    {
        var alerts = new FakeAlertServices();
        var module = new ChargeTrackerModule();
        module.Initialize(new TestContext(_bus, new FakeClock(), _settings, _images, alerts) { Quickslots = new OneCell() });
        module.Start();
        var skill = module.AddQuickslotSkill(new QuickslotSlot(0, 0), null)!;
        skill.Alert.At = 3;
        skill.Alert.Banner = skill.Alert.Glow = skill.Alert.GlowGame = true;
        skill.Alert.GlowTracker = false;

        foreach (var count in new[] { 2, 3, 4 })
        {
            Publish(new ChargeCountRead(skill.Id, count, TimeSpan.Zero));
        }

        Assert.Single(alerts.Banners);
        Assert.Equal(2, alerts.Glows.Count); // at 3 and at 4: the fake has no lasting glow of its own
    }

    [Fact]
    public async Task Test_holds_the_widgets_on_screen_and_shows_a_boss_only_one_until_it_ends()
    {
        var actions = new HoldingActions();
        var module = new ChargeTrackerModule();
        module.Initialize(new TestContext(_bus, new FakeClock(), _settings, _images) { Actions = actions });
        module.Start();
        var skill = module.AddQuickslotSkill(new QuickslotSlot(0, 0), null)!;
        module.SetBossFightsOnly(skill, true);
        var model = module.Model(skill.Id);
        Assert.False(model.IsVisible);

        var test = module.Test(skill);

        Assert.Equal(1, actions.Held);
        Assert.True(model.IsVisible);

        await test;

        Assert.Equal(0, actions.Held);
        Assert.False(model.IsVisible);
    }

    private sealed class HoldingActions : IAppActions
    {
        public int Held { get; private set; }

        public IDisposable KeepWidgetsShown()
        {
            Held++;
            return new Release(() => Held--);
        }

        public void EditLayout()
        {
        }

        public void Calibrate()
        {
        }

        private sealed class Release(Action release) : IDisposable
        {
            public void Dispose() => release();
        }
    }

    [Fact]
    public void A_turned_off_skill_is_not_watched()
    {
        var module = Started();
        var buff = module.AddBuff()!;

        module.SetEnabled(buff, false);

        Assert.Empty(module.ChargeWatches);
        Assert.Empty(module.CalibrationRequirements.Icons);
    }

    [Fact]
    public void A_count_read_shows_on_that_skill_only_and_goes_when_stopped()
    {
        var module = Started();
        var one = module.AddQuickslotSkill(new QuickslotSlot(0, 0), null)!;
        var two = module.AddQuickslotSkill(new QuickslotSlot(0, 1), null)!;

        Publish(new ChargeCountRead(two.Id, 4, TimeSpan.Zero));

        Assert.Equal("", module.Model(one.Id).Text);
        Assert.Equal("4", module.Model(two.Id).Text);
        module.Stop();
        Assert.Null(module.Model(two.Id).Count);
    }

    [Fact]
    public void A_cleaner_icon_replaces_the_quickslot_picture_and_is_kept_without_the_calibration()
    {
        var module = Started();
        var skill = module.AddQuickslotSkill(new QuickslotSlot(0, 0), FakeTemplateImages.Solid(32, 32, 1, 1, 1))!;
        var clean = FakeTemplateImages.Solid(32, 32, 9, 9, 9);

        _images.Set(skill.CleanIconId, clean);

        Assert.Equal(clean.Bgra.ToArray(), module.Model(skill.Id).Icon!.Bgra.ToArray());
        var reloaded = new ChargeTrackerModule();
        reloaded.Initialize(new TestContext(_bus, new FakeClock(), _settings, new FakeTemplateImages()));
        Assert.Equal(clean.Bgra.ToArray(), reloaded.Model(skill.Id).Icon!.Bgra.ToArray());
    }

    [Fact]
    public void A_count_set_to_boss_fights_only_shows_during_one_and_the_others_always()
    {
        var module = Started();
        var skill = module.AddBuff()!;
        var other = module.AddBuff()!;
        module.SetBossFightsOnly(skill, true);
        Assert.False(module.Model(skill.Id).IsVisible);
        Assert.True(module.Model(other.Id).IsVisible);

        Publish(new BossFightStarted(TimeSpan.Zero));

        Assert.True(module.Model(skill.Id).IsVisible);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Edit_layout_shows_a_sample_count_and_closing_it_puts_back_what_was_there(bool bossOnly)
    {
        var module = Started();
        var skill = module.AddBuff()!;
        module.SetBossFightsOnly(skill, bossOnly);
        var model = module.Model(skill.Id);

        module.SetLayoutPreview(true);

        Assert.True(model.IsVisible);
        Assert.Equal("10", model.Text);
        Assert.NotNull(model.Digits);
        Assert.Null(model.Count);
        Assert.Equal("10", module.Model(module.AddBuff()!.Id).Text); // one added meanwhile

        module.SetLayoutPreview(false);

        Assert.Equal(!bossOnly, model.IsVisible);
        Assert.Equal("", model.Text);
    }

    [Fact]
    public void What_happens_during_edit_layout_shows_once_it_closes()
    {
        var module = Started();
        var skill = module.AddBuff()!;
        module.SetBossFightsOnly(skill, true);
        var model = module.Model(skill.Id);
        module.SetLayoutPreview(true);

        Publish(new BossFightStarted(TimeSpan.Zero));
        Publish(new ChargeCountRead(skill.Id, 3, TimeSpan.Zero));
        Assert.Equal("10", model.Text);

        module.SetLayoutPreview(false);
        Assert.True(model.IsVisible);
        Assert.Equal("3", model.Text);

        module.SetLayoutPreview(true);
        Publish(new BossFightEnded(TimeSpan.Zero));
        Assert.True(model.IsVisible);
        module.SetLayoutPreview(false);
        Assert.False(model.IsVisible);
    }

    [Fact]
    public void The_sample_count_sets_off_no_alert()
    {
        var alerts = new FakeAlertServices();
        var module = new ChargeTrackerModule();
        module.Initialize(new TestContext(_bus, new FakeClock(), _settings, _images, alerts) { Quickslots = new OneCell() });
        module.Start();
        var skill = module.AddQuickslotSkill(new QuickslotSlot(0, 0), null)!;
        skill.Alert.At = ChargeWidgetModel.SampleCount;
        skill.Alert.Banner = skill.Alert.Sound = skill.Alert.Glow = skill.Alert.GlowGame = true;

        module.SetLayoutPreview(true);
        Publish(new BossFightStarted(TimeSpan.Zero));
        module.SetLayoutPreview(false);

        Assert.Empty(alerts.Banners);
        Assert.Empty(alerts.Glows);
        Assert.Equal(0, alerts.Sounds);
    }

    [Fact]
    public void Skills_are_saved_and_ids_are_not_given_out_twice()
    {
        var module = Started();
        var first = module.AddQuickslotSkill(new QuickslotSlot(1, 3), null)!;
        module.Rename(first, "Charges");
        module.Remove(first);
        var second = module.AddBuff()!;

        var reloaded = new ChargeTrackerModule();
        reloaded.Initialize(new TestContext(_bus, new FakeClock(), _settings, _images));

        Assert.NotEqual(first.Id, second.Id);
        Assert.Equal(second.Id, Assert.Single(reloaded.Skills).Id);
    }

    [Fact]
    public void Digit_style_and_colour_are_saved_and_shared_by_every_count()
    {
        var module = Started();
        var first = module.AddBuff()!;
        Assert.Equal(("classic", "#FFE23A"), (module.DigitStyleId, module.DigitColorHex));

        module.DigitStyleId = "tall";
        module.DigitColorHex = "#FF7A1F";

        Assert.Equal(("tall", "#FF7A1F"), (module.Model(first.Id).DigitStyleId, module.Model(first.Id).DigitColorHex));
        var reloaded = new ChargeTrackerModule();
        reloaded.Initialize(new TestContext(_bus, new FakeClock(), _settings, _images));
        Assert.Equal(("tall", "#FF7A1F"), (reloaded.DigitStyleId, reloaded.DigitColorHex));
    }

    [Fact]
    public void The_list_stops_at_the_most_allowed()
    {
        var module = Started();
        for (var i = 0; i < ChargeTrackerModule.MaxSkills; i++)
        {
            Assert.NotNull(module.AddBuff());
        }

        Assert.Null(module.AddBuff());
    }

    private sealed class TestContext(IEventSubscriber events, IClock clock, ISettingsSection settings, ITemplateImages images, IAlertServices? alerts = null) : IModuleContext
    {
        public IEventSubscriber Events { get; } = events;

        public IClock Clock { get; } = clock;

        public ISettingsSection Settings { get; } = settings;

        public IAlertServices Alerts { get; } = alerts ?? new FakeAlertServices();

        public IQuickslots Quickslots { get; init; } = NoQuickslots.Instance;

        public ITemplateImages TemplateImages { get; } = images;

        public IAppActions Actions { get; init; } = NoAppActions.Instance;
    }

    private sealed class OneCell : IQuickslots
    {
        public bool IsSetUp => true;

        public int Columns => 1;

        public event EventHandler? Changed
        {
            add { }
            remove { }
        }

        public ClientRect? Cell(QuickslotSlot slot) => new(10, 10, 32, 32);

        public QuickslotSlot? SlotAt(ClientRect box) => null;

        public Task<IReadOnlyDictionary<QuickslotSlot, TemplateImageData>?> CaptureCellsAsync() =>
            Task.FromResult<IReadOnlyDictionary<QuickslotSlot, TemplateImageData>?>(null);

        public Task<IReadOnlyList<PickedSlot>> PickSlotsAsync(SlotPickRequest request) =>
            Task.FromResult<IReadOnlyList<PickedSlot>>([]);

        public void ShowSetup()
        {
        }
    }
}
