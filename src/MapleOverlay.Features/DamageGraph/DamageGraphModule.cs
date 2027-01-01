using System.Diagnostics;
using MapleOverlay.Core;
using MapleOverlay.Core.Calibration;
using MapleOverlay.Core.Events;
using MapleOverlay.Features.Common;
using MapleOverlay.Features.DamageGraph.Graph;

namespace MapleOverlay.Features.DamageGraph;

/// <summary>
/// Records boss fights and training dummy runs (<see cref="FightRecorder"/>) from the game's Battle Analysis total and the
/// boss's HP %, and saves each one (<see cref="IFightStore"/>). <see cref="OpenGraph"/> shows them. Off by default;
/// the App reads the panel and the HP % only while it is on (<see cref="IFightReadingsWatcher"/>). The uses, buffs and
/// binds come from what the other features watch and from a list of the module's own (<see cref="Skills"/>), which
/// nothing alerts for.
/// </summary>
public sealed partial class DamageGraphModule : IFeatureModule, IFightReadingsWatcher, IQuickslotWatcher, IChargeWatcher, IBuffRecorder, IFeatureStatusSource, ILayoutPreview
{
    public const string ModuleId = "damage-graph";

    /// <summary>The ids that a burst's and a mini burst's use are recorded under.</summary>
    public const string BurstSkillId = BurstCooldowns.BurstId, MiniBurstSkillId = BurstCooldowns.MiniBurstId;

    /// <summary>How often it is checked whether a fight is over because nothing is read any more.</summary>
    public static readonly TimeSpan TickInterval = TimeSpan.FromSeconds(1);

    /// <summary>How long <see cref="Stop"/> waits at most for fights still being written, so a stuck disk can't hang the app.</summary>
    internal static readonly TimeSpan StopWait = TimeSpan.FromSeconds(5);

    /// <summary>The colours offered first in the graph window.</summary>
    private static readonly string[] PresetColors = ["#4B9BF0", "#2BB39A", "#7BC043", "#F2C53C", "#D9742B", "#EF5350", "#E05A8A", "#9085E9"];

    private readonly IFightStore _store;
    private readonly Func<IFightTicker> _tickerFactory;
    private readonly List<IDisposable> _running = [];
    private readonly object _lastGate = new();
    private IModuleContext? _context;
    private FightRecording? _recording;
    private Task _saving = Task.CompletedTask;
    private SavedFight? _last;
    private bool _lastKnown;
    private bool _saveFailed;

    public DamageGraphModule()
        : this(new FightFileStore(FightFileStore.DefaultFolder), () => new DispatcherFightTicker(TickInterval))
    {
    }

    public DamageGraphModule(IFightStore store, Func<IFightTicker> tickerFactory)
    {
        ArgumentNullException.ThrowIfNull(store);
        ArgumentNullException.ThrowIfNull(tickerFactory);
        _store = store;
        _tickerFactory = tickerFactory;
        _uses = new UseSources(() => AllSkills, () => FeaturesInFights, () => Buffs);
    }

    public string Id => ModuleId;

    public string DisplayName => "Damage Graph";

    /// <summary>
    /// The icons of the recorded buffs. Nothing else: the panel is searched for, and the HP % has a fixed place. Read again
    /// each time.
    /// </summary>
    public CalibrationRequirements CalibrationRequirements => Buffs.Count == 0
        ? CalibrationRequirements.None
        : new CalibrationRequirements(
            [new RegionRequirement(KnownRegions.BuffBar, "Buff Bar"), new RegionRequirement(KnownRegions.BuffFavorites, "Buff Favorites", IsOptional: true)],
            Buffs.Select(b => new IconRequirement(
                b.Id, $"{b.Name} Icon", [KnownRegions.BuffBar, KnownRegions.BuffFavorites],
                "Box its icon in the buff bar while it is fresh, before a number shows on it. Too quick to screenshot? Use \"Record\".",
                "Don't take the icon once a countdown number has appeared on it or it has darkened.",
                IsOptional: true))); // the page says when one is missing; it is no reason to ask for calibration

    public bool IsRunning => _running.Count > 0;

    /// <summary>Where the fights are saved.</summary>
    public string Folder => _store.Folder;

    /// <summary>True if the newest fight couldn't be saved.</summary>
    public bool SaveFailed
    {
        get
        {
            lock (_lastGate)
            {
                return _saveFailed;
            }
        }
    }

    /// <summary>A fight was saved, or couldn't be. Raised on a background thread.</summary>
    public event EventHandler? FightSaved;

    public void Initialize(IModuleContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        if (_context is not null)
        {
            throw new InvalidOperationException("Initialize can only be called once.");
        }
        _context = context;
        LoadSkills();
        context.TemplateImages.Changed += OnIconsChanged;
        if (context.Character is { } character)
        {
            character.Changed += OnCharacterChanged;
        }
    }

    public void Start()
    {
        var context = _context ?? throw new InvalidOperationException("Initialize must be called before Start.");
        if (IsRunning)
        {
            return;
        }
        var recording = _recording = new FightRecording(
            context.Events, context.Clock, new FightSources(() => AllSkills, () => Buffs, () => FeaturesInFights),
            fight => Save(fight with { Character = _characterId }), () => TimeSpan.FromSeconds(ShortestSeconds), Announce, OnFightStarted,
            OnFightEnded, () => RecordBossFights, () => RecordAnalysis,
            () => { if (BannerWhenSaved) { TellTooShort(); } }, endAfter: () => TimeSpan.FromSeconds(LogEndSeconds),
            handIgnoresShortest: () => ByHandIgnoresShortest);
        _remindedAt = null;
        ForgetReads();
        _running.Add(context.Events.Subscribe<DetectionPaused>(_ => ForgetReads()));
        _running.Add(context.Events.Subscribe<BossHpRead>(SawBoss));
        _running.Add(context.Events.Subscribe<BossHpUnreadable>(SawHpCovered));
        _running.Add(context.Events.Subscribe<BattleAnalysisRead>(SawAnalysis));
        _running.Add(_tickerFactory().Start(() =>
        {
            var wasBoss = recording.IsInBossFight;
            recording.Advance(context.Clock.Now);
            if (wasBoss && !recording.IsInBossFight)
            {
                OnFightEnded(); // it waited out a transition that never ended
            }
            RemindOfAnalysis(context.Clock.Now);
            _hpSettled &= IsRecording; // the next log is told of anew
            Remind(recording, context.Clock.Now);
            RefreshLabel(); // a run that ended
        }));
    }

    public void Stop()
    {
        ForgetReads();
        foreach (var item in Enumerable.Reverse(_running))
        {
            item.Dispose();
        }
        _running.Clear();
        _recording?.Stop();
        _recording = null;
        _picture = null;
        RefreshLabel();
        // The app may be closing: a write left behind on a background thread would be cut off.
        if (!_saving.Wait(StopWait))
        {
            Trace.TraceWarning("A fight is still being saved; not waiting for it any longer.");
        }
    }

    public object? CreateSettingsView() => new DamageGraphSettingsView(this, _context);

    internal void SaveOptions(GraphOptions options)
    {
        if (_context?.Settings is { } section)
        {
            var settings = section.Get<DamageGraphSettings>();
            var before = settings.Graph?.Stats.ToDictionary(s => s.Key, s => s.Value.Ror);
            settings.Graph = options;
            section.Set(settings);
            ShareChosenRing(before, options);
        }
    }

    /// <summary>
    /// Saves fights read from a video and shows them: the longest one's graph, and the list of all if there are more. May throw.
    /// </summary>
    public async Task AddFromVideoAsync(IReadOnlyList<SavedFight> fights)
    {
        ArgumentNullException.ThrowIfNull(fights);
        var made = _context?.Clock.UtcNow ?? DateTimeOffset.UtcNow;
        var names = await Task.Run(() =>
        {
            var before = _store.List().ToHashSet(StringComparer.Ordinal);
            foreach (var fight in fights)
            {
                _store.Save(fight with { MadeUtc = made, Temporary = false }); // asked for by the player
            }
            return _store.List().Where(n => !before.Contains(n)).ToList();
        });
        lock (_lastGate)
        {
            _lastKnown = false;
        }
        FightSaved?.Invoke(this, EventArgs.Empty);
        if (names.Count > 1)
        {
            OpenSavedFights();
        }
        if (names.MaxBy(n => _store.Load(n)?.Seconds ?? 0) is { } longest)
        {
            OpenGraphs([longest], GraphPlace.OwnWindows);
        }
    }

    public FeatureStatus GetStatus(bool detectionOn) => RecordingStatus.Describe(
        detectionOn, _context is { } context ? _recording?.Progress(context.Clock.Now) : null, LastFight(), SaveFailed);

    /// <summary>The newest saved fight, or null. Reads the folder the first time only.</summary>
    public SavedFight? LastFight()
    {
        lock (_lastGate)
        {
            if (!_lastKnown)
            {
                _lastKnown = true;
                try
                {
                    _last = _store.LoadLast();
                }
                catch (Exception ex) when (ex is not OutOfMemoryException)
                {
                    Trace.TraceWarning($"Couldn't look for saved fights: {ex.Message}");
                }
            }
            return _last;
        }
    }

    // Off the UI thread, one after another; a failure costs that fight only.
    private void Save(SavedFight fight)
    {
        var picture = TakenFor(fight);
        var (tell, keep) = (BannerWhenSaved, TemporaryToKeep);
        _saving = _saving.ContinueWith(_ => Write(fight, picture, tell, keep), CancellationToken.None, TaskContinuationOptions.None, TaskScheduler.Default);
    }

    private void Write(SavedFight fight, byte[]? picture, bool tell, int keep)
    {
        var saved = false;
        try
        {
            _store.Save(fight, picture);
            saved = true;
            if (fight.Temporary)
            {
                _store.TrimTemporary(keep);
            }
        }
        catch (Exception ex)
        {
            Trace.TraceWarning($"Couldn't save the fight: {ex}");
        }
        lock (_lastGate)
        {
            _saveFailed = !saved;
            if (saved)
            {
                _last = fight;
                _lastKnown = true;
            }
        }
        try
        {
            FightSaved?.Invoke(this, EventArgs.Empty);
            if (tell)
            {
                AnnounceSaved(fight, saved);
            }
        }
        catch (Exception ex)
        {
            Trace.TraceWarning($"Showing the saved fight failed: {ex}");
        }
    }
}
