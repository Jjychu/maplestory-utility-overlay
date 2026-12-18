using MapleOverlay.Core;
using MapleOverlay.Core.Alerts;
using MapleOverlay.Core.Calibration;
using MapleOverlay.Core.Events;

namespace MapleOverlay.Features.BossBind;

/// <summary>
/// Boss bind warning: when a boss binds the player (the bind icon under the boss HP bar, see <c>BossBindDetector</c>),
/// alerts at the chosen times before it ends and when it ends, each as a banner, a sound and a screen glow. The end time
/// is worked out from the number read on the icon; one read is enough, later reads correct it.
/// </summary>
public sealed class BossBindModule : IFeatureModule
{
    public const string ModuleId = "boss-bind";

    /// <summary>Template id of the bind icon; the detector looks for it under the boss HP bar.</summary>
    public const string IconId = "boss-bind";

    /// <summary>How often the end time is checked.</summary>
    public static readonly TimeSpan TickInterval = TimeSpan.FromMilliseconds(100);

    /// <summary>
    /// A number read on the icon is taken as this much further from the end than it shows: the game most likely shows the
    /// whole seconds left rounded up, so the real time left is between the number and the number minus one. Not yet
    /// checked against real frames.
    /// </summary>
    internal static readonly TimeSpan ReadBias = TimeSpan.FromSeconds(0.5);

    private static readonly CalibrationRequirements Requirements = new(
        [],
        [
            new IconRequirement(
                IconId, "Bind icon", [],
                "Box the debuff icon under the boss HP bar while a boss has you bound",
                Anywhere: true),
        ]);

    private readonly Func<IBindTicker> _tickerFactory;
    private readonly List<IDisposable> _running = [];
    private readonly HashSet<int> _fired = [];
    private IModuleContext? _context;
    private bool _showing;
    private bool _estimated;
    private TimeSpan _endsAt;

    public BossBindModule()
        : this(new BossBindSettings(), () => new DispatcherBindTicker(TickInterval))
    {
    }

    public BossBindModule(BossBindSettings settings, Func<IBindTicker> tickerFactory)
    {
        ArgumentNullException.ThrowIfNull(settings);
        ArgumentNullException.ThrowIfNull(tickerFactory);
        Settings = settings;
        _tickerFactory = tickerFactory;
    }

    public string Id => ModuleId;

    public string DisplayName => "Boss Bind";

    public CalibrationRequirements CalibrationRequirements => Requirements;

    public BossBindSettings Settings { get; }

    public bool IsRunning => _running.Count > 0;

    /// <summary>True from the bind icon showing to it going.</summary>
    public bool BindShowing => _showing;

    public void Initialize(IModuleContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        if (_context is not null)
        {
            throw new InvalidOperationException("Initialize can only be called once.");
        }
        _context = context;
        Settings.CopyFrom(context.Settings.Get<BossBindSettings>());
        Settings.PropertyChanged += (_, _) => context.Settings.Set(Settings);
    }

    public void Start()
    {
        var context = _context ?? throw new InvalidOperationException("Initialize must be called before Start.");
        if (IsRunning)
        {
            return;
        }
        _running.Add(context.Events.Subscribe<BossBindAppeared>(OnAppeared));
        _running.Add(context.Events.Subscribe<BossBindTimerRead>(OnRead));
        _running.Add(context.Events.Subscribe<BossBindEnded>(OnEnded));
        _running.Add(context.Events.Subscribe<DetectionPaused>(_ => Reset()));
        _running.Add(context.Events.Subscribe<BossFightEnded>(_ => Reset()));
        _running.Add(_tickerFactory().Start(Tick));
    }

    public void Stop()
    {
        foreach (var item in Enumerable.Reverse(_running))
        {
            item.Dispose();
        }
        _running.Clear();
        Reset();
    }

    public object? CreateWidget() => null;

    public object? CreateSettingsView() => new BossBindSettingsView(_context, Settings, Test) { DataContext = Settings };

    /// <summary>Plays the alerts that are switched on, as the end of a bind would.</summary>
    public void Test() => Alert("Bind ending in 3s");

    private void Reset()
    {
        _showing = false;
        _estimated = false;
        _fired.Clear();
    }

    private void OnAppeared(BossBindAppeared evt)
    {
        Reset();
        _showing = true;
    }

    private void OnRead(BossBindTimerRead evt)
    {
        if (!_showing)
        {
            return;
        }
        var remaining = evt.Remaining;
        _endsAt = evt.Timestamp + remaining - ReadBias;
        if (!_estimated)
        {
            // The first time left seen: a warning that was already past (a bind shorter than it) is skipped, not alerted late.
            _estimated = true;
            foreach (var lead in Settings.WarnSeconds.Where(s => s > remaining.TotalSeconds))
            {
                _fired.Add(lead);
            }
        }
        Tick();
    }

    private void OnEnded(BossBindEnded evt)
    {
        var alertEnd = _showing && !evt.BarLost && !_fired.Contains(0);
        Reset();
        if (alertEnd && Settings.AlertAtEnd)
        {
            Alert("Bind ended");
        }
    }

    private void Tick()
    {
        if (_context is null || !_showing || !_estimated)
        {
            return;
        }
        var left = _endsAt - _context.Clock.Now;
        var due = Settings.WarnSeconds.Where(s => !_fired.Contains(s) && left.TotalSeconds <= s).ToList();
        foreach (var lead in due)
        {
            _fired.Add(lead);
        }
        if (due.Count > 0)
        {
            // Several at once (a late first read) are one alert, for the nearest.
            Alert($"Bind ending in {due.Min()}s");
        }
        if (left <= TimeSpan.Zero && _fired.Add(0) && Settings.AlertAtEnd)
        {
            Alert("Bind ended");
        }
    }

    private void Alert(string text)
    {
        if (_context?.Alerts is not { } alerts)
        {
            return;
        }
        if (Settings.ShowBanner)
        {
            alerts.Banner.Show(text, _context.TemplateImages.Get(IconId), ModuleId);
        }
        if (Settings.ScreenGlow)
        {
            var tuning = alerts.GlowDefaults;
            alerts.Flash.FlashBorder(
                AlertColor.ParseOr(Settings.GlowColor, AlertColor.DefaultGlow), tuning.Intensity,
                TimeSpan.FromMilliseconds(tuning.Milliseconds), new ScreenGlowLook());
        }
        if (Settings.PlaySound)
        {
            alerts.Sound.Play(Settings.SoundPath, Settings.SoundVolume);
        }
    }
}
