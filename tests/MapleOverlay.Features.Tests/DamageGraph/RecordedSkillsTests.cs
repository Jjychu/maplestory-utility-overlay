using System.Text.Json;
using MapleOverlay.Core;
using MapleOverlay.Core.Alerts;
using MapleOverlay.Core.Events;
using MapleOverlay.Core.Settings;
using MapleOverlay.Features.DamageGraph;
using MapleOverlay.Features.DamageGraph.Graph;
using MapleOverlay.TestSupport;

namespace MapleOverlay.Features.Tests.DamageGraph;

/// <summary>The module's own list: what is saved, what it asks to have watched and what of it reaches a fight.</summary>
public class RecordedSkillsTests
{
    private static readonly QuickslotSlot A = new(0, 1), B = new(1, 4), C = new(0, 9);

    private readonly FakeClock _clock = new(TimeSpan.FromSeconds(100));
    private readonly ManualUiDispatcher _dispatcher = new();
    private readonly EventBus _bus;
    private readonly Store _store = new();
    private readonly Context _context;
    private DamageGraphModule _module;

    public RecordedSkillsTests()
    {
        _bus = new EventBus(_dispatcher);
        _context = new Context(_bus, _clock);
        _module = NewModule();
    }

    private DamageGraphModule NewModule()
    {
        var module = new DamageGraphModule(_store, () => new NoTicker());
        module.Initialize(_context);
        module.ShortestSeconds = 0; // the fights here last a moment
        module.RecordBossFights = true;
        return module;
    }

    [Fact]
    public void The_bursts_and_origin_are_picked_here_and_left_to_the_skill_notifier_where_it_has_them()
    {
        _module.SetBurstSlot(RecordedSkill.BurstId, A, null);
        _module.SetBurstSlot(RecordedSkill.MiniBurstId, B, null);
        _module.SetBurstSlot(RecordedSkill.OriginId, C, null);
        Assert.Equal([("damage-graph-burst", A, true), ("damage-graph-mini-burst", B, true), ("damage-graph-origin", C, false)],
            _module.QuickslotWatches.Select(w => (w.SkillId, w.Slot!.Value, w.NoFlash)));
        Assert.All(_module.QuickslotWatches, w => Assert.True(w.RecordOnly));

        // Under the ids the graph knows them by, and told apart by the number on the burst's slot.
        var fight = Fight(at => new SkillUsed("damage-graph-origin", at), at => new SkillUsed("damage-graph-burst", at), at => new CooldownRead("damage-graph-burst", TimeSpan.FromSeconds(109), at));
        Assert.Equal(["damage-graph-origin", "skill-notifier-burst"], fight.Marks.Select(m => m.Id));

        _context.Others = [new WatchedFeature("Skill Notifier", true, [new WatchedItem("skill-notifier-burst", "Burst", C)])];
        Assert.Equal(["damage-graph-mini-burst", "damage-graph-origin"], _module.QuickslotWatches.Select(w => w.SkillId));
        _context.Others = [new WatchedFeature("Skill Notifier", false, [new WatchedItem("skill-notifier-burst", "Burst", C)])];
        Assert.Equal(3, NewModule().QuickslotWatches.Count); // it is saved
        _module.ClearBurstSlot(RecordedSkill.BurstId);
        Assert.Equal(2, NewModule().QuickslotWatches.Count);
    }

    [Fact]
    public void A_skill_on_the_slot_of_origin_or_ascent_drops_off_the_skills()
    {
        var onOrigin = _module.AddSkill(A, null)!.Id;
        var onAscent = _module.AddSkill(B, null)!.Id;
        _module.SetBurstSlot(RecordedSkill.OriginId, A, null);
        _module.SetBurstSlot(RecordedSkill.AscentId, B, null);
        _context.Others = [new WatchedFeature("Skill Notifier", true, [new WatchedItem("skill-notifier-1", "Orbit", A)])];

        Assert.Equal([RecordedSkill.OriginId, RecordedSkill.AscentId], _module.AllSkills.Select(s => s.Id));
        Assert.Equal([(2, RecordedSkill.OriginId)], Uses(Fight(Used("skill-notifier-1"), Used(RecordedSkill.OriginId))));

        // Still in the list: it is back once the slot is free.
        _module.ClearBurstSlot(RecordedSkill.OriginId);
        _module.ClearBurstSlot(RecordedSkill.AscentId);
        Assert.Equal([onOrigin, onAscent], _module.AllSkills.Select(s => s.Id));
    }

    [Fact]
    public void An_ascent_is_told_by_its_three_charges_also_one_saved_without_them()
    {
        _module.SetBurstSlot(RecordedSkill.AscentId, A, null);
        Assert.Empty(_module.QuickslotWatches);
        Assert.Equal([new ChargeWatch(RecordedSkill.AscentId, A, 3)], _module.ChargeWatches);

        // As it was saved before this was known.
        var saved = _context.Settings.Get<RecordedSkillsSettings>();
        Assert.Single(saved.Bursts).HasCharges = false;
        _context.Settings.Set(saved);
        Assert.Equal([new ChargeWatch(RecordedSkill.AscentId, A, 3)], NewModule().ChargeWatches);
        Assert.Empty(NewModule().QuickslotWatches);

        // Its count tells its uses, its slot going dark doesn't.
        var fight = Fight(Charge(RecordedSkill.AscentId), Used(RecordedSkill.AscentId), Charge(RecordedSkill.AscentId));
        Assert.Equal([RecordedSkill.AscentId, RecordedSkill.AscentId], Uses(fight).Select(u => u.Item2));

        // Several at one moment, as after the bar was hidden, are all kept.
        var now = TimeSpan.Zero;
        var together = Fight(at => new ChargeUsed(RecordedSkill.AscentId, now = at), _ => new ChargeUsed(RecordedSkill.AscentId, now), _ => new ChargeUsed(RecordedSkill.AscentId, now));
        Assert.Equal(3, Uses(together).Count(u => u.Item2 == RecordedSkill.AscentId));
        Assert.Single(Uses(together).Select(u => u.Item1).Distinct());
    }

    [Fact]
    public void What_another_feature_has_on_can_be_left_out_of_fights()
    {
        var janus = new WatchedItem("summon-janus", "Janus", A, IsBuff: true);
        var orbit = new WatchedItem("skill-notifier-1", "Orbit", B);
        _context.Others = [new WatchedFeature("Summon Notifier", true, [janus]), new WatchedFeature("Skill Notifier", true, [orbit])];
        SavedFight Played() => Fight(at => new SkillUsed(janus.Id, at), at => new BuffAppeared(janus.Id, at), at => new SkillUsed(orbit.Id, at));
        Assert.Equal([janus.Id, janus.Id, orbit.Id], Played().Marks.Select(m => m.Id));

        _module.LeaveOut(janus.Id);
        Assert.Equal([orbit.Id], Played().Marks.Select(m => m.Id));
        Assert.Equal(["summon-janus"], NewModule().LeftOut); // it is saved
        var row = OtherRecording.Find(_module.OtherFeatures, [], [], _module.LeftOut)[0];
        Assert.Equal((OtherRecording.Off.LeftOut, true), (row.Why!.Value, row.CanRecord));

        _module.LeaveOut(orbit.Id);
        _module.AddSkill(B, null); // its slot is free for one of the graph's own
        Assert.Equal([_module.Skills[0].Id], Fight(at => new SkillUsed(orbit.Id, at), at => new SkillUsed(_module.Skills[0].Id, at)).Marks.Select(m => m.Id));

        Assert.True(_module.Record(janus));
        Assert.Empty(_module.Buffs); // recorded as before, not a second time
        Assert.Equal([janus.Id, janus.Id], Played().Marks.Select(m => m.Id));
    }

    [Fact]
    public void A_fight_says_whose_it_is_by_the_apps_own_id()
    {
        Assert.Null(Fight().Character);

        var characters = new Characters();
        _context.Character = characters;
        var module = NewModule();
        characters.Select("two");
        module.Start();
        _bus.Publish(new BossFightStarted(_clock.Now));
        _bus.Publish(new BossHpRead(100, _clock.Now));
        _clock.AdvanceSeconds(20);
        _bus.Publish(new BossHpRead(50, _clock.Now));
        _bus.Publish(new BossFightEnded(_clock.Now));
        _dispatcher.RunPending();
        module.Stop();

        Assert.Equal("two", _store.Saved[^1].Character);
    }

    /// <summary>Records a boss fight in which <paramref name="events"/> happen, one a second, and returns what was saved.</summary>
    private SavedFight Fight(params Func<TimeSpan, IOverlayEvent>[] events)
    {
        _module.Start();
        _bus.Publish(new BossFightStarted(_clock.Now));
        _bus.Publish(new BossHpRead(100, _clock.Now));
        foreach (var evt in events)
        {
            _clock.AdvanceSeconds(1);
            _bus.Publish(evt(_clock.Now));
        }
        _clock.AdvanceSeconds(1);
        _bus.Publish(new BossHpRead(1, _clock.Now));
        _bus.Publish(new BossFightEnded(_clock.Now));
        _dispatcher.RunPending();
        _module.Stop();
        return _store.Saved[^1];
    }

    private static IEnumerable<(double, string?)> Uses(SavedFight fight) =>
        fight.Marks.Where(m => m.Type == FightMarkTypes.SkillUsed).Select(m => (m.Seconds, m.Id));

    private static Func<TimeSpan, IOverlayEvent> Used(string id) => at => new SkillUsed(id, at);

    private static Func<TimeSpan, IOverlayEvent> Charge(string id) => at => new ChargeUsed(id, at);

    [Fact]
    public void A_skill_is_watched_by_its_slot_and_one_with_charges_only_by_its_count()
    {
        var picture = FakeTemplateImages.Solid(32, 32, 10, 20, 30);
        var plain = _module.AddSkill(A, picture)!;
        var ascent = _module.AddSkill(B, null)!;
        _module.SetHasCharges(ascent, true);

        Assert.Equal(["damage-graph-1", "damage-graph-2"], _module.Skills.Select(s => s.Id));
        var watch = Assert.Single(_module.QuickslotWatches);
        Assert.Equal((plain.Id, A, true), (watch.SkillId, watch.Slot!.Value, watch.RecordOnly));
        Assert.Equal(picture.Bgra.ToArray(), watch.Icon!.Bgra.ToArray());
        Assert.Equal([new ChargeWatch(ascent.Id, B, 3)], _module.ChargeWatches);
        _module.SetMostCharges(ascent, 5);
        Assert.Equal([new ChargeWatch(ascent.Id, B, 5)], _module.ChargeWatches);
        _module.SetMostCharges(ascent, 0);
        Assert.Equal(1, ascent.MostCharges);
        Assert.False(_module.OwnsChargeIcon("charge-1"));

        _module.SetHasCharges(ascent, false);
        Assert.Empty(_module.ChargeWatches);
        Assert.Equal([A, B], _module.QuickslotWatches.Select(w => w.Slot!.Value));
    }

    [Fact]
    public void Every_change_is_saved_and_tells_the_app()
    {
        var told = 0;
        _module.QuickslotWatchesChanged += (_, _) => told++;
        _module.ChargeWatchesChanged += (_, _) => told++;
        var skill = _module.AddSkill(A, null)!;
        _module.AddSkill(B, null);
        _module.RenameSkill(skill, "  Rally ");
        _module.RenameSkill(skill, "   "); // not a name
        _module.SetSkillSlot(skill, C, FakeTemplateImages.Solid(2, 2, 1, 2, 3));
        _module.SetHasCharges(skill, true);
        Assert.Equal(10, told);

        var again = NewModule();
        Assert.Equal([("damage-graph-1", "Rally", C, true), ("damage-graph-2", "Skill 2", B, false)], again.Skills.Select(s => (s.Id, s.Name, s.Slot!.Value, s.HasCharges)));
        Assert.Equal(2, again.Skills[0].Picture!.ToImage()!.Width);

        _module.RemoveSkill(skill);
        Assert.Equal("damage-graph-2", Assert.Single(NewModule().Skills).Id);
    }

    [Fact]
    public void The_list_has_room_for_so_many()
    {
        for (var i = 0; i < DamageGraphModule.MaxSkills; i++)
        {
            Assert.NotNull(_module.AddSkill(new QuickslotSlot(0, i), null));
        }
        Assert.Null(_module.AddSkill(B, null));
    }

    [Fact]
    public void Each_character_has_its_own_list_and_no_id_is_given_twice()
    {
        var character = new Characters();
        _context.Character = character;
        var module = NewModule();
        module.AddSkill(A, null);
        module.AddSkill(B, null);
        module.RemoveSkill(module.Skills[1]);
        var redrawn = 0;
        module.SkillsChanged += (_, _) => redrawn++;

        character.Select("two");
        Assert.Empty(module.Skills);
        Assert.Equal(1, redrawn);
        Assert.Equal("damage-graph-3", module.AddSkill(C, null)!.Id);

        character.Select("one");
        Assert.Equal("damage-graph-1", Assert.Single(module.Skills).Id);
    }

    [Fact]
    public void What_else_is_in_the_modules_settings_stays()
    {
        var character = new Characters();
        _context.Character = character;
        _context.Settings.Set(new Dictionary<string, JsonElement> { ["other"] = JsonSerializer.SerializeToElement("combined") });
        NewModule().AddSkill(A, null);
        _context.Character = null; // both in one section
        NewModule().AddSkill(A, null);

        var saved = _context.Settings.Get<Dictionary<string, JsonElement>>();
        Assert.Equal("combined", saved["other"].GetString());
        Assert.Equal(3, saved["nextNumber"].GetInt32());
        Assert.Equal(1, saved["skills"].GetArrayLength());
    }

    [Fact]
    public void Own_skills_are_recorded_with_their_names_by_slot_or_by_charges()
    {
        var plain = _module.AddSkill(A, null)!;
        var ascent = _module.AddSkill(B, null)!;
        _module.SetHasCharges(ascent, true);
        _module.RenameSkill(ascent, "Ascent");

        var fight = Fight(
            at => new ChargeCountRead("charge-1", 4, at), Used(plain.Id), Charge(ascent.Id), at => new ChargeCountRead("charge-1", 3, at), Charge(ascent.Id));

        Assert.Equal([(2, plain.Id), (3, ascent.Id), (5, ascent.Id)], Uses(fight));
        Assert.Equal(new Dictionary<string, string> { [plain.Id] = "Skill 1", [ascent.Id] = "Ascent" }, fight.Names);
    }

    private static Func<TimeSpan, IOverlayEvent> Count(string id, int count) => at => new ChargeCountRead(id, count, at);

    [Fact]
    public void Another_features_count_tells_a_use_each_time_it_goes_down_by_one()
    {
        _context.Others =
        [
            new WatchedFeature("Skill Notifier", true, [new WatchedItem("skill-notifier-1", "Orbit", A)]),
            new WatchedFeature("Charge Tracker", true, [new WatchedItem("charge-1", "Stacks", A, TicksDown: true), new WatchedItem("charge-2", "Off", B, IsOn: false, TicksDown: true)]),
        ];
        var fight = Fight(
            Count("charge-1", 3), Count("charge-1", 2), Used("skill-notifier-1"), Count("charge-1", 1), // the count is what tells
            Count("charge-1", 8), Count("charge-1", 0), Count("charge-2", 2), Count("charge-2", 1), Count("charge-3", 2), Count("charge-3", 1));
        Assert.Equal([(2, "charge-1"), (4, "charge-1")], Uses(fight));
        Assert.Equal("Stacks", fight.Names!["charge-1"]);

        // Nothing is known of what happened while the bar was hidden.
        Assert.Empty(Uses(Fight(Count("charge-1", 2), at => new QuickslotBarHidden(at), at => new QuickslotBarShown(at), Count("charge-1", 1))));
    }

    [Fact]
    public void A_buff_no_feature_names_is_not_recorded()
    {
        _context.Others = [new WatchedFeature("Charge Tracker", true, [])];
        var fight = Fight(at => new BuffAppeared("charge-2", at), Count("charge-2", 1), Count("charge-2", 0), at => new BuffDisappeared("charge-2", at));
        Assert.Empty(Uses(fight));
        Assert.DoesNotContain(fight.Marks, m => m.Id == "charge-2");
    }

    [Fact]
    public void A_slot_another_feature_watches_too_is_recorded_once_under_the_other_features_id()
    {
        var own = _module.AddSkill(A, null)!.Id;
        _context.Others =
        [
            new WatchedFeature("Skill Notifier", true, [new WatchedItem("skill-notifier-1", "Orbit", A), new WatchedItem("skill-notifier-2", "Orbit II", A)]),
            new WatchedFeature("Summon Notifier", true, [new WatchedItem("summon-1", "Fountain", A), new WatchedItem("summon-2", "Janus")]),
        ];

        var fight = Fight(Used("skill-notifier-1"), Used(own), Used("summon-1"), Used("skill-notifier-2"), at => new BuffAppeared("summon-2", at));

        Assert.Equal([(1, "skill-notifier-1"), (4, "skill-notifier-2")], Uses(fight));
        Assert.Equal(
            new Dictionary<string, string> { ["skill-notifier-1"] = "Orbit", ["skill-notifier-2"] = "Orbit II", ["summon-2"] = "Janus" }, fight.Names);
    }

    [Fact]
    public void A_feature_that_is_off_leaves_the_slot_to_the_own_skill()
    {
        var own = _module.AddSkill(A, null)!.Id;
        _context.Others = [new WatchedFeature("Skill Notifier", false, [new WatchedItem("skill-notifier-1", "Orbit", A)])];

        Assert.Equal([(1, own)], Uses(Fight(Used(own))));
    }

    [Fact]
    public void A_skill_with_charges_is_not_also_counted_by_another_feature_seeing_its_slot_go_dark()
    {
        var own = _module.AddSkill(A, null)!;
        _module.SetHasCharges(own, true);
        _context.Others = [new WatchedFeature("Skill Notifier", true, [new WatchedItem("skill-notifier-1", "Ascent", A), new WatchedItem("skill-notifier-2", "Orbit", B)])];

        var fight = Fight(
            Used("skill-notifier-1"), Charge(own.Id), Used("skill-notifier-2"),
            at => new SkillReady("skill-notifier-1", at), at => new SkillReady("skill-notifier-1", at, Skipped: true));

        Assert.Equal([(2, own.Id), (3, "skill-notifier-2")], Uses(fight));
    }

    [Fact]
    public void An_own_buff_is_boxed_in_the_buff_bar_saved_and_recorded_with_its_name()
    {
        Assert.Empty(_module.CalibrationRequirements.Icons);
        var told = 0;
        _module.RecordedBuffsChanged += (_, _) => told++;
        var skill = _module.AddSkill(A, null)!;
        var buff = _module.AddBuff()!;
        _module.RenameBuff(buff, " Holy ");

        Assert.Equal(("damage-graph-1", "damage-graph-buff-2"), (skill.Id, buff.Id));
        Assert.Equal(3, told);
        var icon = Assert.Single(_module.CalibrationRequirements.Icons);
        Assert.Equal((buff.Id, "Holy Icon"), (icon.IconId, icon.DisplayName));
        Assert.Equal(["buff-bar", "buff-favorites"], icon.SearchRegionIds);
        Assert.True(_module.OwnsBuffIcon(buff.Id));
        Assert.False(_module.OwnsBuffIcon("summon-1"));
        Assert.Equal([buff.Id], NewModule().RecordedBuffIds);

        var fight = Fight(at => new BuffAppeared(buff.Id, at), at => new BuffDisappeared(buff.Id, at));
        Assert.Equal([(1, buff.Id), (2, buff.Id)], fight.Marks.Select(m => (m.Seconds, m.Id)));
        Assert.Equal("Holy", fight.Names[buff.Id]);

        _module.RemoveBuff(buff);
        Assert.Empty(NewModule().Buffs);
    }

    [Fact]
    public void What_is_off_elsewhere_is_recorded_only_once_it_is_taken_into_the_own_list()
    {
        var skill = new WatchedItem("skill-notifier-1", "Orbit", null, IsOn: false, OffSlot: B, Picture: FakeTemplateImages.Solid(2, 2, 1, 2, 3));
        var summon = new WatchedItem("summon-1", "Fountain", IsOn: false, IsBuff: true);
        var burst = new WatchedItem("skill-notifier-miniburst-one", "Mini Burst Buff", IsOn: false, IsBuff: true);
        _context.Others = [new WatchedFeature("Skill Notifier", true, [skill, burst]), new WatchedFeature("Summon Notifier", true, [summon])];
        SavedFight Seen() => Fight(at => new BuffAppeared(summon.Id, at), at => new BuffAppeared(burst.Id, at), at => new BuffAppeared("unknown", at));
        Assert.Equal([burst.Id], Seen().Marks.Select(m => m.Id));

        Assert.True(_module.Record(skill));
        Assert.True(_module.Record(summon));
        Assert.False(_module.Record(summon)); // already there

        var own = Assert.Single(_module.Skills);
        Assert.Equal(("Orbit", B, 2), (own.Name, own.Slot!.Value, own.Picture!.Width));
        Assert.Equal(summon.Id, Assert.Single(_module.CalibrationRequirements.Icons).IconId); // the icon it has already
        Assert.Equal([summon.Id, burst.Id], Seen().Marks.Select(m => m.Id));
    }

    [Fact]
    public void The_list_says_what_the_other_features_record_and_what_of_the_rest_it_can_take()
    {
        var own = new RecordedSkill { Id = "damage-graph-1", Name = "Mine", Slot = C };
        WatchedFeature[] features =
        [
            new("Skill Notifier", true,
            [
                new WatchedItem("skill-notifier-1", "On", A), new WatchedItem("skill-notifier-2", "Its other look", IsOn: false, OffSlot: A),
                new WatchedItem("skill-notifier-3", "Off", IsOn: false, OffSlot: B), new WatchedItem("skill-notifier-4", "No slot", IsOn: false),
                new WatchedItem("skill-notifier-5", "Mine too", C), new WatchedItem("skill-notifier-burst", "Burst", IsOn: false, OffSlot: new QuickslotSlot(1, 1)),
                new WatchedItem("skill-notifier-burst-one", "Burst Buff", IsBuff: true),
            ]),
            new("Summon Notifier", false, [new WatchedItem("summon-1", "Fountain", IsBuff: true), new WatchedItem("summon-2", "Janus", IsBuff: true)]),
        ];

        var list = OtherRecording.Find(features, [own], [new RecordedBuff { Id = "summon-2", Name = "Janus" }]);

        Assert.Equal(
            [("On", null, false), ("Its other look", OtherRecording.Off.SlotRecorded, false), ("Off", OtherRecording.Off.SwitchedOff, true),
                ("No slot", OtherRecording.Off.SwitchedOff, false), ("Fountain", (OtherRecording.Off?)OtherRecording.Off.SwitchedOff, true)],
            list.Select(o => (o.Item.Name, o.Why, o.CanRecord)));
    }

    // Ring of Restraint

    private readonly Characters _characters = new();

    private DamageGraphModule Playing()
    {
        _context.Character = _characters;
        return _module = NewModule(); // the one that records in Fight
    }

    private void Box(string id) => ((FakeTemplateImages)_context.TemplateImages).Set(id, FakeTemplateImages.Solid(2, 2, 1, 2, 3));

    private void Picked(DamageGraphModule module, string character, string? ror)
    {
        var options = _context.Settings.Get<DamageGraphSettings>().Graph;
        options.Stats[character] = new StatChoices { Ror = ror };
        module.SaveOptions(options);
    }

    private StatChoices Choices(string character) => _context.Settings.Get<DamageGraphSettings>().Graph.Stats[character];

    [Fact]
    public void A_ring_of_restraint_boxed_for_one_character_is_recorded_for_every_character()
    {
        var module = Playing();
        var ring = module.AddBuff()!;
        module.RenameBuff(ring, "RoR4");
        Box(ring.Id);

        _characters.Select("two");

        var given = Assert.Single(module.Buffs);
        Assert.Equal((ring.Id, "Ring of Restraint"), (given.Id, given.Name));
        Assert.Equal([ring.Id], module.RecordedBuffIds);
        Assert.Equal(ring.Id, Assert.Single(module.CalibrationRequirements.Icons).IconId);
        var fight = Fight(at => new BuffAppeared(ring.Id, at));
        Assert.Equal("Ring of Restraint", fight.Names[ring.Id]);

        module.RemoveBuff(given);
        _characters.Select("one");
        Assert.Equal("RoR4", Assert.Single(module.Buffs).Name); // its own stays as it was
        _characters.Select("two");
        Assert.Empty(module.Buffs); // deleted, so not given again
        Assert.Empty(NewModule().Buffs);
    }

    [Fact]
    public void A_character_with_a_ring_of_its_own_is_given_no_second_one()
    {
        var module = Playing();
        _characters.Select("two");
        var own = module.AddBuff()!; // before there is a shared one
        module.RenameBuff(own, "Restraint");
        Box(own.Id);
        _characters.Select("three");
        Assert.Equal(own.Id, Assert.Single(module.Buffs).Id);

        _context.Others = [new WatchedFeature("Skill Notifier", true, [new WatchedItem("skill-notifier-7", "RoR", IsBuff: true)])];
        _characters.Select("four");
        Assert.Empty(module.Buffs);
    }

    [Fact]
    public void The_ring_picked_in_stats_before_is_shared_once_its_box_is_known()
    {
        var module = Playing();
        Picked(module, "other", "summon-6");
        Picked(module, "one", null);
        Assert.Empty(module.Buffs); // no box for it yet

        Box("summon-6");

        Assert.Equal("summon-6", Assert.Single(module.Buffs).Id);
        Assert.Equal("summon-6", Choices("one").Ror); // saved before there was a ring
    }

    [Fact]
    public void An_icon_picked_as_ring_of_restraint_in_stats_is_the_shared_one_from_then_on()
    {
        var module = Playing();
        var first = module.AddBuff()!;
        Box(first.Id);
        var second = module.AddBuff()!;
        Box(second.Id);
        Picked(module, "one", first.Id);
        Picked(module, "one", second.Id);
        Picked(module, "one", "damage-graph-99"); // a skill has no box and is no ring to share

        _characters.Select("two");

        Assert.Equal(second.Id, Assert.Single(module.Buffs).Id);
    }

    [Fact]
    public void A_ring_taken_off_a_character_can_be_taken_back_without_boxing_it_again()
    {
        var module = Playing();
        var ring = module.AddRing(OzRing.Restraint)!;
        Box(ring.Id);

        _characters.Select("two");

        Assert.Equal((ring.Id, "Ring of Restraint"), Assert.Single(module.Buffs.Select(b => (b.Id, b.Name))));
        module.RemoveBuff(module.Buffs[0]);
        Assert.Equal(ring.Id, module.SharedRing(OzRing.Restraint));
        Assert.Equal(ring.Id, module.AddRing(OzRing.Restraint)!.Id);
    }

    private sealed class Store : IFightStore
    {
        public List<SavedFight> Saved { get; } = [];

        public string Folder => "";

        public void Save(SavedFight fight) => Saved.Add(fight);

        public SavedFight? LoadLast() => null;

        public IReadOnlyList<string> List() => [];

        public SavedFight? Load(string name) => null;
    }

    private sealed class NoTicker : IFightTicker, IDisposable
    {
        public IDisposable Start(Action onTick) => this;

        public void Dispose()
        {
        }
    }

    private sealed class Characters : ICharacterData
    {
        private readonly Dictionary<string, InMemorySettingsSection> _sections = [];

        public string Id { get; private set; } = "one";

        public string Name => Id;

        public ISettingsSection Settings =>
            _sections.TryGetValue(Id, out var section) ? section : _sections[Id] = new InMemorySettingsSection(Id);

        public event EventHandler? Changed;

        public void Select(string id)
        {
            Id = id;
            Changed?.Invoke(this, EventArgs.Empty);
        }
    }

    private sealed class Context(IEventSubscriber events, IClock clock) : IModuleContext
    {
        public IEventSubscriber Events => events;

        public IClock Clock => clock;

        public ISettingsSection Settings { get; } = new InMemorySettingsSection("damage-graph");

        public IAlertServices Alerts { get; } = new FakeAlertServices();

        public ITemplateImages TemplateImages { get; } = new FakeTemplateImages();

        public ICharacterData? Character { get; set; }

        public IReadOnlyList<WatchedFeature> Others { get; set; } = [];

        public IReadOnlyList<WatchedFeature> OtherFeatures => Others;
    }
}
