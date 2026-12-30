using System.IO;
using MapleOverlay.Core;
using MapleOverlay.Core.Alerts;
using MapleOverlay.Core.Events;
using MapleOverlay.Core.Settings;
using MapleOverlay.Features.DamageGraph;
using MapleOverlay.TestSupport;

namespace MapleOverlay.Features.Tests.DamageGraph;

public class DamageGraphModuleTests
{
    private readonly FakeClock _clock = new(TimeSpan.FromSeconds(100));
    private readonly ManualUiDispatcher _dispatcher = new();
    private readonly List<Exception> _handlerErrors = [];
    private readonly EventBus _bus;
    private readonly ManualTicker _ticker = new();
    private readonly FakeStore _store = new();
    private readonly DamageGraphModule _module;
    private readonly Camera _camera = new();
    private readonly Context _context;

    public DamageGraphModuleTests()
    {
        _bus = new EventBus(_dispatcher, _handlerErrors.Add);
        _module = new DamageGraphModule(_store, () => _ticker);
        _context = new Context(_bus, _clock) { Actions = _camera };
        _module.Initialize(_context);
        _module.ShortestSeconds = 0; // some fights here last a moment
    }

    [Fact]
    public void A_fight_shorter_than_the_player_set_is_dropped_with_its_picture()
    {
        Assert.Equal(10, new DamageGraphSettings().ShortestSeconds);
        _module.ShortestSeconds = 60;
        _module.Start();
        BossFight(seconds: 30);
        _module.PictureAtStart = false;
        BossFight(seconds: 70);
        _module.Stop();

        Assert.Equal(70, Assert.Single(_store.Saved).Seconds);
        Assert.Null(Assert.Single(_store.Pictures)); // the dropped fight's picture isn't taken for this one's
    }

    [Fact]
    public void Banners_say_once_that_a_fight_is_recorded_and_that_it_was_saved_unless_switched_off()
    {
        var banner = ((FakeAlertServices)_context.Alerts).FightBanner;
        _module.Start();
        Publish(new BossFightStarted(_clock.Now), new BossHpRead(100, _clock.Now));
        Assert.Equal(["Recording this fight"], banner.Banners);
        _clock.AdvanceSeconds(20);
        Publish(new BossHpRead(50, _clock.Now), new BossFightStarted(_clock.Now), new BossHpRead(40, _clock.Now));
        Assert.Single(banner.Banners);
        _module.Stop();
        Assert.Equal(["Recording this fight", "Fight saved: 0:20"], banner.Banners);

        (_module.BannerAtStart, _module.BannerWhenSaved) = (false, false);
        _module.Start();
        BossFight();
        _module.Stop();
        Assert.Equal((2, 2), (banner.Banners.Count, _store.Saved.Count));
    }

    private void Publish(params IOverlayEvent[] events)
    {
        foreach (var evt in events)
        {
            _bus.Publish(evt);
        }
        _dispatcher.RunPending();
    }

    private void BossFight(double seconds = 30)
    {
        Publish(new BossFightStarted(_clock.Now), new BossHpRead(100, _clock.Now));
        if (!_camera.Never)
        {
            _module.PictureOfFight?.Wait(TimeSpan.FromSeconds(10)); // the JPEG is made on another thread
        }
        _clock.AdvanceSeconds(seconds);
        Publish(new BossHpRead(1, _clock.Now));
        _clock.AdvanceSeconds(15);
        Publish(new BossFightEnded(_clock.Now));
    }

    [Fact]
    public void Asks_for_the_readings_and_needs_no_calibration_and_has_no_widget()
    {
        Assert.Equal("damage-graph", _module.Id);
        Assert.Equal("Damage Graph", _module.DisplayName);
        Assert.IsAssignableFrom<IFightReadingsWatcher>(_module);
        Assert.Empty(_module.CalibrationRequirements.Regions);
        Assert.Empty(_module.CalibrationRequirements.Icons);
        Assert.Null(_module.CreateWidget());
    }

    [Fact]
    public void Every_event_kind_reaches_the_saved_fight()
    {
        _module.Start();
        Publish(new BossFightStarted(_clock.Now), new BattleAnalysisRead(1000, TimeSpan.FromSeconds(64), _clock.Now));
        _clock.AdvanceSeconds(1);
        Publish(
            new SkillUsed("a", _clock.Now), new BuffAppeared("skill-notifier-burst-one", _clock.Now), new BuffDisappeared("skill-notifier-burst-one", _clock.Now),
            new BossBindAppeared(_clock.Now), new BossBindEnded(_clock.Now),
            new BattleAnalysisRead(1500, TimeSpan.FromSeconds(65), _clock.Now), new BossHpRead(98.7, _clock.Now));
        Publish(new BossFightEnded(_clock.Now));
        _module.Stop();

        var fight = Assert.Single(_store.Saved);
        Assert.Equal([new DamageReading(0, 0), new DamageReading(1, 500)], fight.Damage);
        Assert.Equal([new HpReading(1, 98.7)], fight.BossHp);
        Assert.Equal(["skill-used", "buff-appeared", "buff-disappeared", "bind-appeared", "bind-ended"], fight.Marks.Select(m => m.Type));
        Assert.Empty(_handlerErrors);
    }

    [Fact]
    public void A_pause_does_not_end_a_fight()
    {
        _module.Start();
        Publish(new BossFightStarted(_clock.Now), new BossHpRead(100, _clock.Now));
        _clock.AdvanceSeconds(10);
        Publish(new DetectionPaused(_clock.Now), new DetectionPaused(_clock.Now, Resumes: true));
        _clock.AdvanceSeconds(60);
        _ticker.Tick();
        Publish(new BossHpRead(40, _clock.Now), new BossFightEnded(_clock.Now));
        _module.Stop();

        Assert.Equal(70, Assert.Single(_store.Saved).Seconds);
    }

    [Fact]
    public void The_ticker_closes_a_fight_nothing_is_read_for_any_more()
    {
        _module.Start();
        Publish(new BossFightStarted(_clock.Now));
        _clock.AdvanceSeconds(20);
        Publish(new BossHpRead(70, _clock.Now));
        _clock.AdvanceSeconds(300);
        _ticker.Tick();
        _module.Stop();

        Assert.Equal(20, Assert.Single(_store.Saved).Seconds);
    }

    [Fact]
    public void Stopping_saves_the_fight_that_is_on_and_waits_for_it_to_be_written()
    {
        _store.Delay = TimeSpan.FromMilliseconds(200);
        _module.Start();
        Publish(new BossFightStarted(_clock.Now));
        _clock.AdvanceSeconds(5);
        Publish(new BossHpRead(70, _clock.Now));

        _module.Stop();

        Assert.Equal(5, Assert.Single(_store.Saved).Seconds);
        Assert.False(_module.IsRunning);
        Assert.False(_ticker.Running);
        BossFight(); // nothing listens now
        Assert.Single(_store.Saved);
    }

    [Fact]
    public void Saving_happens_off_the_thread_events_arrive_on()
    {
        _module.Start();
        BossFight();
        _module.Stop();

        Assert.NotEqual(Environment.CurrentManagedThreadId, Assert.Single(_store.Threads));
    }

    [Fact]
    public void Started_again_it_records_anew()
    {
        _module.Start();
        BossFight();
        _module.Stop();
        _module.Start();
        BossFight(40);
        _module.Stop();

        Assert.Equal([30, 40], _store.Saved.Select(f => f.Seconds));
    }

    [Fact]
    public void A_failing_disk_costs_that_fight_only()
    {
        _store.Fails = true;
        _module.Start();
        BossFight();
        _module.Stop();
        Assert.True(_module.SaveFailed);
        Assert.Null(_module.LastFight());

        _store.Fails = false;
        _module.Start();
        BossFight(40);
        _module.Stop();

        Assert.False(_module.SaveFailed);
        Assert.Equal(40, _module.LastFight()!.Seconds);
        Assert.Empty(_handlerErrors);
    }

    [Fact]
    public void A_folder_that_cannot_be_read_counts_as_no_fight()
    {
        _store.LoadFails = true;

        Assert.Null(_module.LastFight());
    }

    [Fact]
    public void Saving_the_graphs_options_keeps_what_else_is_in_the_section()
    {
        var section = new InMemorySettingsSection("damage-graph");
        section.Set(new OtherSettings { NextNumber = 7 });

        var settings = section.Get<DamageGraphSettings>();
        settings.Graph.FlipTotal = true;
        section.Set(settings);

        Assert.Equal(7, section.Get<OtherSettings>().NextNumber);
        Assert.True(section.Get<DamageGraphSettings>().Graph.FlipTotal);
    }

    [Fact]
    public void A_boss_fight_is_saved_with_the_one_picture_taken_at_its_start()
    {
        _module.Start();
        BossFight();
        _module.Stop();

        Assert.Equal(1, _camera.Taken);
        Assert.NotNull(Assert.Single(_store.Pictures));
    }

    [Fact]
    public void Without_a_picture_the_fight_is_still_saved()
    {
        _camera.Fails = true;
        _module.Start();
        BossFight();
        _camera.Fails = false;
        _camera.Never = true; // still being taken when the fight is over
        BossFight();
        _module.Stop();

        Assert.Equal([null, null], _store.Pictures);
    }

    [Fact]
    public void Pictures_can_be_switched_off_and_the_choice_is_saved()
    {
        Assert.True(_module.PictureAtStart);
        _module.PictureAtStart = false;
        Assert.False(_context.Settings.Get<DamageGraphSettings>().PictureAtStart);
        _module.Start();
        BossFight();
        _module.Stop();

        Assert.Equal(0, _camera.Taken);
        Assert.Null(Assert.Single(_store.Pictures));
    }

    [Fact]
    public void A_fight_not_worth_saving_leaves_its_picture_to_no_other()
    {
        _module.Start();
        Publish(new BossFightStarted(_clock.Now), new BossFightEnded(_clock.Now)); // nothing was read
        _module.PictureAtStart = false;
        BossFight();
        _module.Stop();

        Assert.Equal(1, _camera.Taken);
        Assert.Null(Assert.Single(_store.Pictures));
    }

    private sealed class Camera : IAppActions
    {
        public int Taken { get; private set; }

        public bool Fails { get; set; }

        public bool Never { get; set; }

        public Task<TemplateImageData?> PictureOfGameAsync()
        {
            Taken++;
            return Fails ? throw new IOException("No game.") : Never ? new TaskCompletionSource<TemplateImageData?>().Task
                : Task.FromResult<TemplateImageData?>(new TemplateImageData(8, 4, new byte[8 * 4 * 4]));
        }

        public void EditLayout()
        {
        }

        public void Calibrate()
        {
        }
    }

    private sealed class OtherSettings
    {
        public int NextNumber { get; set; }
    }

    private sealed class FakeStore : IFightStore
    {
        public List<SavedFight> Saved { get; } = [];

        public List<int> Threads { get; } = [];

        public bool Fails { get; set; }

        public bool LoadFails { get; set; }

        public TimeSpan Delay { get; set; }

        public string Folder => "";

        public List<byte[]?> Pictures { get; } = [];

        public void Save(SavedFight fight, byte[]? picture)
        {
            Save(fight);
            Pictures.Add(picture);
        }

        public void Save(SavedFight fight)
        {
            Thread.Sleep(Delay);
            if (Fails)
            {
                throw new IOException("The disk is full.");
            }
            Threads.Add(Environment.CurrentManagedThreadId);
            Saved.Add(fight);
        }

        public IReadOnlyList<string> List() => [];

        public SavedFight? Load(string name) => null;

        public SavedFight? LoadLast() => LoadFails ? throw new UnauthorizedAccessException() : Saved.LastOrDefault();
    }

    private sealed class ManualTicker : IFightTicker, IDisposable
    {
        private Action? _onTick;

        public bool Running => _onTick is not null;

        public IDisposable Start(Action onTick)
        {
            _onTick = onTick;
            return this;
        }

        public void Tick() => _onTick?.Invoke();

        public void Dispose() => _onTick = null;
    }

    private sealed class Context(IEventSubscriber events, IClock clock) : IModuleContext
    {
        public IEventSubscriber Events => events;

        public IClock Clock => clock;

        public IAppActions Actions { get; init; } = NoAppActions.Instance;

        public ISettingsSection Settings { get; } = new InMemorySettingsSection("damage-graph");

        public IAlertServices Alerts { get; } = new FakeAlertServices();

        public ITemplateImages TemplateImages { get; } = new FakeTemplateImages();
    }

    [Fact]
    public void Recording_by_hand_is_started_stopped_and_told()
    {
        var banner = ((FakeAlertServices)_context.Alerts).FightBanner;
        _module.ToggleRecording();
        Assert.Equal("Turn Damage Graph on to record", banner.Banners[^1]);
        _module.Start();
        _module.ToggleRecording();
        Assert.True(_module.IsRecordingByHand);
        Assert.Equal("Recording until you stop it", banner.Banners[^1]);
        _module.ToggleRecording();
        Assert.StartsWith("Nothing to save", banner.Banners[^1]);

        _module.RecordKey = (0x75, System.Windows.Input.ModifierKeys.None);
        _module.ToggleRecording();
        Assert.Equal("Recording until you press F6", banner.Banners[^1]);
        Publish(new BattleAnalysisRead(1000, TimeSpan.FromSeconds(5), _clock.Now));
        _clock.AdvanceSeconds(4);
        Publish(new BattleAnalysisRead(3000, TimeSpan.FromSeconds(9), _clock.Now));
        _module.ShortestSeconds = 60; // the player said when it ends, so it is saved however short it is
        _module.ToggleRecording();
        _module.Stop();

        Assert.Equal((FightKind.Run, 4d), (Assert.Single(_store.Saved).Kind, _store.Saved[0].Seconds));
        Assert.StartsWith("Run saved: 0:04", banner.Banners[^1]);
    }
}
