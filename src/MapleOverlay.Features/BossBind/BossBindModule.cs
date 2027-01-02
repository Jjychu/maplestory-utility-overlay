using MapleOverlay.Core;
using MapleOverlay.Core.Alerts;
using MapleOverlay.Core.Calibration;
using MapleOverlay.Core.Events;

namespace MapleOverlay.Features.BossBind;

/// <summary>
/// Boss bind warning: when the player binds the boss (the bind icon under the boss HP bar, see <c>BossBindDetector</c>),
/// alerts at the chosen times before it ends and when it ends, each as a banner, a sound and a screen glow. The end time
/// is worked out from the number read on the icon; one read is enough, later reads correct it.
/// </summary>
public sealed partial class BossBindModule : IFeatureModule
{
    public const string ModuleId = "boss-bind";

    /// <summary>Template id of the bind icon; the detector looks for it under the boss HP bar.</summary>
    public const string IconId = KnownIcons.BossBind;

    /// <summary>How often the end time is checked.</summary>
    public static readonly TimeSpan TickInterval = TimeSpan.FromMilliseconds(100);

    /// <summary>
    /// What is added to a number read on the icon (stamped with the first frame that showed it) for the end time. None: a
    /// warning at N fires the moment N is read. Each of 1 s, 0.67 s and 0.33 s felt a third of a second late in game.
    /// </summary>
    internal static readonly TimeSpan ReadOffset = TimeSpan.Zero;

    /// <summary>
    /// The end alert comes at the estimated end (the last number read plus its seconds), this much late by default
    /// (<see cref="BossBindSettings.EndDelayMilliseconds"/>, set on the page; 0.1 s and then 0.3 s were early in game), or
    /// with the icon going if that is first. It does not wait for the icon: the game keeps the icon, flashing, on screen
    /// for 1 to 3 s after the bind has really ended (measured on the maintainer's 720p frames), and the number is gone for
    /// the last second, so the icon going is the later and less exact sign. Was 1.5 s, which put the alert 1.5 s late.
    /// </summary>
    internal static readonly TimeSpan EndGrace = TimeSpan.FromMilliseconds(BossBindSettings.DefaultEndDelayMilliseconds);

    /// <summary>
    /// A number read that puts the end this much later than before is a bind that was extended (bound again while the
    /// icon still showed): the warnings and the end alert are armed again, as for a new bind. Reads of the same bind
    /// move the end by a frame or two only.
    /// </summary>
    internal static readonly TimeSpan ExtensionJump = TimeSpan.FromSeconds(1);

    private static readonly CalibrationRequirements Requirements = new(
        [],
        [
            new IconRequirement(
                IconId, "Bind Icon", [],
                "Box the bind icon under the boss HP bar while you have the boss bound",
                Anywhere: true),
        ]);

    private readonly Func<IBindTicker> _tickerFactory;
    private readonly List<IDisposable> _running = [];
    private readonly HashSet<int> _fired = [];
    private IModuleContext? _context;
    private bool _showing;
    private bool _estimated;
    private int? _counted;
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
        Settings.PropertyChanged += (_, _) => ChangesTogether.Then(this, "save", () => context.Settings.Set(Settings));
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
    public void Test() => Alert("Boss bind ending in 3s", time: -1); // no time of its own, so none of the per-time switches

    private void Reset()
    {
        _showing = false;
        _estimated = false;
        _counted = null;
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
        var endsAt = evt.Timestamp + remaining + ReadOffset;
        if (_estimated && endsAt - _endsAt >= ExtensionJump)
        {
            // Extended: what already went off belongs to the old end. Warnings still ahead of the new one go off again.
            _estimated = false;
            _counted = null;
            _fired.Clear();
        }
        _endsAt = endsAt;
        if (!_estimated)
        {
            // The first time left seen: a warning that was already past (a bind shorter than it) is skipped, not alerted late.
            _estimated = true;
            foreach (var lead in Settings.WarnSeconds.Where(s => s > remaining.TotalSeconds + ReadOffset.TotalSeconds))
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
            Alert("Boss bind ended", 0);
        }
    }

    private void Tick()
    {
        if (_context is null || !_showing || !_estimated)
        {
            return;
        }
        var left = _endsAt - _context.Clock.Now;
        CountDown(left);
        var due = Settings.WarnSeconds.Where(s => !_fired.Contains(s) && left.TotalSeconds <= s).ToList();
        foreach (var lead in due)
        {
            _fired.Add(lead);
        }
        if (due.Count > 0)
        {
            // Several at once (a late first read) are one alert, for the nearest.
            // Inside the countdown the banner shows each second itself, so a warning's banner would be shown twice.
            Alert($"Boss bind ending in {due.Min()}s", due.Min(), banner: !InCountdown(due.Min()));
        }
        if (left <= -TimeSpan.FromMilliseconds(Settings.EndDelayMilliseconds) && _fired.Add(0) && Settings.AlertAtEnd)
        {
            Alert("Boss bind ended", 0);
        }
    }

    private bool InCountdown(int seconds) => Settings.CountdownSeconds > 0 && seconds >= 1 && seconds <= Settings.CountdownSeconds;

    /// <summary>
    /// For the last <see cref="BossBindSettings.CountdownSeconds"/> the banner counts down a second at a time, each with
    /// the tick sound if it is on. Each second shows once, however often it is looked at.
    /// </summary>
    private void CountDown(TimeSpan left)
    {
        var seconds = (int)Math.Ceiling(left.TotalSeconds);
        if (!InCountdown(seconds) || (_counted is { } last && seconds >= last) || _context?.Alerts is not { } alerts)
        {
            return;
        }
        _counted = seconds;
        if (Settings.ShowBanner)
        {
            alerts.BossBindBanner.Show($"Boss bind ending in {seconds}s", _context.TemplateImages.Get(IconId), ModuleId);
        }
        if (Settings.TickSound)
        {
            alerts.Sound.PlayTick(Settings.TickSoundPath, Settings.TickSoundVolume);
        }
    }

    // time is the warning's own (0: the end), whose banner and sound can each be off.
    private void Alert(string text, int time, bool banner = true)
    {
        if (_context?.Alerts is not { } alerts)
        {
            return;
        }
        if (banner && Settings.ShowBanner && !Settings.BannerOffTimes.Contains(time))
        {
            alerts.BossBindBanner.Show(text, _context.TemplateImages.Get(IconId), ModuleId);
        }
        if (Settings.ScreenGlow)
        {
            ScreenGlowLimits.Flash(alerts.Flash, Settings);
        }
        if (Settings.PlaySound && !Settings.SoundOffTimes.Contains(time))
        {
            alerts.Sound.Play(Settings.SoundPath, Settings.SoundVolume);
        }
    }
}
