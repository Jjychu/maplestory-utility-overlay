using System.IO;
using MapleOverlay.Core;
using MapleOverlay.Core.Alerts;
using MapleOverlay.Core.Events;
using MapleOverlay.Core.Settings;
using MapleOverlay.Features.DamageGraph;
using MapleOverlay.Features.DamageGraph.Graph;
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
        _module.RecordBossFights = true;
        _module.LogEndSeconds = 0; // a boss fight ends with the app's own
    }

    [Fact]
    public void At_first_only_battle_analysis_starts_a_recording_and_a_minute_is_the_shortest()
    {
        var settings = new DamageGraphSettings();
        Assert.Equal((false, true, 60), (settings.RecordBossFights, settings.RecordAnalysis, settings.ShortestSeconds));
        Assert.Equal((3, false), (settings.Graph.DpsSeconds, settings.Graph.RowLines));
        var stats = new StatChoices();
        Assert.Equal((10, 20), (stats.OriginBefore, stats.RorSeconds));
    }

    [Fact]
    public void A_fight_shorter_than_the_player_set_is_dropped_with_its_picture()
    {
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
        Assert.Equal(["Logging this fight"], banner.Banners);
        _clock.AdvanceSeconds(20);
        Publish(new BossHpRead(50, _clock.Now), new BossFightStarted(_clock.Now), new BossHpRead(40, _clock.Now));
        Assert.Single(banner.Banners);
        _module.Stop();
        Assert.Equal(["Logging this fight", "Temporary fight saved: 0:20"], banner.Banners);

        (_module.BannerAtStart, _module.BannerWhenSaved) = (false, false);
        _module.Start();
        BossFight();
        _module.Stop();
        Assert.Equal((2, 2), (banner.Banners.Count, _store.Saved.Count));
    }

    [Fact]
    public void A_logged_boss_without_battle_analysis_running_keeps_a_banner_up_to_start_it()
    {
        var banner = ((FakeAlertServices)_context.Alerts).FightBanner;
        var analysis = 10;
        // A second at a time, with the boss's HP read, and Battle Analysis running or standing still.
        void Fight(int seconds, bool running = false, bool boss = true)
        {
            for (var i = 0; i < seconds; i++)
            {
                _clock.AdvanceSeconds(1);
                analysis += running ? 1 : 0;
                if (boss)
                {
                    Publish(new BossHpRead(50, _clock.Now));
                }
                Publish(new BattleAnalysisRead(100, TimeSpan.FromSeconds(analysis), _clock.Now));
                _ticker.Tick();
            }
        }

        _module.Start();
        Publish(new BossFightStarted(_clock.Now));
        Fight(10);
        Assert.Empty(banner.Held); // off at first

        _module.RemindAfterTransition = true;
        Fight(10, running: true);
        Assert.Empty(banner.Held);
        Fight(3);
        Assert.Empty(banner.Held); // not standing still for long enough yet
        Fight(2);
        Assert.Equal(["Start Battle Analysis again"], banner.Held.Values);
        Fight(1, running: true);
        Assert.Empty(banner.Held);

        Fight(6);
        Assert.Single(banner.Held);
        Fight(4, boss: false); // no boss HP bar: nothing to remind of
        Assert.Empty(banner.Held);
        _module.Stop();
    }

    // A second at a time: the boss's HP % read, or covered.
    private void Seconds(int count, bool covered)
    {
        for (var i = 0; i < count; i++)
        {
            _clock.AdvanceSeconds(1);
            Publish(covered ? new BossHpUnreadable(_clock.Now) : new BossHpRead(50, _clock.Now));
            _ticker.Tick();
        }
    }

    private int ToldOfCoveredHp => ((FakeAlertServices)_context.Alerts).FightBanner.Banners.Count(b => b == "Boss HP % is covered");

    [Fact]
    public void A_boss_hp_covered_at_the_start_of_a_log_is_told_once_for_each_log()
    {
        _module.Start();
        Publish(new BossFightStarted(_clock.Now));
        Seconds(3, covered: true);
        Assert.Equal(0, ToldOfCoveredHp); // it may still be fading in
        Seconds(20, covered: true);
        Seconds(3, covered: false);
        Seconds(20, covered: true);
        Assert.Equal(1, ToldOfCoveredHp);

        Publish(new BossFightEnded(_clock.Now));
        _clock.AdvanceSeconds(5);
        _ticker.Tick();
        Assert.False(_module.IsRecording);
        Publish(new BossFightStarted(_clock.Now));
        Seconds(10, covered: true);
        Assert.Equal(2, ToldOfCoveredHp);
        _module.Stop();
    }

    [Fact]
    public void A_boss_hp_covered_only_later_or_not_logged_or_switched_off_is_not_told()
    {
        _module.Start();
        Publish(new BossFightStarted(_clock.Now));
        Seconds(2, covered: false);
        Seconds(20, covered: true);
        _module.Stop();

        (_module.RecordBossFights, _module.RecordAnalysis) = (false, false);
        _module.Start();
        Publish(new BossFightStarted(_clock.Now));
        Seconds(20, covered: true);
        Assert.False(_module.IsRecording);
        _module.Stop();

        (_module.RecordBossFights, _module.BannerWhenHpCovered) = (true, false);
        _module.Start();
        Publish(new BossFightStarted(_clock.Now));
        Seconds(20, covered: true);
        _module.Stop();
        Assert.Equal(0, ToldOfCoveredHp);
    }

    [Fact]
    public void A_boss_that_is_not_being_logged_gets_no_reminder_to_start_battle_analysis()
    {
        var banner = ((FakeAlertServices)_context.Alerts).FightBanner;
        _module.Start();
        (_module.RemindAfterTransition, _module.RecordBossFights, _module.RecordAnalysis) = (true, false, false);
        Publish(new BossFightStarted(_clock.Now), new BossHpRead(100, _clock.Now));

        for (var second = 0; second < 6; second++)
        {
            _clock.AdvanceSeconds(1);
            Publish(new BossHpRead(50, _clock.Now));
            _ticker.Tick();
        }

        Assert.False(_module.IsRecording);
        Assert.DoesNotContain("Start Battle Analysis again", banner.Banners);
        _module.Stop();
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
    public void Asks_for_the_readings_and_needs_no_calibration()
    {
        Assert.Equal("damage-graph", _module.Id);
        Assert.Equal("Damage Graph", _module.DisplayName);
        Assert.IsAssignableFrom<IFightReadingsWatcher>(_module);
        Assert.Empty(_module.CalibrationRequirements.Regions);
        Assert.Empty(_module.CalibrationRequirements.Icons);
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

        public List<int> Trimmed { get; } = [];

        public void TrimTemporary(int most) => Trimmed.Add(most);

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
    public void Boss_fights_are_temporary_when_recorded_by_themselves_and_not_by_hand_and_can_be_off()
    {
        _module.TemporaryToKeep = 3;
        _module.Start();
        BossFight();
        _module.Stop();
        Assert.True(Assert.Single(_store.Saved).Temporary);
        Assert.Equal([3], _store.Trimmed);

        _module.RecordBossFights = false;
        _module.Start();
        BossFight();
        Publish(new BossFightStarted(_clock.Now), new BossHpRead(100, _clock.Now));
        _module.ToggleRecording(); // in the middle of it
        Assert.True(_module.IsRecordingByHand);
        Assert.True(_module.PictureOfFight!.Wait(TimeSpan.FromSeconds(10)));
        _clock.AdvanceSeconds(20);
        Publish(new BossHpRead(50, _clock.Now), new BossFightEnded(_clock.Now));
        _clock.AdvanceSeconds(5);
        _module.ToggleRecording();
        _module.Stop();

        Assert.Equal(2, _store.Saved.Count);
        Assert.Equal((FightKind.Boss, false), (_store.Saved[1].Kind, _store.Saved[1].Temporary));
        Assert.NotNull(_store.Pictures[1]);
        Assert.Equal([3], _store.Trimmed);
        Assert.Equal(2, _camera.Taken); // none for the fight that wasn't recorded
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Battle_analysis_begins_a_recording_with_a_boss_or_without_unless_it_is_off(bool on)
    {
        (_module.RecordBossFights, _module.RecordAnalysis) = (false, on);
        _module.Start();
        var (total, duration) = (0, 0);
        void Analysis(int seconds)
        {
            for (var i = 0; i < seconds; i++)
            {
                _clock.AdvanceSeconds(1);
                Publish(new BattleAnalysisRead(total += 100, TimeSpan.FromSeconds(++duration), _clock.Now), new BossHpRead(80 - (duration * 0.1), _clock.Now));
            }
        }
        Publish(new BossFightStarted(_clock.Now), new BossHpRead(100, _clock.Now));
        _clock.AdvanceSeconds(30); // nothing is recorded until the analysis is started
        Publish(new BattleAnalysisRead(0, TimeSpan.Zero, _clock.Now));
        Analysis(20);
        _module.PictureOfFight?.Wait(TimeSpan.FromSeconds(10));
        Publish(new BossFightEnded(_clock.Now));
        // The next boss, with the analysis still going.
        _clock.AdvanceSeconds(60);
        Publish(new BossFightStarted(_clock.Now));
        Analysis(15);
        Assert.Equal(on, _module.IsRecording);
        if (!on)
        {
            _module.ToggleRecording();
            Assert.True(_module.IsRecordingByHand);
        }
        Analysis(5);
        if (!on)
        {
            _module.ToggleRecording();
            Analysis(5); // stopped by the player: it doesn't begin again
        }
        Publish(new BossFightEnded(_clock.Now));

        // A run without a boss.
        _clock.AdvanceSeconds(60);
        (total, duration) = (0, 0);
        Publish(new BattleAnalysisRead(0, TimeSpan.Zero, _clock.Now));
        for (var i = 1; i <= 20; i++)
        {
            _clock.AdvanceSeconds(1);
            Publish(new BattleAnalysisRead(i * 100, TimeSpan.FromSeconds(i), _clock.Now));
        }
        _module.Stop();

        Assert.All(_store.Saved, f => Assert.False(f.Temporary)); // only what a boss's bar begins is
        Assert.Equal(on ? [FightKind.Boss, FightKind.Boss, FightKind.Run] : [FightKind.Boss], _store.Saved.Select(f => f.Kind));
        if (on)
        {
            Assert.Equal((20, 2000), (_store.Saved[0].Seconds, _store.Saved[0].Damage[^1].Damage));
            Assert.NotNull(_store.Pictures[0]);
        }
    }

    [Fact]
    public void A_red_label_shows_while_something_is_recorded_unless_it_is_off()
    {
        Exception? failed = null;
        var thread = new Thread(() =>
        {
            try
            {
                _module.PictureAtStart = false;
                var label = Assert.IsType<RecordingLabel>(_module.CreateWidget());
                bool Shown() => label.Visibility == System.Windows.Visibility.Visible;
                _module.Start();
                Assert.Equal((false, false), (Shown(), _module.IsRecording));
                Publish(new BossFightStarted(_clock.Now));
                Assert.Equal((true, true), (Shown(), _module.IsRecording));
                _module.ShowsLabel = false;
                Assert.False(Shown());
                _module.SetLayoutPreview(true); // it can be placed all the same
                Assert.True(Shown());
                _module.SetLayoutPreview(false);
                _module.ShowsLabel = true;
                Assert.True(Shown());
                Publish(new BossFightEnded(_clock.Now));
                Assert.False(Shown());
                _module.ToggleRecording();
                Assert.True(Shown());
                _module.ToggleRecording();
                Assert.False(Shown());
                _module.ToggleRecording();
                _module.Stop();
                Assert.False(Shown());
            }
            catch (Exception ex)
            {
                failed = ex;
            }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();
        Assert.Null(failed);
    }

    [Fact]
    public void A_recording_in_which_nothing_goes_on_is_told_again_and_again()
    {
        var banner = ((FakeAlertServices)_context.Alerts).FightBanner;
        const string Still = "Still logging. Stop it in the quick menu";
        int Told() => banner.Banners.Count(b => b == Still);
        void Wait(int seconds, Action? each = null)
        {
            for (var i = 0; i < seconds; i++)
            {
                _clock.AdvanceSeconds(1);
                each?.Invoke();
                _ticker.Tick();
            }
        }
        var analysis = 5;
        void Moves() => Publish(new BattleAnalysisRead(1000, TimeSpan.FromSeconds(++analysis), _clock.Now));
        void Stands() => Publish(new BattleAnalysisRead(1000, TimeSpan.FromSeconds(analysis), _clock.Now));

        _module.Start();
        _module.ToggleRecording();
        Wait(60, Moves);
        Wait(60, () => { Stands(); Publish(new BossHpRead(40, _clock.Now)); });
        Assert.Equal(0, Told());
        Wait(29, Stands);
        Assert.Equal(0, Told());
        Wait(1, Stands);
        Assert.Equal(1, Told());
        Wait(59, Stands);
        Assert.Equal(1, Told());
        Wait(1, Stands);
        Assert.Equal(2, Told());

        Wait(5, Moves);
        Wait(30, Stands);
        Assert.Equal(3, Told());
        _module.RemindAfterSeconds = 0;
        Wait(200, Stands);
        Assert.Equal(3, Told());
        _module.Stop();
    }

    [Fact]
    public void A_fight_that_began_by_itself_is_stopped_and_told_and_the_rest_can_be_recorded_by_hand()
    {
        var banner = ((FakeAlertServices)_context.Alerts).FightBanner;
        _module.ShortestSeconds = 15;
        _module.ByHandIgnoresShortest = true;
        _module.Start();
        Publish(new BossFightStarted(_clock.Now), new BossHpRead(100, _clock.Now));
        _clock.AdvanceSeconds(20);
        Publish(new BossHpRead(90, _clock.Now));
        _module.ToggleRecording();
        Assert.False(_module.IsRecording);

        _module.ToggleRecording();
        Assert.True(_module.IsRecordingByHand);
        _clock.AdvanceSeconds(5);
        Publish(new BossHpRead(80, _clock.Now));
        _module.ToggleRecording();
        Publish(new BossFightEnded(_clock.Now), new BossFightStarted(_clock.Now), new BossHpRead(100, _clock.Now));
        Assert.True(_module.IsRecording); // the next one
        _clock.AdvanceSeconds(10);
        Publish(new BossHpRead(90, _clock.Now));
        _module.ToggleRecording();
        _module.Stop();
        Assert.Contains("Logging not saved: shorter than 15 s", banner.Banners); // the save before it may tell of itself later

        Assert.Equal([(20d, true), (5d, false)], _store.Saved.Select(f => (f.Seconds, f.Temporary)));
    }

    [Fact]
    public void A_recording_too_short_to_save_is_told_when_it_ends_by_itself_unless_the_banner_is_off()
    {
        var banner = ((FakeAlertServices)_context.Alerts).FightBanner;
        int Told() => banner.Banners.Count(b => b == "Logging not saved: shorter than 60 s");
        void Short()
        {
            Publish(new BossFightStarted(_clock.Now), new BossHpRead(100, _clock.Now));
            _clock.AdvanceSeconds(20);
            Publish(new BossHpRead(90, _clock.Now), new BossFightEnded(_clock.Now));
        }
        _module.ShortestSeconds = 60;
        _module.Start();
        Short();
        Assert.Equal(1, Told());

        // A run of Battle Analysis with no boss.
        _clock.AdvanceSeconds(60);
        for (var i = 0; i <= 5; i++)
        {
            _clock.AdvanceSeconds(1);
            Publish(new BattleAnalysisRead(i * 100, TimeSpan.FromSeconds(i), _clock.Now));
        }
        _clock.AdvanceSeconds(20);
        _ticker.Tick();
        Assert.Equal(2, Told());

        _module.BannerWhenSaved = false;
        Short();
        Assert.Equal(2, Told());
        _module.Stop();
        Assert.Empty(_store.Saved);
    }

    [Fact]
    public void Recording_by_hand_is_started_stopped_and_told()
    {
        var banner = ((FakeAlertServices)_context.Alerts).FightBanner;
        _module.ToggleRecording();
        Assert.Equal("Turn Damage Graph on to log", banner.Banners[^1]);
        _module.Start();
        _module.ToggleRecording();
        Assert.True(_module.IsRecordingByHand);
        Assert.Equal("Logging until you stop it", banner.Banners[^1]);
        _module.ToggleRecording();
        Assert.StartsWith("Nothing to save", banner.Banners[^1]);

        _module.RecordKey = (0x75, System.Windows.Input.ModifierKeys.None);
        _module.ToggleRecording();
        Assert.Equal("Logging until you press F6", banner.Banners[^1]);
        Publish(new BattleAnalysisRead(1000, TimeSpan.FromSeconds(5), _clock.Now));
        _clock.AdvanceSeconds(4);
        Publish(new BattleAnalysisRead(3000, TimeSpan.FromSeconds(9), _clock.Now));
        _module.ShortestSeconds = 60;
        _module.ByHandIgnoresShortest = true; // so it is saved however short it is
        _module.ToggleRecording();
        _module.Stop();

        Assert.Equal((FightKind.Run, 4d), (Assert.Single(_store.Saved).Kind, _store.Saved[0].Seconds));
        Assert.StartsWith("Run saved: 0:04", banner.Banners[^1]);
    }
}
