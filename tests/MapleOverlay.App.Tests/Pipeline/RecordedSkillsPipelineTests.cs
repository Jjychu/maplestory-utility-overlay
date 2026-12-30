using System.IO;
using MapleOverlay.App.Modules;
using MapleOverlay.App.Overlay;
using MapleOverlay.App.Pipeline;
using MapleOverlay.Calibration;
using MapleOverlay.Core;
using MapleOverlay.Core.Detection;
using MapleOverlay.Core.Events;
using MapleOverlay.Features.Charges;
using MapleOverlay.Features.DamageGraph;
using MapleOverlay.Features.SkillNotifier;
using MapleOverlay.TestSupport;
using MapleOverlay.Vision.Charges;
using MapleOverlay.Vision.Quickslot;

namespace MapleOverlay.App.Tests.Pipeline;

/// <summary>The Damage Graph's own skills beside the Skill notifier's and the Charge Tracker's, from frames to alerts and the saved fight.</summary>
public sealed class RecordedSkillsPipelineTests : IDisposable
{
    private const string Rest = "10_720p_quickslots-at-rest_favorites-no-fatal.png";
    private const string FlashR = "01_720p_quickslot-white-flash-R_no-boss-bar.png";

    // The R cell of the 720p left-aligned bar: upper row, fourth column.
    private static readonly QuickslotSlot SlotR = new(0, 3);
    private static readonly QuickslotSlot Other = new(1, 5);
    private readonly string _root = Path.Combine(Path.GetTempPath(), "MapleOverlayTests", Guid.NewGuid().ToString("N"));
    private readonly SkillNotifierModule _skills = new();
    private readonly ChargeTrackerModule _charges = new();
    private readonly Fights _fights = new();
    private readonly DamageGraphModule _graph;
    private readonly FakeAlertServices _alerts = new();
    private readonly ManualUiDispatcher _ui = new();
    private readonly EventBus _bus;
    private readonly HashSet<string> _off = [];
    private readonly ModuleWatches _watches;

    public RecordedSkillsPipelineTests()
    {
        _bus = new EventBus(_ui);
        _graph = new DamageGraphModule(_fights, () => new NoTicker());
        IFeatureModule[] modules = [_skills, _charges, _graph];
        _watches = new ModuleWatches(modules, id => !_off.Contains(id));
        var bar = new FakeQuickslots();
        bar.SetUp(15);
        foreach (var module in modules)
        {
            module.Initialize(new ModuleContext(
                _bus, new FakeClock(), new InMemorySettingsSection(module.Id), _alerts, new FakeTemplateImages(),
                bar, otherFeatures: () => _watches.Features(module.Id)));
        }
        _graph.ShortestSeconds = 0; // the fights here last a moment
        _graph.RecordBossFights = true;
    }

    public void Dispose()
    {
        if (Directory.Exists(_root))
        {
            Directory.Delete(_root, recursive: true);
        }
    }

    private DetectorLoad Load() => new ProfileDetectorLoader(
        new CalibrationProfileStore(_root), () => "default", () => new QuickslotBarSetup(QuickslotAlignment.Left, 15),
        _watches.Quickslots, charges: _watches.Charges).Load(new PixelSize(1280, 720));

    [Fact]
    public void A_recorded_buffs_icon_is_looked_for_as_its_own_feature_would_and_only_while_the_module_is_on()
    {
        var count = _charges.AddBuff()!;
        _off.Add(_charges.Id);
        var own = _graph.AddBuff()!;
        Assert.True(_watches.Countdowns().Owned(own.Id)); // so it isn't looked for once it is deleted
        Assert.Equal([own.Id], _watches.Countdowns().Watched);
        Assert.DoesNotContain(_watches.Charges(), c => c.Id == count.Id);

        _graph.Record(new WatchedItem(count.Id, "Stacks", IsBuff: true));
        _graph.Record(new WatchedItem("fatal", "Fatal", IsBuff: true)); // always found as it is
        Assert.Contains(new ChargeWatch(count.Id, null), _watches.Charges());
        Assert.Equal([own.Id], _watches.Countdowns().Watched);
        _off.Remove(_charges.Id);
        Assert.Single(_watches.Charges(), c => c.Id == count.Id);

        _off.Add(_graph.Id);
        Assert.Empty(_watches.Countdowns().Watched);
    }

    private string AddNotified(QuickslotSlot slot)
    {
        var skill = _skills.Settings.AddSkill("Ultimate")!;
        skill.Slot = slot;
        skill.Enabled = true;
        return skill.Id;
    }

    /// <summary>In a boss fight the R skill comes ready with its flash and is used; returns the fight.</summary>
    private SavedFight ReadyThenUsed()
    {
        _skills.Start();
        _graph.Start();
        var pipeline = new DetectionPipeline(_bus);
        pipeline.SetDetectors(Load().Detectors);
        _bus.Publish(new BossFightStarted(TimeSpan.FromSeconds(0.5)));
        _bus.Publish(new BossHpRead(100, TimeSpan.FromSeconds(0.5)));
        pipeline.OnFrame(Frame(Rest, 1));
        pipeline.OnFrame(Frame(FlashR, 1.1));
        pipeline.OnFrame(Frame(Rest, 1.2));
        pipeline.OnFrame(Frame(Rest, 1.3));
        for (var i = 0; i < 4; i++)
        {
            pipeline.OnFrame(DarkR(Frame(Rest, 1.4 + (i * 0.1))));
        }
        _bus.Publish(new BossHpRead(1, TimeSpan.FromSeconds(3)));
        _bus.Publish(new BossFightEnded(TimeSpan.FromSeconds(3)));
        _ui.RunPending();
        _graph.Stop();
        _skills.Stop();
        return Assert.Single(_fights.Saved);
    }

    private static IEnumerable<string?> Uses(SavedFight fight) => fight.Marks.Where(m => m.Type == FightMarkTypes.SkillUsed).Select(m => m.Id);

    private string AlertsSeen() =>
        $"{string.Join(",", _alerts.Banners)}|{string.Join(",", _alerts.BannerKeys)}|{_alerts.Sounds}|{string.Join(",", _alerts.GlowSkillIds)}|{string.Join(",", _alerts.CancelledGlows)}";

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_slot_in_both_lists_alerts_as_it_would_alone_and_is_recorded_once(bool alsoRecorded)
    {
        var notified = AddNotified(SlotR);
        if (alsoRecorded)
        {
            _graph.AddSkill(SlotR, null);
        }

        var fight = ReadyThenUsed();

        Assert.Equal([notified], Uses(fight));
        Assert.Equal("Ultimate", fight.Names[notified]);
        Assert.Equal($"Available|{notified}|1|{notified}|{notified}", AlertsSeen());
    }

    [Fact]
    public void A_skill_only_in_the_own_list_is_recorded_and_alerts_for_nothing()
    {
        var own = _graph.AddSkill(SlotR, null)!;

        var fight = ReadyThenUsed();

        Assert.Equal([own.Id], Uses(fight));
        Assert.Equal("Skill 1", fight.Names[own.Id]);
        Assert.Equal("||0||", AlertsSeen());
    }

    [Fact]
    public void With_charges_the_slot_going_dark_is_not_recorded_whoever_watches_it()
    {
        var notified = AddNotified(SlotR);
        _graph.SetHasCharges(_graph.AddSkill(SlotR, null)!, true);

        var fight = ReadyThenUsed();

        Assert.DoesNotContain(notified, Uses(fight));
        Assert.Equal($"Available|{notified}|1|{notified}|{notified}", AlertsSeen());
    }

    [Fact]
    public void Watches_of_every_module_that_is_on_reach_the_detectors_also_two_on_one_slot()
    {
        var notified = AddNotified(SlotR);
        var tracked = _charges.AddQuickslotSkill(Other, null)!.Id;
        var own = _graph.AddSkill(SlotR, null)!.Id;
        var ascent = _graph.AddSkill(Other, null)!;
        _graph.SetHasCharges(ascent, true);

        Assert.Equal([notified, own], _watches.Quickslots().Select(w => w.SkillId));
        Assert.Equal([tracked, ascent.Id], _watches.Charges().Select(w => w.Id));
        var detectors = Load().Detectors;
        Assert.Contains(detectors, d => d is QuickslotReadyFlashDetector);
        Assert.Equal(2, Assert.Single(detectors.OfType<ChargeSlotDetector>()).RegionsOfInterest!.Count);

        _off.Add(DamageGraphModule.ModuleId);
        Assert.Equal([notified], _watches.Quickslots().Select(w => w.SkillId));
        Assert.Equal([tracked], _watches.Charges().Select(w => w.Id));
    }

    [Fact]
    public void A_change_of_the_list_counts_as_a_change_of_what_the_detectors_are_built_from_but_a_rename_does_not()
    {
        var inputs = new DetectorInputs(() => "bar", _watches.Quickslots, () => [], _watches.Charges);
        var skill = _graph.AddSkill(SlotR, null)!;
        Assert.True(inputs.Changed());
        _graph.RenameSkill(skill, "Ascent");
        Assert.False(inputs.Changed());
        _graph.SetHasCharges(skill, true);
        Assert.True(inputs.Changed());
        _graph.SetSkillSlot(skill, Other, null);
        Assert.True(inputs.Changed());
        _graph.RemoveSkill(skill);
        Assert.True(inputs.Changed());
    }

    [Fact]
    public void The_other_features_are_told_by_name_with_whether_they_are_on()
    {
        AddNotified(SlotR);
        _off.Add(ChargeTrackerModule.ModuleId);

        var features = _watches.Features(DamageGraphModule.ModuleId);

        Assert.Equal([("Skill Notifier", true), ("Charge Tracker", false)], features.Select(f => (f.Name, f.IsOn)));
        Assert.Contains(features[0].Items, i => i.Name == "Ultimate" && i.Slot == SlotR);
    }

    private static CapturedFrame Frame(string name, double seconds)
    {
        var image = TemplateImage.LoadPng(RepoFiles.Screenshot(name));
        return new(image.Width, image.Height, image.Width * 4, image.Pixels, TimeSpan.FromSeconds(seconds));
    }

    /// <summary>The R cell darkened, as its cooldown does.</summary>
    private static CapturedFrame DarkR(CapturedFrame frame)
    {
        var pixels = frame.Pixels.ToArray();
        for (var y = 640; y < 672; y++)
        {
            for (var x = 814; x < 846; x++)
            {
                for (var c = 0; c < 3; c++)
                {
                    var i = (y * frame.Stride) + (x * 4) + c;
                    pixels[i] = (byte)(pixels[i] * 0.6);
                }
            }
        }
        return new CapturedFrame(frame.Width, frame.Height, frame.Stride, pixels, frame.Timestamp);
    }

    private sealed class Fights : IFightStore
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
}
