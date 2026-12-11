using System.ComponentModel;
using MapleOverlay.Core;
using MapleOverlay.Core.Calibration;
using MapleOverlay.Core.Events;

namespace MapleOverlay.Features.Fatal;

/// <summary>
/// Fatal tracker: when the Fatal buff appears, shows the Fatal icon with a countdown to the next trigger
/// (30 s after the start of the last one) and hides it once Fatal stops triggering.
/// </summary>
public sealed class FatalModule : IFeatureModule
{
    /// <summary>Icon template id of the Fatal buff; also the buff id in <see cref="BuffAppeared"/> events.</summary>
    public const string FatalIconId = "fatal";

    /// <summary>How often the countdown redraws. Short enough that the zero lands on time.</summary>
    public static readonly TimeSpan TickInterval = TimeSpan.FromMilliseconds(100);

    private static readonly CalibrationRequirements Requirements = new(
        [
            new RegionRequirement(KnownRegions.BuffBar, "Buff bar"),
            new RegionRequirement(KnownRegions.BuffFavorites, "Buff favorites", IsOptional: true),
        ],
        [
            new IconRequirement(FatalIconId, "Fatal buff icon (\"DAM\" hourglass)",
                [KnownRegions.BuffBar, KnownRegions.BuffFavorites]),
        ]);

    private readonly Func<ICountdownTicker> _tickerFactory;
    private readonly FatalTracker _tracker = new();
    private readonly List<IDisposable> _running = [];
    private IModuleContext? _context;
    private bool _bossFight;

    public FatalModule()
        : this(new FatalSettings(), () => new DispatcherCountdownTicker(TickInterval))
    {
    }

    public FatalModule(FatalSettings settings, Func<ICountdownTicker> tickerFactory)
    {
        ArgumentNullException.ThrowIfNull(settings);
        ArgumentNullException.ThrowIfNull(tickerFactory);
        Settings = settings;
        _tickerFactory = tickerFactory;
        Widget = new FatalWidgetViewModel { Size = settings.IconSize, DigitSizePercent = settings.DigitSizePercent };
    }

    public string Id => "fatal";

    public string DisplayName => "Fatal tracker";

    public CalibrationRequirements CalibrationRequirements => Requirements;

    public FatalSettings Settings { get; }

    /// <summary>State the widget binds to.</summary>
    public FatalWidgetViewModel Widget { get; }

    public bool IsRunning => _running.Count > 0;

    public void Initialize(IModuleContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        if (_context is not null)
        {
            throw new InvalidOperationException("Initialize can only be called once.");
        }
        _context = context;

        // Load the saved settings into the instance the settings view binds to, then save every later change.
        Settings.CopyFrom(context.Settings.Get<FatalSettings>());
        Widget.Size = Settings.IconSize;
        Widget.DigitSizePercent = Settings.DigitSizePercent;
        Settings.PropertyChanged += (_, _) => context.Settings.Set(Settings);
    }

    public void Start()
    {
        var context = _context ?? throw new InvalidOperationException("Initialize must be called before Start.");
        if (IsRunning)
        {
            return;
        }

        Settings.PropertyChanged += OnSettingsChanged;
        _running.Add(new Unsubscriber(() => Settings.PropertyChanged -= OnSettingsChanged));
        _running.Add(context.Events.Subscribe<BuffAppeared>(OnBuffAppeared));
        _running.Add(context.Events.Subscribe<BuffDisappeared>(OnBuffDisappeared));
        _running.Add(context.Events.Subscribe<BossFightStarted>(_ => SetBossFight(true)));
        _running.Add(context.Events.Subscribe<BossFightEnded>(_ => SetBossFight(false)));
        _running.Add(_tickerFactory().Start(Refresh));
        context.TemplateImages.Changed += OnTemplateImagesChanged;
        _running.Add(new Unsubscriber(() => context.TemplateImages.Changed -= OnTemplateImagesChanged));
        LoadIcon();
        Widget.Size = Settings.IconSize;
        Widget.DigitSizePercent = Settings.DigitSizePercent;
        Refresh();
    }

    public void Stop()
    {
        foreach (var item in Enumerable.Reverse(_running))
        {
            item.Dispose();
        }
        _running.Clear();
        _tracker.Reset();
        _bossFight = false;
        Widget.Hide();
    }

    public object? CreateWidget() => new FatalWidget { DataContext = Widget };

    public object? CreateSettingsView() => new FatalSettingsView { DataContext = Settings };

    private void OnTemplateImagesChanged(object? sender, EventArgs e) => LoadIcon();

    /// <summary>Takes the icon from the player's profile; it doesn't touch the countdown. No template keeps the placeholder.</summary>
    private void LoadIcon() => Widget.SetIcon(_context?.TemplateImages.Get(FatalIconId));

    private void OnBuffAppeared(BuffAppeared evt)
    {
        if (!Settings.Enabled || evt.BuffId != FatalIconId)
        {
            return;
        }
        _tracker.OnTrigger(evt.Timestamp);
        Refresh();
    }

    private void OnBuffDisappeared(BuffDisappeared evt)
    {
        if (!Settings.Enabled || evt.BuffId != FatalIconId)
        {
            return;
        }
        _tracker.OnBuffGone(evt.Timestamp);
        Refresh();
    }

    private void OnSettingsChanged(object? sender, PropertyChangedEventArgs e)
    {
        switch (e.PropertyName)
        {
            case nameof(FatalSettings.IconSize):
                Widget.Size = Settings.IconSize;
                break;
            case nameof(FatalSettings.DigitSizePercent):
                Widget.DigitSizePercent = Settings.DigitSizePercent;
                break;
            case nameof(FatalSettings.Enabled) when !Settings.Enabled:
                _tracker.Reset();
                Widget.Hide();
                break;
            case nameof(FatalSettings.Enabled):
            case nameof(FatalSettings.DisplayMode):
                Refresh();
                break;
        }
    }

    private void SetBossFight(bool inFight)
    {
        _bossFight = inFight;
        Refresh();
    }

    private void Refresh()
    {
        if (_context is null || !Settings.Enabled)
        {
            Widget.Hide();
            return;
        }

        var now = _context.Clock.Now;
        var update = _tracker.Update(now, Settings.LeadAlertSeconds);
        if ((update.ReachedZero && Settings.PlaySoundAtZero) || update.LeadsReached.Count > 0)
        {
            // One sound even if several alerts fall in the same update (they'd just stack on top of each other).
            _context.Alerts.Sound.Play();
        }

        if (Settings.DisplayMode == FatalDisplayMode.BossFightsOnly && !_bossFight)
        {
            Widget.Hide();
        }
        else if (_tracker.Remaining(now) is { } remaining)
        {
            Widget.Show(remaining);
        }
        else if (Settings.DisplayMode == FatalDisplayMode.HideWhenStopped)
        {
            Widget.Hide();
        }
        else
        {
            Widget.ShowIdle();
        }
    }

    private sealed class Unsubscriber(Action action) : IDisposable
    {
        public void Dispose() => action();
    }
}
