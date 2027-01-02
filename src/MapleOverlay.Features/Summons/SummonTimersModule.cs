using System.ComponentModel;
using System.Windows.Threading;
using MapleOverlay.Core;
using MapleOverlay.Core.Alerts;
using MapleOverlay.Core.Calibration;
using MapleOverlay.Core.Events;

namespace MapleOverlay.Features.Summons;

/// <summary>
/// Summon timers: warns a chosen number of seconds before Janus, Erda Shower or a class summon runs out, by the
/// countdown read on the summon's buff icon (<see cref="BuffTimerRead"/>). Each warning time warns once per cast:
/// banner and sound and, with a quickslot picked, a glow. The glow either starts at a warning and lasts until the
/// summon is recast, or (<see cref="Summon.GlowWhenReady"/>) starts at the slot's <see cref="SkillReady"/> and lasts
/// until <see cref="SkillUsed"/>; at most the summon's max duration (<see cref="Summon.GlowSeconds"/>) either way. The number going up means a recast, and so
/// does the icon showing again once the time is out. Under 5 seconds and after the end the icon has no number, so the
/// time is counted on from the last one read; an icon that goes away well before that was dismissed and warns no more.
/// While the quickslot bar is hidden (a cutscene) the quickslot glow pauses and comes back for the time it had left
/// (<see cref="ResumableGlows"/>). No overlay widget.
/// </summary>
/// <remarks>
/// The warning is latched on the number, not on the icon appearing: the detectors are rebuilt on recalibration and
/// resize, and the same cast must not warn twice.
/// </remarks>
public sealed partial class SummonTimersModule : IFeatureModule, IBuffCountdownWatcher, IQuickslotWatcher, IWatchedItems, ISharedIconUser
{
    /// <summary>Keys the saved settings: never change it.</summary>
    public const string ModuleId = "summon-timers";

    

    /// <summary>No more warnings this long after a summon ran out, however long it isn't recast.</summary>
    public static readonly TimeSpan AfterEndLimit = TimeSpan.FromMinutes(5);

    /// <summary>An icon gone with more than this left was dismissed, not run out.</summary>
    private static readonly TimeSpan DismissedMargin = TimeSpan.FromSeconds(10);

    private static readonly TimeSpan TickInterval = TimeSpan.FromMilliseconds(250);

    /// <summary>A reading this long after the last cast must have ended is a new cast, whatever its number.</summary>
    private static readonly TimeSpan EndedSlack = TimeSpan.FromSeconds(2);

    private const string FreshHint =
        "The easiest way is the summon's icon in the skill menu: open it and box the icon there. Or cast the summon and "
        + "take its icon while it is completely fresh, before any timer number shows on it. "
        + "Too quick to screenshot? Use \"Record\".";

    private const string BoxTips = "Don't take the icon once a countdown number has appeared on it or it has darkened.";

    private readonly Dictionary<string, Cast> _casts = new(StringComparer.Ordinal);

    /// <summary>Summons whose glow this module started and hasn't stopped, with the slot it is on.</summary>
    private readonly Dictionary<string, QuickslotSlot> _glowing = new(StringComparer.Ordinal);

    private readonly List<IDisposable> _running = [];

    /// <summary>Calibrated icons as last read: reading one loads the profile, and the page's sliders change often.</summary>
    private readonly Dictionary<string, TemplateImageData?> _icons = new(StringComparer.Ordinal);
    private IModuleContext? _context;
    private TimeSpan? _lastSoundAt;
    private bool _loading;

    /// <summary>The preset whose summons are in use, to notice a switch.</summary>
    private SummonPreset? _preset;
    private string? _characterId;
    private ISharedIconSource? _sharedIcons;

    private readonly Func<TimeSpan, Action, IDisposable> _startTimer;

    /// <param name="startTimer">Runs an action at an interval until disposed; null for a UI-thread timer.</param>
    public SummonTimersModule(Func<TimeSpan, Action, IDisposable>? startTimer = null)
    {
        _startTimer = startTimer ?? StartDispatcherTimer;
        _glows = new ResumableGlows(
            () => _context?.Alerts?.Flash,
            () => TimeSpan.FromMilliseconds(_context?.Alerts?.GlowDefaults.Milliseconds ?? new AlertSettings().FlashMilliseconds));
    }

    /// <summary>The quickslot glows of real warnings (not the Test button's), paused while the quickslot bar is hidden.</summary>
    private readonly ResumableGlows _glows;

    /// <summary>When the quickslot bar went, while it is gone.</summary>
    private TimeSpan? _barHiddenAt;

    public event EventHandler? CountdownIconsChanged;

    public event EventHandler? QuickslotWatchesChanged;

    /// <summary>The slots of summons whose glow waits for the skill to come off cooldown.</summary>
    public IReadOnlyList<QuickslotWatch> QuickslotWatches => Settings.Summons
        .Where(IsSlotWatched)
        .Select(s => new QuickslotWatch(s.Id, s.Slot, s.Picture?.ToImage()))
        .ToList();

    // The boxed icon comes first: the slot's picture may have been taken on cooldown, with the number on it.
    // Uses of a watched slot are published under the summon's id, what its icon does under the icon's.
    public IReadOnlyList<WatchedItem> WatchedItems =>
        [.. Settings.Summons.Select(s => new WatchedItem(IsSlotWatched(s) ? s.Id : IconIdOf(s), s.Name, IsSlotWatched(s) ? s.Slot : null, s.Enabled, s.Icon ?? s.Picture?.ToImage(), IsBuff: true))];

    private static bool IsSlotWatched(Summon summon) => summon is { Enabled: true, Glow: true, GlowWhenReady: true, Slot: not null };

    public SummonSettings Settings { get; } = new();

    public string Id => ModuleId;

    public string DisplayName => "Summon Notifier";

    public bool IsRunning => _running.Count > 0;

    public IReadOnlyList<string> CountdownIconIds => Settings.Summons.Where(s => s.Enabled).Select(IconIdOf).Distinct().ToList();

    public void UseSharedIcons(ISharedIconSource source)
    {
        ArgumentNullException.ThrowIfNull(source);
        _sharedIcons = source;
        source.SharedIconsChanged += (_, _) => OnSharedIconsChanged();
        OnSharedIconsChanged();
    }

    private void OnSharedIconsChanged()
    {
        Refresh();
        CountdownIconsChanged?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>
    /// The calibrated icon the summon is known by: its own, except that Ring of Restraint takes the one the other features
    /// share. Its own is used while only that one is boxed at this screen size.
    /// </summary>
    internal string IconIdOf(Summon summon)
    {
        if (summon.Id != SummonSettings.RestraintRingId || _sharedIcons?.SharedIconId(SharedIcons.RingOfRestraint) is not { } shared)
        {
            return summon.Id;
        }
        return IconOf(shared) is not null || IconOf(summon.Id) is null ? shared : summon.Id;
    }

    // A class summon added for the ring before it had a row may share the ring row's icon.
    private List<Summon> SummonsWith(string iconId) => Settings.Summons.Where(s => IconIdOf(s) == iconId).ToList();

    public bool OwnsIcon(string iconId) => iconId.StartsWith(SummonSettings.IconPrefix, StringComparison.Ordinal);

    /// <summary>One icon per summon that is on, in the buff bar or favorites; nothing while none is. Read again each time.</summary>
    public CalibrationRequirements CalibrationRequirements => RequirementsFor(Settings.Summons.Where(s => s.Enabled));

    /// <summary>A switched-off summon's icon can still be recalibrated from its page.</summary>
    public CalibrationRequirements RequestableCalibration => RequirementsFor(Settings.Summons);

    private CalibrationRequirements RequirementsFor(IEnumerable<Summon> chosen)
    {
        var summons = chosen.DistinctBy(IconIdOf).ToList();
        return summons.Count == 0
            ? CalibrationRequirements.None
            : new CalibrationRequirements(
                [
                    new RegionRequirement(KnownRegions.BuffBar, "Buff Bar"),
                    new RegionRequirement(KnownRegions.BuffFavorites, "Buff Favorites", IsOptional: true),
                ],
                summons.Select(s => new IconRequirement(
                    IconIdOf(s), $"{s.Name} Icon", [KnownRegions.BuffBar, KnownRegions.BuffFavorites], FreshHint, BoxTips)));
    }

    public void Initialize(IModuleContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        if (_context is not null)
        {
            throw new InvalidOperationException("Initialize can only be called once.");
        }
        _context = context;
        Load();
        Settings.PropertyChanged += OnSettingsChanged;
        if (context.Character is { } character)
        {
            character.Changed += OnCharacterChanged;
        }
        context.TemplateImages.Changed += OnScreenChanged;
        context.Quickslots.Changed += OnScreenChanged;
        Refresh();
    }

    public void Start()
    {
        var context = _context ?? throw new InvalidOperationException("Initialize must be called before Start.");
        if (IsRunning)
        {
            return;
        }
        _running.Add(context.Events.Subscribe<BuffTimerRead>(OnTimerRead));
        _running.Add(context.Events.Subscribe<SkillReady>(OnSkillReady));
        _running.Add(context.Events.Subscribe<SkillUsed>(e => StopGlow(e.SkillId)));
        _running.Add(context.Events.Subscribe<DetectionPaused>(OnDetectionPaused));
        _running.Add(context.Events.Subscribe<BuffAppeared>(OnAppeared));
        _running.Add(context.Events.Subscribe<BuffDisappeared>(OnDisappeared));
        _running.Add(context.Events.Subscribe<BossFightStarted>(_ => _bossFight = true));
        _running.Add(context.Events.Subscribe<BossFightEnded>(_ => _bossFight = false));
        _running.Add(context.Events.Subscribe<QuickslotBarHidden>(OnQuickslotBarHidden));
        _running.Add(context.Events.Subscribe<QuickslotBarShown>(OnQuickslotBarShown));
        _running.Add(_startTimer(TickInterval, Tick));
        Refresh();
    }

    public void Stop()
    {
        foreach (var item in Enumerable.Reverse(_running))
        {
            item.Dispose();
        }
        _running.Clear();
        _casts.Clear();
        _lastSoundAt = null;
        _bossFight = false;
        StopAllGlows();
        _glows.Clear();
        _barHiddenAt = null;
    }

    /// <summary>
    /// The quickslot bar went (a cutscene, the cash shop, the login screen): the quickslot glows pause, and one that
    /// starts meanwhile waits too (<see cref="ResumableGlows"/>). Banners, sounds and screen glows aren't on the bar, so
    /// they go on as usual.
    /// </summary>
    private void OnQuickslotBarHidden(QuickslotBarHidden evt)
    {
        _barHiddenAt ??= evt.Timestamp;
        _glows.Pause(evt.Timestamp);
    }

    /// <summary>
    /// The bar is back: each paused glow shows again for the time it had left (one that lasts until the recast goes
    /// on until it), unless the bar was gone longer than <see cref="ResumableGlows.ResumeLimit"/>.
    /// </summary>
    private void OnQuickslotBarShown(QuickslotBarShown evt)
    {
        var gone = _barHiddenAt is { } at ? evt.Timestamp - at : TimeSpan.Zero;
        _barHiddenAt = null;
        if (gone > ResumableGlows.ResumeLimit)
        {
            StopAllGlows(); // forgets the paused glows
            _glows.Clear();
        }
        else
        {
            _glows.Resume(evt.Timestamp);
        }
    }

    /// <summary>True between <see cref="BossFightStarted"/> and <see cref="BossFightEnded"/>.</summary>
    private bool _bossFight;

    /// <summary>The summon is set to alert only in boss fights and none is on.</summary>
    private bool Waits(Summon summon) => summon.WaitsForBossFight && !_bossFight;

    public object? CreateWidget() => null;

    public object? CreateSettingsView() => new SummonSettingsView(
        Settings, Test, _context?.Quickslots ?? NoQuickslots.Instance, _context?.Character, _context?.Alerts,
        _context?.Actions, IconIdOf);

    /// <summary>Fires the summon's alerts now (the settings page's Test button).</summary>
    public void Test(Summon summon)
    {
        ArgumentNullException.ThrowIfNull(summon);
        Alert(summon, summon.WarnSeconds, timestamp: null);
    }

    private void OnTimerRead(BuffTimerRead evt)
    {
        foreach (var summon in SummonsWith(evt.BuffId).Where(s => s.Enabled))
        {
            OnTimerRead(summon, evt);
        }
    }

    private void OnTimerRead(Summon summon, BuffTimerRead evt)
    {
        if (!_casts.TryGetValue(summon.Id, out var cast))
        {
            _casts[summon.Id] = cast = new Cast();
        }
        else if (evt.Remaining > cast.Remaining || evt.Timestamp - cast.At > cast.Remaining + EndedSlack)
        {
            cast.WarnedAt = null;
            cast.Counted = null;
            StopGlow(summon.Id);
        }
        cast.Remaining = evt.Remaining;
        cast.At = evt.Timestamp;
        cast.Quiet = false;
        cast.HoldAtEnd = summon.EndsWithIcon;

        WarnIfDue(summon, cast, evt.Remaining, evt.Timestamp);
        CountDown(summon, cast, evt.Remaining);
    }

    /// <summary>The warnings under 5 s, after the end and the repeats, which no reading comes for.</summary>
    private void Tick()
    {
        if (_context is not { } context)
        {
            return;
        }
        var now = context.Clock.Now;
        foreach (var (id, cast) in _casts.ToList())
        {
            var left = cast.Left(now);
            if (!cast.Quiet && left >= -AfterEndLimit && Settings.Find(id) is { Enabled: true } summon)
            {
                WarnIfDue(summon, cast, left, now);
                CountDown(summon, cast, left);
            }
        }
    }

    /// <summary>
    /// For the last <see cref="Summon.CountdownSeconds"/> the banner counts down a second at a time, each with the tick
    /// sound if it is on. Each second shows once, however often it is looked at.
    /// </summary>
    private void CountDown(Summon summon, Cast cast, TimeSpan left)
    {
        var seconds = (int)Math.Ceiling(left.TotalSeconds);
        if (summon.CountdownSeconds <= 0 || seconds > summon.CountdownSeconds || seconds < 1
            || (cast.Counted is { } last && seconds >= last) || _context?.Alerts is not { } alerts)
        {
            return;
        }
        cast.Counted = seconds;
        if (Waits(summon))
        {
            return; // counted off all the same, so nothing sounds late when the fight starts
        }
        if (summon.ShowBanner)
        {
            alerts.SummonBanner.Show($"{summon.Name} ending in {seconds}s", IconOf(IconIdOf(summon)), summon.Id);
        }
        if (summon.TickSound)
        {
            alerts.Sound.PlayTick(summon.TickSoundPath, summon.TickSoundVolume);
        }
    }

    private void WarnIfDue(Summon summon, Cast cast, TimeSpan left, TimeSpan now)
    {
        // Readings can skip values (a covered number publishes nothing), so this is "at or under"; times passed
        // together warn once. A time is covered once a warning fired at or under it.
        var crossed = summon.WarnTimes.Select(s => TimeSpan.FromSeconds(s))
            .Any(t => left <= t && (cast.WarnedAt is not { } warnedAt || t < warnedAt));
        var repeat = summon.RepeatUntilRecast && cast.WarnedAt is { } last
            && last - left >= TimeSpan.FromSeconds(summon.RepeatSeconds);
        if (crossed || repeat)
        {
            cast.WarnedAt = left;
            if (!Waits(summon))
            {
                // The time this warning is for: the nearest one passed, whose banner and sound it takes.
                var time = summon.WarnTimes.Where(s => left <= TimeSpan.FromSeconds(s)).Select(s => (int?)s).Min();
                Alert(summon, (int)Math.Ceiling(left.TotalSeconds), now, time);
            }
        }
    }

    /// <summary>The icon showing again once its time is out is a recast, before any number can be read.</summary>
    private void OnAppeared(BuffAppeared evt)
    {
        foreach (var summon in SummonsWith(evt.BuffId))
        {
            if (_casts.TryGetValue(summon.Id, out var cast) && cast.Left(evt.Timestamp) <= EndedSlack)
            {
                _casts.Remove(summon.Id);
                StopGlow(summon.Id);
            }
        }
    }

    private void OnDisappeared(BuffDisappeared evt)
    {
        foreach (var summon in SummonsWith(evt.BuffId))
        {
            OnDisappeared(summon, evt);
        }
    }

    private void OnDisappeared(Summon summon, BuffDisappeared evt)
    {
        if (_casts.TryGetValue(summon.Id, out var cast) && cast.Left(evt.Timestamp) > DismissedMargin)
        {
            cast.Quiet = true;
        }
        else if (cast is { HoldAtEnd: true })
        {
            // The icon going is the end: the times after it count from now.
            cast.Remaining = TimeSpan.Zero;
            cast.At = evt.Timestamp;
            cast.HoldAtEnd = false;
            if (summon.Enabled)
            {
                WarnIfDue(summon, cast, TimeSpan.Zero, evt.Timestamp);
            }
        }
    }

    /// <summary>The game can't be seen, so a recast couldn't be either: nothing more until a number is read again.</summary>
    private void OnDetectionPaused(DetectionPaused evt)
    {
        if (evt.Resumes)
        {
            return; // new detectors are already looking
        }
        foreach (var cast in _casts.Values)
        {
            cast.Quiet = true;
        }
        StopAllGlows();
    }

    private static IDisposable StartDispatcherTimer(TimeSpan interval, Action tick)
    {
        var timer = new DispatcherTimer(DispatcherPriority.Background) { Interval = interval };
        timer.Tick += (_, _) => tick();
        timer.Start();
        return new TimerStop(timer);
    }

    /// <summary>The slot came off cooldown: the glow of a summon set to wait for that.</summary>
    private void OnSkillReady(SkillReady evt)
    {
        if (Settings.Find(evt.SkillId) is { Enabled: true, Glow: true, GlowWhenReady: true } summon && !Waits(summon))
        {
            // Until the skill is used, unless a time was set.
            Glow(summon, TimeSpan.FromSeconds(summon.GlowSeconds), evt.Timestamp);
        }
    }

    /// <param name="now">When the warning or ready came; null for the Test button, whose glow shows at once and doesn't pause.</param>
    /// <summary>The summon's own glow strength, fade and speed; its length is the max duration (a test: the Alerts page's).</summary>
    private static GlowTuning TuningOf(Summon summon, TimeSpan? length, IAlertServices alerts) =>
        new((int)(length ?? TimeSpan.FromMilliseconds(alerts.GlowDefaults.Milliseconds)).TotalMilliseconds,
            summon.GlowIntensity, summon.GlowStopFadeMilliseconds, summon.GlowSpeedPercent, summon.GlowPlayOnce);

    private void Glow(Summon summon, TimeSpan? length, TimeSpan? now)
    {
        if (_context is { Alerts: { } alerts } context && summon.Slot is { } slot && context.Quickslots.Cell(slot) is { } cell)
        {
            if (now is { } at)
            {
                _glows.Flash(at, cell, summon.Color, summon.GlowStyle, summon.Id, length, TuningOf(summon, length, alerts));
            }
            else
            {
                alerts.Flash.Flash(cell, summon.Color, summon.GlowStyle, summon.Id, length, TuningOf(summon, length, alerts));
            }
            _glowing[summon.Id] = slot;
        }
    }

    private void Alert(Summon summon, int secondsLeft, TimeSpan? timestamp, int? time = null)
    {
        if (_context?.Alerts is not { } alerts)
        {
            return;
        }
        // Inside the countdown the banner shows each second itself, so a warning's banner would be shown twice.
        var counted = timestamp is not null && summon.CountdownSeconds > 0 && secondsLeft >= 1 && secondsLeft <= summon.CountdownSeconds;
        if (summon.ShowBanner && !counted && !(time is { } quiet && summon.BannerOff.Contains(quiet)))
        {
            var when = secondsLeft > 0 ? $"ending in {secondsLeft}s"
                : secondsLeft == 0 ? "has ended"
                : $"ended {-secondsLeft}s ago";
            alerts.SummonBanner.Show($"{summon.Name} {when}", IconOf(IconIdOf(summon)), summon.Id);
        }
        // A test glow has no recast to end it, so it gets the usual length.
        if (summon.Glow && (timestamp is null || !summon.GlowWhenReady))
        {
            Glow(summon, timestamp is null ? null : TimeSpan.FromSeconds(summon.GlowSeconds), timestamp);
        }
        if (summon.BorderGlow)
        {
            ScreenGlowLimits.Flash(alerts.Flash, summon.BorderGlowOptions);
        }
        // Several warnings in the same frame play one sound.
        if (summon.PlaySound && !(time is { } silent && summon.SoundOff.Contains(silent)) && (timestamp is null || timestamp != _lastSoundAt))
        {
            _lastSoundAt = timestamp;
            alerts.Sound.Play(summon.SoundPath, summon.SoundVolume);
        }
    }

    private void StopGlow(string id)
    {
        if (_glowing.Remove(id))
        {
            _glows.Cancel(id);
        }
    }

    private void StopAllGlows()
    {
        foreach (var id in _glowing.Keys.ToList())
        {
            StopGlow(id);
        }
    }

    /// <summary>The calibration or the bar changed: the cells may be elsewhere.</summary>
    private void OnScreenChanged(object? sender, EventArgs e)
    {
        StopAllGlows();
        _icons.Clear();
        Refresh();
        CountdownIconsChanged?.Invoke(this, EventArgs.Empty); // which icon a shared one is can differ by screen size
    }

    private void OnCharacterChanged(object? sender, EventArgs e)
    {
        // Renaming, or adding and deleting other characters, leaves the running timers alone.
        if (_context?.Character?.Id is { } id && id == _characterId)
        {
            return;
        }
        StopAllGlows();
        _casts.Clear();
        Load();
        Refresh();
        CountdownIconsChanged?.Invoke(this, EventArgs.Empty);
        QuickslotWatchesChanged?.Invoke(this, EventArgs.Empty);
    }

    private void OnSettingsChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (_loading)
        {
            return;
        }
        Save();
        if (e.PropertyName != nameof(SummonSettings.Summons))
        {
            return;
        }
        // Presets share summon ids, on other slots: nothing may stay glowing across a switch.
        if (!ReferenceEquals(_preset, Settings.Presets[Settings.ActivePreset]))
        {
            _preset = Settings.Presets[Settings.ActivePreset];
            StopAllGlows();
        }
        foreach (var (id, slot) in _glowing.ToList())
        {
            if (Settings.Find(id) is not { Enabled: true, Glow: true } summon || summon.Slot != slot)
            {
                StopGlow(id);
            }
        }
        foreach (var id in _casts.Keys.ToList())
        {
            if (Settings.Find(id) is not { Enabled: true })
            {
                _casts.Remove(id);
            }
        }
        Refresh();
        CountdownIconsChanged?.Invoke(this, EventArgs.Empty);
        QuickslotWatchesChanged?.Invoke(this, EventArgs.Empty);
    }

    private void Refresh()
    {
        foreach (var summon in Settings.Summons)
        {
            var icon = IconOf(IconIdOf(summon));
            summon.Icon = icon;
            summon.IsMissing = summon.Enabled && icon is null;
            summon.Status = !summon.Enabled ? "Off"
                : icon is null ? "Not calibrated yet (or the game was minimized when the app started)"
                : $"Warns at {string.Join(", ", summon.WarnTimes)} s";
        }
    }

    private TemplateImageData? IconOf(string id)
    {
        if (!_icons.TryGetValue(id, out var icon))
        {
            _icons[id] = icon = _context?.TemplateImages.Get(id);
        }
        return icon;
    }

    // With characters, the summons are the active character's; the counter and recent colours are shared.
    private void Load()
    {
        var context = _context!;
        _characterId = context.Character?.Id;
        _loading = true;
        try
        {
            var shared = context.Settings.Get<SummonSharedSettings>();
            var own = (context.Character?.Settings ?? context.Settings).Get<SummonCharacterSettings>();
            Settings.Load(() =>
            {
                Settings.NextSummonNumber = shared.NextSummonNumber;
                Settings.RecentColors = shared.RecentColors;
                Settings.SharedSummons = shared.Universal;
                Settings.Presets = own.Presets;
                Settings.ActivePreset = own.ActivePreset;
                _preset = Settings.Presets[Settings.ActivePreset];
                Settings.Replace(own.Summons ?? []);
                if (context.Alerts is { } alerts)
                {
                    foreach (var summon in Settings.Summons.Where(s => !s.HasOwnGlow))
                    {
                        summon.UseGlowDefaults(alerts.GlowDefaults); // once: the summon's own from then on
                    }
                }
            });
        }
        finally
        {
            _loading = false;
        }
    }

    private void Save()
    {
        if (_context is not { } context)
        {
            return;
        }
        if (context.Character is not { } character)
        {
            // One section holds both.
            context.Settings.Set(new Saved
            {
                NextSummonNumber = Settings.NextSummonNumber,
                RecentColors = Settings.RecentColors,
                Summons = [.. Settings.Summons],
                Presets = Settings.Presets,
                ActivePreset = Settings.ActivePreset,
            });
            return;
        }
        context.Settings.Set(new SummonSharedSettings
        {
            NextSummonNumber = Settings.NextSummonNumber,
            RecentColors = Settings.RecentColors,
            Universal = Settings.SharedSummons,
        });
        character.Settings.Set(new SummonCharacterSettings
        {
            Summons = [.. Settings.Summons],
            Presets = Settings.Presets,
            ActivePreset = Settings.ActivePreset,
        });
    }

    private sealed class Saved
    {
        public int NextSummonNumber { get; set; }

        public List<string> RecentColors { get; set; } = [];

        public List<Summon> Summons { get; set; } = [];

        public List<SummonPreset> Presets { get; set; } = [];

        public int ActivePreset { get; set; }
    }

    private sealed class TimerStop(DispatcherTimer timer) : IDisposable
    {
        public void Dispose() => timer.Stop();
    }

    /// <summary>What is known about a summon's current cast.</summary>
    private sealed class Cast
    {
        public TimeSpan Remaining { get; set; }

        public TimeSpan At { get; set; }

        /// <summary>The time left at the last warning; null before the first.</summary>
        public TimeSpan? WarnedAt { get; set; }

        /// <summary>The seconds left last shown by the countdown; null before it starts.</summary>
        public int? Counted { get; set; }

        /// <summary>No counting on: dismissed, or detection paused since the last reading.</summary>
        public bool Quiet { get; set; }

        /// <summary>The summon ends with its icon: the time left stops at 0 until the icon goes.</summary>
        public bool HoldAtEnd { get; set; }

        /// <summary>The time left at <paramref name="now"/>, counted on from the last reading; below zero after the end.</summary>
        public TimeSpan Left(TimeSpan now) => HoldAtEnd ? TimeSpan.FromTicks(Math.Max(HeldTicks, (Remaining - (now - At)).Ticks)) : Remaining - (now - At);

        /// <summary>Held just above 0, so an "at 0" warning waits for the icon to go.</summary>
        private const long HeldTicks = 1;
    }
}
