using System.ComponentModel;
using MapleOverlay.Core;
using MapleOverlay.Core.Calibration;
using MapleOverlay.Core.Events;

namespace MapleOverlay.Features.Fatal;

/// <summary>
/// Fatal tracker: when the Fatal buff appears, shows the Fatal icon with a countdown to the next trigger
/// (30 s after the start of the last one) and hides it once Fatal stops triggering.
/// </summary>
public sealed partial class FatalModule : IFeatureModule, ILayoutPreview, IWatchedItems
{
    /// <summary>Icon template id of the Fatal buff; also the buff id in <see cref="BuffAppeared"/> events.</summary>
    public const string FatalIconId = "fatal";

    /// <summary>How often the countdown redraws. Short enough that the zero lands on time.</summary>
    public static readonly TimeSpan TickInterval = TimeSpan.FromMilliseconds(100);

    /// <summary>The countdown shown in edit layout.</summary>
    public static readonly TimeSpan SampleRemaining = TimeSpan.FromSeconds(20);

    private static readonly CalibrationRequirements Requirements = new(
        [
            new RegionRequirement(KnownRegions.BuffBar, "Buff Bar"),
            new RegionRequirement(KnownRegions.BuffFavorites, "Buff Favorites", IsOptional: true),
        ],
        [
            new IconRequirement(FatalIconId, "Fatal",
                [KnownRegions.BuffBar, KnownRegions.BuffFavorites]),
        ]);

    private readonly Func<ICountdownTicker> _tickerFactory;
    private readonly FatalTracker _tracker = new();
    private readonly List<IDisposable> _running = [];
    private IModuleContext? _context;
    private bool _bossFight;
    private bool _layoutPreview;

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
        Widget = new FatalWidgetViewModel();
        ApplyLook();
    }

    public string Id => "fatal";

    public string DisplayName => "Fatal Tracker";

    public IReadOnlyList<WatchedItem> WatchedItems { get; } = [new WatchedItem(FatalIconId, "Fatal", IsBuff: true)];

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
        ApplyLook();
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
        _running.Add(context.Events.Subscribe<DetectionPaused>(_ => _tracker.OnSightLost()));
        _running.Add(context.Events.Subscribe<BossFightStarted>(_ => SetBossFight(true)));
        _running.Add(context.Events.Subscribe<BossFightEnded>(_ => SetBossFight(false)));
        _running.Add(_tickerFactory().Start(Refresh));
        context.TemplateImages.Changed += OnTemplateImagesChanged;
        _running.Add(new Unsubscriber(() => context.TemplateImages.Changed -= OnTemplateImagesChanged));
        LoadIcon();
        ApplyLook();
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

    public void SetLayoutPreview(bool on)
    {
        _layoutPreview = on;
        if (IsRunning)
        {
            Refresh();
        }
    }

    public object? CreateWidget() => new FatalWidget { DataContext = Widget };

    public object? CreateSettingsView() => new FatalSettingsView(_context) { DataContext = Settings };

    private void ApplyLook()
    {
        Widget.Size = Settings.IconSize;
        Widget.DigitSizePercent = Settings.DigitSizePercent;
        Widget.DigitStyleId = Settings.DigitStyleId;
        Widget.DigitColorHex = Settings.DigitColorHex;
    }

    private void OnTemplateImagesChanged(object? sender, EventArgs e) => LoadIcon();

    /// <summary>Takes the icon from the player's profile; it doesn't touch the countdown. No template keeps the placeholder.</summary>
    private void LoadIcon() => Widget.SetIcon(_context?.TemplateImages.Get(FatalIconId));

    private void OnBuffAppeared(BuffAppeared evt)
    {
        if (evt.BuffId != FatalIconId)
        {
            return;
        }
        _tracker.OnTrigger(evt.Timestamp);
        Refresh();
    }

    private void OnBuffDisappeared(BuffDisappeared evt)
    {
        if (evt.BuffId != FatalIconId)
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
            case nameof(FatalSettings.DigitStyleId):
                Widget.DigitStyleId = Settings.DigitStyleId;
                break;
            case nameof(FatalSettings.DigitColorHex):
                Widget.DigitColorHex = Settings.DigitColorHex;
                break;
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
        if (_context is null)
        {
            Widget.Hide();
            return;
        }

        var now = _context.Clock.Now;
        var update = _tracker.Update(now, Settings.LeadAlertSeconds);
        if (Settings.PlaySound && ((update.ReachedZero && Settings.PlaySoundAtZero) || update.LeadsReached.Count > 0))
        {
            // One sound even if several alerts fall in the same update (they'd just stack on top of each other).
            _context.Alerts.Sound.Play(Settings.SoundPath, Settings.SoundVolume);
        }

        if (_layoutPreview)
        {
            Widget.Show(SampleRemaining);
        }
        else if (Settings.DisplayMode == FatalDisplayMode.BossFightsOnly && !_bossFight)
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
