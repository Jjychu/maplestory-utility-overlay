using System.Diagnostics;
using MapleOverlay.Core;
using MapleOverlay.Core.Calibration;
using MapleOverlay.Core.Events;
using MapleOverlay.Features.DamageGraph.Graph;

namespace MapleOverlay.Features.DamageGraph;

/// <summary>
/// Records boss fights and training dummy runs (<see cref="FightRecorder"/>) from the game's Battle Analysis total and the
/// boss's HP %, and saves each one (<see cref="IFightStore"/>). <see cref="OpenGraph"/> shows them. Off by default;
/// the App reads the panel and the HP % only while it is on (<see cref="IFightReadingsWatcher"/>). The uses, buffs and
/// binds come from what the other features watch and from a list of the module's own (<see cref="Skills"/>), which
/// nothing alerts for.
/// </summary>
public sealed partial class DamageGraphModule : IFeatureModule, IFightReadingsWatcher, IQuickslotWatcher, IChargeWatcher, IBuffRecorder
{
    public const string ModuleId = "damage-graph";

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
    private FightRecorder? _recorder;
    private Task _saving = Task.CompletedTask;
    private SavedFight? _last;
    private bool _lastKnown;
    private bool _saveFailed;
    private FightGraphWindow? _window;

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
        _uses = new UseSources(() => Skills, () => OtherFeatures, () => Buffs);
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
            [new RegionRequirement(KnownRegions.BuffBar, "Buff bar"), new RegionRequirement(KnownRegions.BuffFavorites, "Buff favorites", IsOptional: true)],
            Buffs.Select(b => new IconRequirement(
                b.Id, $"{b.Name} icon", [KnownRegions.BuffBar, KnownRegions.BuffFavorites],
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
        var recorder = _recorder = new FightRecorder(context.Clock, fight => Save(fight with { Character = _characterId }), _uses.Counts, _uses.NameOf, _uses.CountsBuff);
        // DetectionPaused doesn't end a fight: a pause is a gap in the readings.
        _running.Add(context.Events.Subscribe<BossFightStarted>(evt => OnFightStarted(recorder, evt)));
        _running.Add(context.Events.Subscribe<BossFightEnded>(evt =>
        {
            recorder.On(evt);
            _picture = null; // of a fight that wasn't worth saving
        }));
        _running.Add(context.Events.Subscribe<BossHpRead>(recorder.On));
        _running.Add(context.Events.Subscribe<BattleAnalysisRead>(recorder.On));
        _running.Add(context.Events.Subscribe<SkillUsed>(recorder.On));
        _running.Add(context.Events.Subscribe<CooldownRead>(recorder.On));
        _running.Add(context.Events.Subscribe<CooldownRestarted>(recorder.On));
        _running.Add(context.Events.Subscribe<SkillReady>(recorder.On));
        _running.Add(context.Events.Subscribe<SkillSeenReady>(recorder.On));
        _running.Add(context.Events.Subscribe<ChargeCountRead>(recorder.On));
        _running.Add(context.Events.Subscribe<QuickslotBarHidden>(_ => recorder.QuickslotsUnseen()));
        _running.Add(context.Events.Subscribe<DetectionPaused>(_ => recorder.QuickslotsUnseen()));
        _running.Add(context.Events.Subscribe<BuffAppeared>(recorder.On));
        _running.Add(context.Events.Subscribe<BuffDisappeared>(recorder.On));
        _running.Add(context.Events.Subscribe<BossBindAppeared>(recorder.On));
        _running.Add(context.Events.Subscribe<BossBindEnded>(recorder.On));
        _running.Add(_tickerFactory().Start(() => recorder.Advance(context.Clock.Now)));
    }

    public void Stop()
    {
        foreach (var item in Enumerable.Reverse(_running))
        {
            item.Dispose();
        }
        _running.Clear();
        _recorder?.Stop();
        _recorder = null;
        _picture = null;
        // The app may be closing: a write left behind on a background thread would be cut off.
        if (!_saving.Wait(StopWait))
        {
            Trace.TraceWarning("A fight is still being saved; not waiting for it any longer.");
        }
    }

    public object? CreateWidget() => null;

    public object? CreateSettingsView() => new DamageGraphSettingsView(this, _context);

    /// <summary>Opens the graph window at the newest saved fight, in place of one already open. Only ever called by the player.</summary>
    public void OpenGraph() => OpenGraph(null);

    private void OpenGraph(string? name)
    {
        var browser = new FightBrowser(_store);
        if (!(name is null ? browser.Newest() : browser.Go(name)))
        {
            return;
        }
        _window?.Close();
        var settings = _context?.Settings;
        _window = new FightGraphWindow(
            browser, settings?.Get<DamageGraphSettings>().Graph ?? new GraphOptions(), SaveOptions, new SkillLooks(_context?.TemplateImages, _uses.Find),
            _characterId, (choice, recent) => _context?.Alerts.CreateColorOptions(choice, recent, PresetColors));
        _window.Closed += (sender, _) => _window = ReferenceEquals(sender, _window) ? null : _window;
        _window.Show();
        _window.Activate();
    }

    private void SaveOptions(GraphOptions options)
    {
        if (_context?.Settings is { } section)
        {
            var settings = section.Get<DamageGraphSettings>();
            settings.Graph = options;
            section.Set(settings);
        }
    }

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
        _saving = _saving.ContinueWith(_ => Write(fight, picture), CancellationToken.None, TaskContinuationOptions.None, TaskScheduler.Default);
    }

    private void Write(SavedFight fight, byte[]? picture)
    {
        var saved = false;
        try
        {
            _store.Save(fight, picture);
            saved = true;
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
        }
        catch (Exception ex)
        {
            Trace.TraceWarning($"Showing the saved fight failed: {ex}");
        }
    }
}
