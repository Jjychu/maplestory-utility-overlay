using System.Windows.Media;
using System.Windows;
using System.Runtime.ExceptionServices;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using MapleOverlay.Core;
using MapleOverlay.Core.Alerts;
using MapleOverlay.Core.Calibration;
using MapleOverlay.Core.Events;
using MapleOverlay.Core.Settings;
using MapleOverlay.Features.SkillNotifier;
using MapleOverlay.TestSupport;

namespace MapleOverlay.Features.Tests.SkillNotifier;

public class SkillNotifierModuleTests
{
    private static readonly ClientRect CellR = new(814, 640, 32, 32);
    private static readonly ClientRect CellF = new(814, 675, 32, 32);

    private readonly FakeClock _clock = new(TimeSpan.FromSeconds(100));
    private readonly ManualUiDispatcher _dispatcher = new();
    private readonly EventBus _bus;
    private readonly FakeAlertServices _alerts = new();
    private readonly InMemorySettingsSection _section = new(SkillNotifierModule.ModuleId);
    private readonly FakeTemplateImages _images = new();
    private readonly FakeQuickslots _quickslots = new();
    private readonly SkillNotifierModule _module = new();

    public SkillNotifierModuleTests()
    {
        _bus = new EventBus(_dispatcher);
    }

    [Fact]
    public void Needs_no_calibration_while_no_skill_is_watched()
    {
        Assert.Equal("skill-notifier", _module.Id);
        Assert.Empty(_module.CalibrationRequirements.Regions);
        Assert.Empty(_module.CalibrationRequirements.Icons);
        Assert.Null(_module.CreateWidget());
    }

    [Fact]
    public void Only_a_skill_marked_as_resetting_mid_cooldown_has_its_cooldown_read()
    {
        StartModule();
        var skill = _module.Settings.AddSkill("Q")!;
        skill.Slot = new QuickslotSlot(0, 1);
        var changes = 0;
        _module.QuickslotWatchesChanged += (_, _) => changes++;
        Assert.False(_module.QuickslotWatches.Single().ReadsCooldown);

        skill.ResetsMidCooldown = true;

        Assert.True(_module.QuickslotWatches.Single().ReadsCooldown);
        Assert.True(changes > 0);
    }

    [Fact]
    public void Each_watched_skill_is_a_quickslot_cell_to_calibrate()
    {
        var r = _module.Settings.AddSkill("Ultimate")!;
        var f = _module.Settings.AddSkill("Burst")!;

        var requirements = _module.CalibrationRequirements;

        var region = Assert.Single(requirements.Regions, x => !x.IsOptional);
        Assert.Equal(KnownRegions.Quickslots, region.RegionId);
        Assert.Contains(requirements.Regions, x => x.RegionId == KnownRegions.QuickslotGrid && x.IsOptional);
        Assert.Equal(new[] { r.Id, f.Id }, requirements.Icons.Select(i => i.IconId));
        Assert.All(requirements.Icons, i => Assert.Equal(new[] { KnownRegions.Quickslots }, i.SearchRegionIds));
        Assert.Contains("Ultimate", requirements.Icons[0].DisplayName);
    }

    [Fact]
    public void With_the_bar_set_up_skills_need_no_calibration()
    {
        _quickslots.SetUp(8);
        StartModule();
        _module.Settings.AddSkill("Ultimate");

        var requirements = _module.CalibrationRequirements;

        Assert.Empty(requirements.Icons);
        Assert.All(requirements.Regions, x => Assert.True(x.IsOptional));
    }

    [Fact]
    public void A_skill_glows_around_its_slot_and_shows_its_captured_icon()
    {
        _quickslots.SetUp(8);
        StartModule();
        var skill = _module.Settings.AddSkill("Ultimate")!;
        skill.Icon = SkillIcon.From(FakeTemplateImages.Solid(4, 4, 1, 2, 3));
        skill.Slot = new QuickslotSlot(1, 2);

        Publish(new SkillReady(skill.Id, _clock.Now));

        Assert.Equal(FakeQuickslots.Box(new(1, 2)), Assert.Single(_alerts.Glows).Target);
        Assert.Equal(4, _alerts.BannerIcons.Single()!.Width);
        Assert.Equal(new QuickslotWatch(skill.Id, new(1, 2), null).Slot, _module.QuickslotWatches.Single().Slot);
        Assert.Equal("Row 2, column 3.", skill.Status);
    }

    [Fact]
    public void A_skill_set_to_glow_on_a_skip_only_still_shows_its_banner_when_it_comes_off_cooldown()
    {
        _quickslots.SetUp(8);
        StartModule();
        var skill = _module.Settings.AddSkill("Ultimate")!;
        skill.Slot = new QuickslotSlot(1, 2);
        skill.GlowOnSkipOnly = true;

        Publish(new SkillReady(skill.Id, _clock.Now));
        Assert.Empty(_alerts.Glows);
        Assert.Single(_alerts.BannerIcons);

        Publish(new SkillReady(skill.Id, _clock.Now + TimeSpan.FromSeconds(1), Skipped: true));
        Assert.Single(_alerts.Glows);
    }

    [Fact]
    public void A_slot_beyond_a_shortened_bar_is_kept_and_marked_missing()
    {
        _quickslots.SetUp(15);
        StartModule();
        var skill = _module.Settings.AddSkill("Ultimate")!;
        skill.Slot = new QuickslotSlot(0, 10);

        _quickslots.SetUp(8);
        Publish(new SkillReady(skill.Id, _clock.Now));

        Assert.Empty(_alerts.Glows);
        Assert.False(skill.IsCalibrated);
        Assert.StartsWith("Slot missing", skill.Status);
        Assert.Equal(new QuickslotSlot(0, 10), skill.Slot);
    }

    [Fact]
    public void A_boxed_skill_takes_the_slot_under_its_box_once_the_bar_is_set_up()
    {
        StartModule();
        var skill = _module.Settings.AddSkill("Ultimate")!;
        _images.Set(skill.Id, Cell(FakeQuickslots.Box(new(1, 3))));
        Assert.Null(skill.Slot);

        _quickslots.SetUp(8);

        Assert.Equal(new QuickslotSlot(1, 3), skill.Slot);
        Assert.Equal(32, skill.Icon!.Width);
    }

    [Fact]
    public void A_slot_and_icon_are_saved_with_the_skill()
    {
        StartModule();
        var skill = _module.Settings.AddSkill("Ultimate")!;
        skill.Icon = SkillIcon.From(FakeTemplateImages.Solid(2, 2, 1, 2, 3));
        skill.Slot = new QuickslotSlot(1, 4);

        var saved = _section.Get<SkillNotifierSettings>().Skills.Single();

        Assert.Equal(new QuickslotSlot(1, 4), saved.Slot);
        Assert.Equal(skill.Icon.Bgra, saved.Icon!.Bgra);
    }

    [Fact]
    public void Start_before_initialize_throws()
    {
        Assert.Throws<InvalidOperationException>(_module.Start);
    }

    [Fact]
    public void A_ready_skill_gets_its_banner_sound_and_glow_around_its_cell()
    {
        StartModule();
        var skill = _module.Settings.AddSkill("Ultimate")!;
        skill.GlowColor = "#33B5FF";
        _images.Set(skill.Id, Cell(CellR));

        Publish(new SkillReady(skill.Id, _clock.Now));

        Assert.Equal(["Available"], _alerts.Banners);
        Assert.Equal(1, _alerts.Sounds);
        Assert.Equal((CellR, new AlertColor(0x33, 0xB5, 0xFF)), Assert.Single(_alerts.Glows));
    }

    [Fact]
    public void The_banner_is_the_skills_own_icon_and_Available_one_per_skill()
    {
        StartModule();
        var a = _module.Settings.AddSkill("A")!;
        var b = _module.Settings.AddSkill("B")!;
        var iconA = Cell(CellR);
        _images.Set(a.Id, iconA);
        _images.Set(b.Id, Cell(CellF));

        Publish(new SkillReady(a.Id, _clock.Now));
        Publish(new SkillReady(b.Id, _clock.Now));
        Publish(new SkillReady(a.Id, _clock.Now + TimeSpan.FromSeconds(1)));

        Assert.Equal(["Available", "Available", "Available"], _alerts.Banners);
        Assert.Same(iconA, _alerts.BannerIcons[0]); // the player's calibrated template for that skill
        Assert.Equal(CellF, _alerts.BannerIcons[1]!.Source);
        // Keyed by skill: the banner service replaces a skill's own banner and stacks different skills.
        Assert.Equal(new string?[] { a.Id, b.Id, a.Id }, _alerts.BannerKeys);
    }

    [Fact]
    public void Without_a_calibrated_icon_the_banner_is_text_only()
    {
        StartModule();
        var skill = _module.Settings.AddSkill("A")!;

        Publish(new SkillReady(skill.Id, _clock.Now));

        Assert.Equal(["Available"], _alerts.Banners);
        Assert.Null(Assert.Single(_alerts.BannerIcons));
        Assert.Equal(skill.Id, Assert.Single(_alerts.BannerKeys));
    }

    [Fact]
    public void Each_alert_style_can_be_turned_off_per_skill()
    {
        StartModule();
        var bannerOnly = _module.Settings.AddSkill("A")!;
        bannerOnly.PlaySound = false;
        bannerOnly.Glow = false;
        var glowOnly = _module.Settings.AddSkill("B")!;
        glowOnly.ShowBanner = false;
        glowOnly.PlaySound = false;
        _images.Set(bannerOnly.Id, Cell(CellR));
        _images.Set(glowOnly.Id, Cell(CellF));

        Publish(new SkillReady(bannerOnly.Id, _clock.Now));
        Assert.Equal((1, 0, 0), (_alerts.Banners.Count, _alerts.Flashes, _alerts.Sounds));

        Publish(new SkillReady(glowOnly.Id, _clock.Now + TimeSpan.FromSeconds(1)));
        Assert.Equal((1, 1, 0), (_alerts.Banners.Count, _alerts.Flashes, _alerts.Sounds));
        Assert.Equal(CellF, _alerts.Glows[0].Target);
    }

    [Fact]
    public void A_switched_off_skill_is_kept_but_neither_watched_nor_alerted()
    {
        StartModule();
        var skill = _module.Settings.AddSkill("A")!;
        _images.Set(skill.Id, Cell(CellR));
        skill.Enabled = false;

        Publish(new SkillReady(skill.Id, _clock.Now));

        Assert.Equal((0, 0, 0), (_alerts.Banners.Count, _alerts.Flashes, _alerts.Sounds));
        Assert.Empty(_module.QuickslotWatches);
        Assert.Single(_module.Settings.Skills);
    }

    [Fact]
    public void Skills_that_are_not_watched_are_ignored()
    {
        StartModule();
        _module.Settings.AddSkill("A");

        Publish(new SkillReady("skill-notifier-99", _clock.Now));
        Publish(new SkillReady("fatal", _clock.Now));

        Assert.Equal((0, 0, 0), (_alerts.Banners.Count, _alerts.Flashes, _alerts.Sounds));
    }

    [Fact]
    public void No_glow_without_a_calibrated_cell_but_the_banner_and_sound_still_fire()
    {
        StartModule();
        var skill = _module.Settings.AddSkill("A")!;
        Assert.False(skill.IsCalibrated);

        Publish(new SkillReady(skill.Id, _clock.Now));

        Assert.Empty(_alerts.Glows);
        Assert.Single(_alerts.Banners);
        Assert.Equal(1, _alerts.Sounds);
    }

    [Fact]
    public void A_new_calibration_updates_the_cell_and_the_calibrated_flag()
    {
        StartModule();
        var skill = _module.Settings.AddSkill("A")!;
        Assert.False(skill.IsCalibrated);

        _images.Set(skill.Id, Cell(CellR)); // the wizard saved a profile
        Assert.True(skill.IsCalibrated);
        Publish(new SkillReady(skill.Id, _clock.Now));
        Assert.Equal(CellR, Assert.Single(_alerts.Glows).Target);

        _images.Set(skill.Id, Cell(CellF)); // the skill was boxed again elsewhere
        Publish(new SkillReady(skill.Id, _clock.Now + TimeSpan.FromSeconds(5)));
        Assert.Equal(CellF, _alerts.Glows[1].Target);

        _images.Clear();
        Assert.False(skill.IsCalibrated);
    }

    [Fact]
    public void A_skill_added_while_running_is_checked_for_a_cell()
    {
        StartModule();
        _images.Set("skill-notifier-1", Cell(CellR));

        var skill = _module.Settings.AddSkill("A")!;

        Assert.Equal("skill-notifier-1", skill.Id);
        Assert.True(skill.IsCalibrated);
    }

    [Fact]
    public void Several_skills_ready_in_the_same_frame_play_one_sound()
    {
        StartModule();
        var a = _module.Settings.AddSkill("A")!;
        var b = _module.Settings.AddSkill("B")!;

        Publish(new SkillReady(a.Id, _clock.Now));
        Publish(new SkillReady(b.Id, _clock.Now));
        Assert.Equal(1, _alerts.Sounds);
        Assert.Equal(2, _alerts.Banners.Count);

        Publish(new SkillReady(a.Id, _clock.Now + TimeSpan.FromSeconds(1)));
        Assert.Equal(2, _alerts.Sounds);
    }

    [Fact]
    public void The_same_skill_ready_again_glows_on_the_same_cell_so_the_glow_restarts()
    {
        StartModule();
        var a = _module.Settings.AddSkill("A")!;
        var b = _module.Settings.AddSkill("B")!;
        _images.Set(a.Id, Cell(CellR));
        _images.Set(b.Id, Cell(CellF));

        Publish(new SkillReady(a.Id, _clock.Now));
        Publish(new SkillReady(b.Id, _clock.Now));
        Publish(new SkillReady(a.Id, _clock.Now + TimeSpan.FromSeconds(1)));

        // The glow service keys glows by box: the second CellR glow replaces the first, CellF keeps its own.
        Assert.Equal(new[] { CellR, CellF, CellR }, _alerts.Glows.Select(g => g.Target));
    }

    [Fact]
    public void Using_a_skill_stops_only_that_skills_glow()
    {
        StartModule();
        var a = _module.Settings.AddSkill("A")!;
        var b = _module.Settings.AddSkill("B")!;
        _images.Set(a.Id, Cell(CellR));
        _images.Set(b.Id, Cell(CellF));

        Publish(new SkillReady(a.Id, _clock.Now));
        Publish(new SkillReady(b.Id, _clock.Now));
        Assert.Equal(new string?[] { a.Id, b.Id }, _alerts.GlowSkillIds); // each glow is tagged with its skill

        Publish(new SkillUsed(a.Id, _clock.Now + TimeSpan.FromSeconds(1)));

        Assert.Equal([a.Id], _alerts.CancelledGlows);
        Assert.Equal(2, _alerts.Banners.Count); // banner and sound are left alone
        Assert.Equal(1, _alerts.Sounds);
        Assert.Equal(2, _alerts.Flashes);
    }

    [Fact]
    public void Used_events_for_skills_that_are_not_watched_or_after_stop_are_ignored()
    {
        StartModule();
        var skill = _module.Settings.AddSkill("A")!;
        Publish(new SkillUsed("skill-notifier-99", _clock.Now));
        Assert.Empty(_alerts.CancelledGlows);

        _module.Stop();
        Publish(new SkillUsed(skill.Id, _clock.Now));
        Assert.Empty(_alerts.CancelledGlows);
    }

    [Fact]
    public void A_skills_glow_speed_comes_from_the_defaults_stays_in_range_and_goes_to_the_glow()
    {
        _alerts.GlowDefaults = new GlowTuning(1500, 0.5, 200, 150);
        StartModule();
        var skill = _module.Settings.AddSkill("A")!;
        Assert.Equal(150, skill.GlowSpeedPercent);

        skill.GlowSpeedPercent = 5000;
        Assert.Equal(AlertSettings.MaxGlowSpeedPercent, skill.GlowSpeedPercent);
        skill.GlowSpeedPercent = 1;
        Assert.Equal(AlertSettings.MinGlowSpeedPercent, skill.GlowSpeedPercent);

        skill.GlowSpeedPercent = 80;
        _images.Set(skill.Id, Cell(CellR));
        Publish(new SkillReady(skill.Id, _clock.Now));

        Assert.Equal(80, Assert.Single(_alerts.GlowTunings)!.SpeedPercent);
    }

    [Fact]
    public void A_new_skill_copies_the_glow_settings_for_all_skills_and_keeps_them()
    {
        _alerts.DefaultGlowStyle = GlowStyle.Orbit;
        _alerts.GlowDefaults = new GlowTuning(1500, 0.5, 200);
        StartModule();
        _module.Settings.GlowUntilUsedLimitSeconds = 30;
        var first = _module.Settings.AddSkill("First")!;

        _alerts.DefaultGlowStyle = GlowStyle.Radiate;
        _alerts.GlowDefaults = new GlowTuning(4000, 1, 0);
        _module.Settings.GlowUntilUsedLimitSeconds = 55;
        var second = _module.Settings.AddSkill("Second")!;
        second.GlowUntilUsed = true;
        _images.Set(first.Id, Cell(CellR));
        _images.Set(second.Id, Cell(CellF));

        Publish(new SkillReady(first.Id, _clock.Now));
        Publish(new SkillReady(second.Id, _clock.Now + TimeSpan.FromSeconds(1)));

        Assert.Equal(new GlowStyle?[] { GlowStyle.Orbit, GlowStyle.Radiate }, _alerts.GlowStyles);
        Assert.Equal(new GlowTuning?[] { new(1500, 0.5, 200), new(4000, 1, 0) }, _alerts.GlowTunings);
        Assert.Equal(new TimeSpan?[] { null, TimeSpan.FromSeconds(55) }, _alerts.GlowLengths);
        var saved = _section.Get<SkillNotifierSettings>().Skills; // stored in the skill's own entry
        Assert.Equal((1500, 30, true), (saved[0].GlowMilliseconds, saved[0].GlowUntilUsedSeconds, saved[0].HasOwnGlow));
    }

    [Fact]
    public void A_skill_saved_without_its_own_glow_gets_the_current_settings_and_keeps_a_picked_style()
    {
        _section.Set(new
        {
            skills = new[]
            {
                new { id = "skill-notifier-1", name = "Plain", glowStyle = (string?)null },
                new { id = "skill-notifier-2", name = "Picked", glowStyle = (string?)"orbit" },
            },
        });
        _alerts.DefaultGlowStyle = GlowStyle.Radiate;
        _alerts.GlowDefaults = new GlowTuning(1200, 0.6, 100);

        StartModule();

        var skills = _module.Settings.Skills;
        Assert.Equal(new GlowStyle?[] { GlowStyle.Radiate, GlowStyle.Orbit }, skills.Select(s => s.GlowStyle));
        Assert.All(skills, s => Assert.Equal((1200, 0.6, 100), (s.GlowMilliseconds, s.GlowIntensity, s.GlowStopFadeMilliseconds)));
    }

    [Fact]
    public void Stopped_module_ignores_events_and_restarts_cleanly()
    {
        StartModule();
        var skill = _module.Settings.AddSkill("A")!;
        _module.Stop();

        Publish(new SkillReady(skill.Id, _clock.Now));
        Assert.Empty(_alerts.Banners);

        _module.Start();
        Publish(new SkillReady(skill.Id, _clock.Now));
        Assert.Single(_alerts.Banners);
    }

    [Fact]
    public void Test_fires_the_skills_alerts()
    {
        StartModule();
        var skill = _module.Settings.AddSkill("A")!;
        _images.Set(skill.Id, Cell(CellR));

        _module.Test(skill);
        _module.Test(skill);

        Assert.Equal(2, _alerts.Banners.Count);
        Assert.Equal(2, _alerts.Flashes);
        Assert.Equal(2, _alerts.Sounds); // a test is not a frame: each one sounds
    }

    [Fact]
    public void Loads_saved_skills_and_saves_every_change()
    {
        var saved = new SkillNotifierSettings();
        var skill = saved.AddSkill("Saved")!;
        skill.PlaySound = false;
        skill.GlowColor = "#3BFF8C";
        _section.Set(saved);
        var loadCount = _section.SaveCount;

        StartModule();

        var loaded = Assert.Single(_module.Settings.Skills);
        Assert.Equal(("skill-notifier-1", "Saved", false, "#3BFF8C"), (loaded.Id, loaded.Name, loaded.PlaySound, loaded.GlowColor));
        Assert.Equal(2, _module.Settings.NextSkillNumber);
        Assert.Equal(loadCount + 1, _section.SaveCount); // one save: the glow settings copied into the older skill

        loaded.Name = "Renamed";
        Assert.Equal("Renamed", Assert.Single(_section.Get<SkillNotifierSettings>().Skills).Name);
        _module.Settings.AddSkill("Second");
        Assert.Equal(2, _section.Get<SkillNotifierSettings>().Skills.Count);
        _module.Settings.RemoveSkill(loaded);
        Assert.Equal("skill-notifier-2", Assert.Single(_section.Get<SkillNotifierSettings>().Skills).Id);
    }

    [Fact]
    public void Calibrated_flag_changes_do_not_save()
    {
        StartModule();
        var skill = _module.Settings.AddSkill("A")!;
        var before = _section.SaveCount;

        _images.Set(skill.Id, Cell(CellR));

        Assert.True(skill.IsCalibrated);
        Assert.Equal(before, _section.SaveCount);
    }

    [Fact]
    public void Settings_view_binds_to_the_settings()
    {
        RunOnSta(() =>
        {
            var module = new SkillNotifierModule();
            module.Initialize(new TestContext(_bus, _clock, new InMemorySettingsSection(SkillNotifierModule.ModuleId), _images, _alerts, _quickslots));
            var view = Assert.IsType<SkillNotifierSettingsView>(module.CreateSettingsView());
            Assert.Same(module.Settings, view.DataContext);
            Assert.IsAssignableFrom<UserControl>(view);
        });
    }

    [Fact]
    public void Glow_options_hide_with_the_glow_off_and_reset_copies_the_settings_for_all_skills()
    {
        RunOnSta(() =>
        {
            var settings = new SkillNotifierSettings();
            var skill = settings.AddSkill("A")!;
            skill.GlowStyle = GlowStyle.Orbit;
            skill.GlowColor = "#33B5FF";
            skill.GlowUntilUsed = true;
            var view = LaidOut(new SkillNotifierSettingsView(settings, _ => { }));
            foreach (var more in Descendants(view).OfType<Expander>().ToList())
            {
                more.IsExpanded = true; // a closed section builds nothing
            }
            view.UpdateLayout();
            var glowTab = Descendants(view).OfType<RadioButton>().Single(b => Equals(b.Content, "Glow"));
            glowTab.IsChecked = true;
            var reset = Descendants(view).OfType<Button>().Single(b => b.Name == "ResetTabButton");
            Assert.Equal("Reset glow", reset.Content);
            var options = Descendants(view).OfType<StackPanel>().Single(p => p.Name == "GlowOptions");

            skill.Glow = false;
            Assert.Equal(Visibility.Collapsed, options.Visibility);

            skill.Glow = true;
            Assert.Equal(Visibility.Visible, options.Visibility);
            reset.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Assert.Equal(GlowStyle.SoftGlow, skill.GlowStyle);
            Assert.Equal(AlertColor.DefaultGlow.ToHex(), skill.GlowColor);
            Assert.False(skill.GlowUntilUsed); // the default: after a time
        });
    }

    [Fact]
    public void Only_the_slider_for_how_the_glow_stops_shows()
    {
        RunOnSta(() =>
        {
            var settings = new SkillNotifierSettings();
            var skill = settings.AddSkill("A")!;
            var view = LaidOut(new SkillNotifierSettingsView(settings, _ => { }));
            var length = Descendants(view).OfType<DockPanel>().Single(p => p.Name == "LengthRow");
            var limit = Descendants(view).OfType<DockPanel>().Single(p => p.Name == "LimitRow");
            Assert.Equal((Visibility.Visible, Visibility.Collapsed), (length.Visibility, limit.Visibility));

            // The glow section comes first; the screen glow has its own pair further down.
            var use = Descendants(view).OfType<RadioButton>().First(b => Equals(b.Content, "Until used"));
            use.IsChecked = true;

            Assert.True(skill.GlowUntilUsed);
            Assert.Equal((Visibility.Collapsed, Visibility.Visible), (length.Visibility, limit.Visibility));

            Descendants(view).OfType<RadioButton>().First(b => Equals(b.Content, "Set time")).IsChecked = true;
            Assert.False(skill.GlowUntilUsed);
        });
    }

    [Fact]
    public void The_bar_shows_watched_skills_in_their_slots_and_selects_one_on_click()
    {
        RunOnSta(() =>
        {
            _quickslots.SetUp(15);
            var settings = new SkillNotifierSettings();
            var first = settings.AddSkill("First")!;
            first.Slot = new QuickslotSlot(0, 0);
            var second = settings.AddSkill("Second")!;
            second.Slot = new QuickslotSlot(1, 2);
            var gone = settings.AddSkill("Gone")!;
            gone.Slot = new QuickslotSlot(0, _quickslots.Columns);
            var view = LaidOut(new SkillNotifierSettingsView(settings, _ => { }, _quickslots));
            var cells = Descendants(view).OfType<UniformGrid>().Single(g => g.Name == "SlotGrid").Children.OfType<Button>().ToList();

            Assert.Equal(_quickslots.Columns * 2, cells.Count);
            Assert.Same(first, view.Selected);
            Assert.Contains(Descendants(view).OfType<Button>(), b => Equals(b.Content, "Gone"));

            cells[_quickslots.Columns + 2].RaiseEvent(new RoutedEventArgs(Button.ClickEvent));

            Assert.Same(second, view.Selected);
        });
    }

    [Fact]
    public void Undo_changes_brings_back_the_settings_the_page_opened_with()
    {
        RunOnSta(() =>
        {
            var settings = new SkillNotifierSettings();
            var skill = settings.AddSkill("Kept")!;
            var view = new SkillNotifierSettingsView(settings, _ => { });

            skill.Glow = false;
            skill.Name = "Changed";
            var added = settings.AddSkill("Added")!;
            view.UndoChanges();

            var back = Assert.Single(settings.Skills);
            Assert.Equal((skill.Id, "Kept", true), (back.Id, back.Name, back.Glow));
            Assert.NotEqual(added.Id, settings.AddSkill("Next")!.Id);
        });
    }

    [Fact]
    public void Undo_never_puts_one_characters_skills_into_another()
    {
        RunOnSta(() =>
        {
            var settings = new SkillNotifierSettings();
            settings.AddSkill("First character's");
            var view = new SkillNotifierSettingsView(settings, _ => { });

            var other = new SkillNotifierSettings();
            other.AddSkill("Second character's");
            settings.CopyFrom(other); // what switching character does
            view.UndoChanges();

            Assert.Equal("Second character's", Assert.Single(settings.Skills).Name);
        });
    }

    [Fact]
    public void Undo_after_a_character_switch_with_the_page_open_keeps_that_characters_skills()
    {
        RunOnSta(() =>
        {
            var settings = new SkillNotifierSettings();
            settings.AddSkill("First character's");
            var view = new SkillNotifierSettingsView(settings, _ => { });
            view.RaiseEvent(new RoutedEventArgs(FrameworkElement.LoadedEvent)); // the page is on screen

            var other = new SkillNotifierSettings();
            other.AddSkill("Second character's");
            settings.CopyFrom(other);
            view.UndoChanges();

            Assert.Equal("Second character's", Assert.Single(settings.Skills).Name);
        });
    }

    [Fact]
    public void Undoing_one_skill_leaves_the_others_as_they_are()
    {
        RunOnSta(() =>
        {
            var settings = new SkillNotifierSettings();
            var first = settings.AddSkill("First")!;
            var second = settings.AddSkill("Second")!;
            first.Slot = new QuickslotSlot(0, 0);
            var view = new SkillNotifierSettingsView(settings, _ => { });

            first.Name = "Changed";
            first.Glow = false;
            first.Slot = new QuickslotSlot(0, 1);
            second.Slot = new QuickslotSlot(0, 0); // takes the slot the first one left
            second.Name = "Also changed";
            view.Select(first);
            view.UndoSelectedSkill();

            Assert.Equal(("First", true), (first.Name, first.Glow));
            Assert.Equal(new QuickslotSlot(0, 1), first.Slot);
            Assert.Equal("Also changed", second.Name);
        });
    }

    [Fact]
    public void New_skills_copy_the_glow_defaults_and_apply_to_all_changes_existing_ones()
    {
        RunOnSta(() =>
        {
            var settings = new SkillNotifierSettings();
            var old = settings.AddSkill("Old")!;
            settings.GlowColor = "#33B5FF";
            settings.GlowOnSkipOnly = true;
            settings.GlowUntilUsed = true;
            var added = settings.AddSkill("New")!;

            Assert.Equal(("#33B5FF", true, true), (added.GlowColor, added.GlowOnSkipOnly, added.GlowUntilUsed));
            Assert.False(old.GlowUntilUsed);

            var view = new SkillNotifierSettingsView(settings, _ => { });
            view.ApplyToAll(GlowSetting.Color);
            view.ApplyToAll(GlowSetting.Stops);

            Assert.Equal(("#33B5FF", false, true), (old.GlowColor, old.GlowOnSkipOnly, old.GlowUntilUsed));
        });
    }

    private static T LaidOut<T>(T view)
        where T : FrameworkElement
    {
        view.Measure(new Size(600, 2000));
        view.Arrange(new Rect(0, 0, 600, 2000));
        view.UpdateLayout();
        return view;
    }

    [Fact]
    public void The_pencil_opens_the_name_for_editing()
    {
        RunOnSta(() =>
        {
            var settings = new SkillNotifierSettings();
            settings.AddSkill("Old name");
            var view = new SkillNotifierSettingsView(settings, _ => { });
            view.Measure(new Size(600, 2000));
            view.Arrange(new Rect(0, 0, 600, 2000));
            view.UpdateLayout();
            var pencil = Descendants(view).OfType<Button>().Single(b => Equals(b.ToolTip, "Rename"));
            var box = Descendants(view).OfType<TextBox>().Single(b => b.Name == "NameBox");
            Assert.Equal(Visibility.Collapsed, box.Visibility);

            pencil.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));

            Assert.Equal(Visibility.Visible, box.Visibility);
        });
    }

    [Fact]
    public void Apply_to_all_copies_only_that_setting_to_every_skill()
    {
        RunOnSta(() =>
        {
            var settings = new SkillNotifierSettings();
            var alerts = new FakeAlertServices { DefaultGlowStyle = GlowStyle.Orbit, GlowDefaults = new GlowTuning(1500, 0.5, 200) };
            var skills = new[] { settings.AddSkill("A")!, settings.AddSkill("B")! };
            var view = new SkillNotifierSettingsView(settings, _ => { }, alerts: alerts);

            view.ApplyToAll(GlowSetting.Length);
            Assert.All(skills, s => Assert.Equal(1500, s.GlowMilliseconds));
            Assert.All(skills, s => Assert.Null(s.GlowStyle)); // nothing else changes

            view.ApplyToAll(GlowSetting.Style);
            view.ApplyToAll(GlowSetting.Strength);
            view.ApplyToAll(GlowSetting.FadeWhenUsed);
            Assert.All(skills, s => Assert.Equal(
                (GlowStyle.Orbit, 0.5, 200), (s.GlowStyle!.Value, s.GlowIntensity, s.GlowStopFadeMilliseconds)));
        });
    }

    [Fact]
    public void The_screen_glow_defaults_card_lists_its_rows_like_a_skills_and_swaps_at_most_with_length()
    {
        RunOnSta(() =>
        {
            var settings = new SkillNotifierSettings();
            var view = LaidOut(new SkillNotifierSettingsView(settings, _ => { }, alerts: new FakeAlertServices()));
            var card = (DependencyObject)((System.Windows.Controls.ContentControl)view.FindName("ScreenGlowHost")).Content;
            static IEnumerable<DependencyObject> Logical(DependencyObject root) =>
                LogicalTreeHelper.GetChildren(root).OfType<DependencyObject>().SelectMany(c => Logical(c).Prepend(c));
            string[] labels = ["Pattern", "Motion", "When", "Lasts", "At most", "Length", "Strength", "Fade"];
            var shown = Logical(card).OfType<System.Windows.Controls.TextBlock>()
                .Where(t => labels.Contains(t.Text)).Select(t => t.Text).ToList();
            Assert.Equal(labels, shown);

            bool Visible(string label) => Logical(card).OfType<System.Windows.Controls.TextBlock>()
                .Single(t => t.Text == label).Parent is UIElement { Visibility: Visibility.Visible };
            Assert.True(Visible("Length"));
            Assert.False(Visible("At most"));

            ((FrameworkElement)card).RaiseEvent(new RoutedEventArgs(FrameworkElement.LoadedEvent)); // it follows the settings once shown
            settings.ScreenGlowUntilUsed = true;

            Assert.False(Visible("Length"));
            Assert.True(Visible("At most"));
        });
    }

    [Fact]
    public void The_glow_tab_of_a_burst_swaps_between_its_early_warning_and_its_ready_options()
    {
        RunOnSta(() =>
        {
            var settings = new SkillNotifierSettings();
            var burst = settings.ReadyChecks.First();
            burst.Enabled = true;
            burst.Glow = true;
            var view = LaidOut(new SkillNotifierSettingsView(settings, _ => { }, alerts: new FakeAlertServices()));
            view.Select(burst);
            view.UpdateLayout();
            var detail = (DependencyObject)((System.Windows.Controls.ContentControl)view.FindName("DetailHost")).Content;
            T Part<T>(string name) where T : class => (T)(object)LogicalTreeHelper.FindLogicalNode(detail, name);

            // A burst opens on the Ready tab.
            Assert.Equal(Visibility.Collapsed, Part<UIElement>("GlowLeadRow").Visibility);
            Assert.Equal(Visibility.Visible, Part<UIElement>("GlowReady").Visibility);

            var early = Part<System.Windows.Controls.Panel>("GlowSubTabs").Children.OfType<System.Windows.Controls.RadioButton>().First();
            early.IsChecked = true;

            Assert.Equal(Visibility.Visible, Part<UIElement>("GlowLeadRow").Visibility);
            Assert.Equal(Visibility.Collapsed, Part<UIElement>("GlowReady").Visibility);
        });
    }

    private static IEnumerable<DependencyObject> Descendants(DependencyObject root)
    {
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
        {
            var child = VisualTreeHelper.GetChild(root, i);
            yield return child;
            foreach (var deeper in Descendants(child))
            {
                yield return deeper;
            }
        }
    }

    private static TemplateImageData Cell(ClientRect source) =>
        FakeTemplateImages.Solid(source.Width, source.Height, 10, 20, 30) with { Source = source };

    private void StartModule()
    {
        _module.Initialize(new TestContext(_bus, _clock, _section, _images, _alerts, _quickslots));
        _module.Start();
    }

    private void Publish(IOverlayEvent evt)
    {
        _bus.Publish(evt);
        _dispatcher.RunPending();
    }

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

public class SkillNotifierSettingsTests
{
    [Fact]
    public void Added_skills_get_new_ids_that_are_never_reused()
    {
        var settings = new SkillNotifierSettings();
        var a = settings.AddSkill("A")!;
        var b = settings.AddSkill("  ")!;
        Assert.Equal(("skill-notifier-1", "skill-notifier-2"), (a.Id, b.Id));
        Assert.Equal(WatchedSkill.DefaultName, b.Name);

        settings.RemoveSkill(b);
        Assert.Equal("skill-notifier-3", settings.AddSkill("C")!.Id);
    }

    [Fact]
    public void Defaults_are_banner_sound_and_a_gold_glow()
    {
        var skill = new SkillNotifierSettings().AddSkill("A")!;
        Assert.True(skill.ShowBanner && skill.PlaySound && skill.Glow);
        Assert.Equal(AlertColor.DefaultGlow, skill.Color);
    }

    [Fact]
    public void Glow_colors_are_normalized_and_bad_text_keeps_the_old_one()
    {
        var skill = new WatchedSkill();
        skill.GlowColor = " 33b5ff ";
        Assert.Equal("#33B5FF", skill.GlowColor);
        skill.GlowColor = "blue-ish";
        Assert.Equal("#33B5FF", skill.GlowColor);
    }

    [Fact]
    public void Loading_drops_skills_without_a_usable_id_and_repeats()
    {
        var section = new InMemorySettingsSection(SkillNotifierModule.ModuleId);
        section.Set(new
        {
            nextSkillNumber = 1,
            skills = new object[]
            {
                new { id = "skill-notifier-4", name = "Keep" },
                new { id = "skill-notifier-4", name = "Repeat" },
                new { id = "fatal", name = "Foreign" },
                new { id = "", name = "Empty" },
                new { id = "skill-notifier-2", name = "Also", glowColor = "nope", glowStyle = "confetti" },
                new { id = "skill-notifier-3", name = "Styled", glowColor = "#FFFFFF", glowStyle = "radiate" },
            },
        });

        var settings = new SkillNotifierSettings();
        settings.CopyFrom(section.Get<SkillNotifierSettings>());

        Assert.Equal(new[] { "Keep", "Also", "Styled" }, settings.Skills.Select(s => s.Name));
        Assert.Equal(AlertColor.DefaultGlow.ToHex(), settings.Skills[1].GlowColor);
        Assert.Null(settings.Skills[0].GlowStyle); // missing: copied from the settings for all skills when the module loads it
        Assert.Null(settings.Skills[1].GlowStyle); // unknown: the same
        Assert.Equal(GlowStyle.Radiate, settings.Skills[2].GlowStyle);
        Assert.Equal(5, settings.NextSkillNumber); // past the highest id in use
    }

    [Fact]
    public void The_style_box_value_maps_to_the_skills_style()
    {
        var skill = new WatchedSkill();
        Assert.Null(skill.GlowStyleChoice);
        skill.GlowStyleChoice = "Orbit";
        Assert.Equal(GlowStyle.Orbit, skill.GlowStyle);
        skill.GlowStyleChoice = "OrbitTwin";
        Assert.Equal(GlowStyle.OrbitTwin, skill.GlowStyle);
        skill.GlowStyleChoice = "RadiateSquarePulse";
        Assert.Equal(GlowStyle.RadiateSquarePulse, skill.GlowStyle);
        Assert.Equal(
            new[] { "SoftGlow", "Radiate", "RadiateSquarePulse", "Orbit", "OrbitTwin", "LockOn", "ShineSweep", "ThinRipples", "Sparkle", "RadarSweep", "ScanLine", "NeonFlicker", "ConfettiBurst" },
            WatchedSkill.GlowStyleOptions.Select(o => o.Value));
    }

    [Fact]
    public void The_list_is_capped()
    {
        var settings = new SkillNotifierSettings();
        for (var i = 0; i < SkillNotifierSettings.MaxSkills; i++)
        {
            Assert.NotNull(settings.AddSkill($"S{i}"));
        }
        Assert.Null(settings.AddSkill("one too many"));
    }
}
