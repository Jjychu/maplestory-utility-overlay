using System.ComponentModel;
using System.Diagnostics;
using MapleOverlay.Core;
using MapleOverlay.Core.Alerts;
using MapleOverlay.Core.Calibration;
using MapleOverlay.Core.Events;
using MapleOverlay.Features.Common;

namespace MapleOverlay.Features.SkillNotifier;

/// <summary>
/// Better skill notifier: the player picks quickslot skills to watch; when one comes off cooldown (the quickslot
/// detector's <see cref="SkillReady"/>, from the icon's white ready flash) it shows a banner with the skill's icon and "Available",
/// plays the alert sound and/or glows around the skill's quickslot cell, as chosen per skill. A skill is found by
/// its slot on the quickslot bar (<see cref="IQuickslots"/>), so it works at every resolution; the App watches the
/// cells listed in <see cref="QuickslotWatches"/>. A skill boxed during calibration, from before slots, keeps using
/// that box until the bar is set up and it can be matched to a slot. When the skill is used (<see cref="SkillUsed"/>) its glow stops early. A glow lasts at most
/// its max duration; every glow also stops when detection pauses (<see cref="DetectionPaused"/>), the calibration changes, the skill is removed or
/// its glow switched off, or the module stops. While the quickslot bar is hidden (a cutscene) glows and screen glows pause
/// and come back for the time they had left (<see cref="ResumableGlows"/>). No overlay widget.
/// </summary>
public sealed partial class SkillNotifierModule : IFeatureModule, IQuickslotWatcher, IWatchedItems
{
    public const string ModuleId = "skill-notifier";

    private readonly Dictionary<string, ClientRect?> _cells = new(StringComparer.Ordinal);
    private readonly List<IDisposable> _running = [];

    /// <summary>Skills whose glow this module started and hasn't stopped (a glow may also have ended on its own).</summary>
    private readonly HashSet<string> _glowing = new(StringComparer.Ordinal);
    private IModuleContext? _context;

    /// <summary>The skill whose screen border was shown last (it may have ended on its own).</summary>
    private string? _borderSkill;

    // Burst and mini burst, in that order: whether the buff shows, and when a timed one ends.
    private readonly bool[] _burstBuff = new bool[2];
    private readonly TimeSpan?[] _burstUntil = new TimeSpan?[2];
    private TimeSpan? _lastSoundAt;
    private bool _loading;
    private bool _seeding;

    /// <summary>The preset whose skills are watched now, to notice a switch.</summary>
    private SkillPreset? _preset;

    public SkillNotifierModule()
        : this(new SkillNotifierSettings())
    {
    }

    public SkillNotifierModule(SkillNotifierSettings settings)
    {
        Settings = settings ?? throw new ArgumentNullException(nameof(settings));
        _glows = new ResumableGlows(
            () => _context?.Alerts?.Flash,
            () => TimeSpan.FromMilliseconds(_context?.Alerts?.GlowDefaults.Milliseconds ?? new AlertSettings().FlashMilliseconds));
    }

    /// <summary>The glows and screen glows of real alerts (not the Test button's), paused while the quickslot bar is hidden.</summary>
    private readonly ResumableGlows _glows;

    public event EventHandler? QuickslotWatchesChanged;

    /// <summary>
    /// One watch per slot. A slot with two skills on (a skill and its alternative look) is one watch of the main skill that
    /// lists both with their pictures, so the detector tells the look apart when the slot becomes ready; a slot with one
    /// skill on is watched exactly as before.
    /// </summary>
    public IReadOnlyList<QuickslotWatch> QuickslotWatches =>
        Settings.Skills.Where(s => s.Enabled && !(Settings.MainOf(s) is { Enabled: true }))
            .Select(WatchOf)
            .Concat(Settings.ReadyChecks.Where(IsWatched)
                .Select(s => new QuickslotWatch(s.Id, s.Slot, s.Icon?.ToImage(), NoFlash: true)))
            .ToList();

    /// <summary>The skills, the burst buttons and the burst buffs. Either look of a slot can be the one that is used.</summary>
    public IReadOnlyList<WatchedItem> WatchedItems =>
        [.. Settings.Skills.Concat(Settings.ReadyChecks)
                .Select(s => (Skill: s, On: s.IsReadyCheck ? IsWatched(s) : s.Enabled))
                .Select(s => new WatchedItem(s.Skill.Id, s.Skill.Name, s.On ? s.Skill.Slot : null, s.On, s.Skill.Icon?.ToImage(), OffSlot: s.On ? null : s.Skill.Slot)),
            .. Enumerable.Range(0, 2).Select(i => new WatchedItem(
                BurstSettings.IconId(_context?.Character, mini: i == 1), i == 0 ? "Burst Buff" : "Mini Burst Buff",
                IsOn: IsUsed(i) && BurstOf(i).UsesIcon, IsBuff: true))];

    /// <summary>
    /// The Burst or Mini burst entry's slot is watched for its alerts, and with those off also while a skill waits for a burst
    /// its button starts. A mini burst started that way needs the burst's slot too, which tells the two buttons apart.
    /// </summary>
    private bool IsWatched(WatchedSkill check) =>
        check.Slot is not null && (check.Enabled || StartsByButton(1) || (check.Id == SkillNotifierSettings.BurstReadyId && StartsByButton(0)));

    private bool StartsByButton(int burst) => IsUsed(burst) && BurstOf(burst).Source == BurstSource.Slot;

    private QuickslotWatch WatchOf(WatchedSkill skill)
    {
        if (Settings.AlternativeLookOf(skill) is not { Enabled: true } look || skill.Slot is null)
        {
            return new QuickslotWatch(skill.Id, skill.Slot, skill.Icon?.ToImage(), ReadsCooldown: skill.ResetsMidCooldown);
        }
        // Reading the cooldown number is a property of the slot: it is read if either look asks for it.
        return new QuickslotWatch(
            skill.Id, skill.Slot, skill.Icon?.ToImage(), ReadsCooldown: skill.ResetsMidCooldown || look.ResetsMidCooldown,
            Looks: [new QuickslotWatchLook(skill.Id, skill.Icon?.ToImage()), new QuickslotWatchLook(look.Id, look.Icon?.ToImage())]);
    }

    private BurstSettings BurstOf(int index) => index == 0 ? Settings.Burst : Settings.MiniBurst;

    /// <summary>Whether any skill's screen border waits for this burst.</summary>
    private bool IsUsed(int burst) =>
        Settings.Skills.Any(s => s is { Enabled: true, BorderGlow: true } && (burst == 0 ? s.BorderInBurst : s.BorderInMiniBurst));

    public string Id => ModuleId;

    public string DisplayName => "Skill Notifier";

    /// <summary>
    /// Nothing while no skill is watched. Skills found by slot need no calibration; the player may draw the bar where
    /// the computed grid doesn't line up (optional). Until the bar is set up, a skill without a slot can still be
    /// boxed, so the wizard asks for the quickslots and its cell. Read again each time.
    /// </summary>
    public CalibrationRequirements CalibrationRequirements => RequirementsFor(IsUsed);

    /// <summary>A burst's buff icon can be calibrated from its setup before any skill waits for that burst.</summary>
    public CalibrationRequirements RequestableCalibration => RequirementsFor(_ => true);

    private CalibrationRequirements RequirementsFor(Func<int, bool> burstWanted)
    {
        var skills = Settings.Skills.ToList();
        var pictures = Settings.ReadyChecks.Where(r => r.UsesCalibratedPicture).ToList();
        var boxed = _context?.Quickslots.IsSetUp == true ? [] : skills.Where(s => s.Slot is null).ToList();
        var buffs = Enumerable.Range(0, 2).Where(i => burstWanted(i) && BurstOf(i).UsesIcon).ToList();
        if (skills.Count == 0 && pictures.Count == 0 && buffs.Count == 0)
        {
            return CalibrationRequirements.None;
        }
        var regions = new List<RegionRequirement>();
        if (skills.Count > 0)
        {
            regions.Add(new RegionRequirement(KnownRegions.QuickslotGrid, "Quickslot Bar", IsOptional: true));
        }
        if (boxed.Count > 0)
        {
            regions.Add(new RegionRequirement(KnownRegions.Quickslots, "Quickslots"));
        }
        if (buffs.Count > 0)
        {
            regions.Add(new RegionRequirement(KnownRegions.BuffBar, "Buff Bar"));
            regions.Add(new RegionRequirement(KnownRegions.BuffFavorites, "Buff Favorites", IsOptional: true));
        }
        var icons = boxed.Select(s => new IconRequirement(
            s.Id, $"Quickslot Cell of \"{s.Name}\" (box the skill's icon in the quickslots while it is ready)",
            [KnownRegions.Quickslots]));
        return new CalibrationRequirements(
            regions,
            icons.Concat(buffs.Select(i => new IconRequirement(
                BurstSettings.IconId(_context?.Character, mini: i == 1), i == 0 ? "Burst Buff" : "Mini Burst Buff",
                [KnownRegions.BuffBar, KnownRegions.BuffFavorites])))
                .Concat(pictures.Select(r => new IconRequirement(
                    BurstSettings.PictureId(_context?.Character, r.Id == SkillNotifierSettings.MiniBurstReadyId),
                    r.Id == SkillNotifierSettings.MiniBurstReadyId ? "Mini Burst Banner Icon" : "Burst Banner Icon",
                    [],
                    "Box the picture to show for it in the settings and the banner",
                    Anywhere: true,
                    IsOptional: true))));
    }

    public SkillNotifierSettings Settings { get; }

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
        Load();
        _preset = Settings.Presets[Settings.ActivePreset];
        Settings.PropertyChanged += (_, _) => Save();
        Settings.PropertyChanged += OnSettingsChanged;
        SeedGlowSettings();
        if (context.Character is { } character)
        {
            character.Changed += OnCharacterChanged;
        }
        context.TemplateImages.Changed += OnCellsMoved;
        context.Quickslots.Changed += OnCellsMoved;
        AdoptSlots();
        SyncPictures();
        RefreshCells();
    }

    public void Start()
    {
        var context = _context ?? throw new InvalidOperationException("Initialize must be called before Start.");
        if (IsRunning)
        {
            return;
        }
        _running.Add(context.Events.Subscribe<SkillReady>(OnSkillReady));
        _running.Add(context.Events.Subscribe<SkillSeenReady>(OnSkillSeenReady));
        _running.Add(context.Events.Subscribe<SkillUsed>(OnSkillUsed));
        _running.Add(context.Events.Subscribe<CooldownRead>(OnCooldownRead));
        _running.Add(context.Events.Subscribe<CooldownMinutesRead>(OnCooldownMinutesRead));
        _running.Add(context.Events.Subscribe<DetectionPaused>(OnDetectionPaused));
        _running.Add(context.Events.Subscribe<BuffAppeared>(e => SetBurstBuff(e.BuffId, showing: true, e.Timestamp)));
        _running.Add(context.Events.Subscribe<BuffDisappeared>(e => SetBurstBuff(e.BuffId, showing: false, e.Timestamp)));
        _running.Add(context.Events.Subscribe<BossFightStarted>(OnBossFightStarted));
        _running.Add(context.Events.Subscribe<SkillsUpAtFightStart>(OnSkillsUpAtFightStart));
        _running.Add(context.Events.Subscribe<BossFightEnded>(OnBossFightEnded));
        _running.Add(context.Events.Subscribe<QuickslotBarHidden>(OnQuickslotBarHidden));
        _running.Add(context.Events.Subscribe<QuickslotBarShown>(OnQuickslotBarShown));
        RefreshCells();
    }

    public void Stop()
    {
        foreach (var item in Enumerable.Reverse(_running))
        {
            item.Dispose();
        }
        _running.Clear();
        _lastSoundAt = null;
        StopAllGlows(); // a stopped module would never see the use that ends a glow
        ForgetBursts();
        _burstIsReady = false;
        _burstLeft = null;
        _bossFight = false;
        _held.Clear();
        _ready.Clear();
        _readySinceFightStart.Clear();
        _barHidden = false;
        _hiddenAt = null;
        _hiddenFor = null;
        _glows.Clear();
        _replayWhenShown = false;
        _glowWhenShown = false;
    }

    /// <summary>Between <see cref="QuickslotBarHidden"/> and <see cref="QuickslotBarShown"/>: nothing alerts.</summary>
    private bool _barHidden;

    /// <summary>When the quickslot bar went, while it is gone.</summary>
    private TimeSpan? _hiddenAt;

    /// <summary>How long the quickslot bar was gone the last time it went; null if it hasn't gone.</summary>
    private TimeSpan? _hiddenFor;

    /// <summary>A fight started while the bar was gone: what waited for it alerts once the bar is back.</summary>
    private bool _replayWhenShown;

    /// <summary>
    /// The quickslot bar went (login, character select, the cash shop, a cutscene): every glow and screen glow this module
    /// started pauses (<see cref="ResumableGlows"/>), as no use can be seen and a glow over a screen without the bar means
    /// nothing; banners and sounds already going finish. The detectors publish nothing until the bar is back. Skills held
    /// for a boss fight stay held: the detectors don't report a skill that was ready again on return, and see its use after.
    /// </summary>
    private void OnQuickslotBarHidden(QuickslotBarHidden evt)
    {
        _barHidden = true;
        _hiddenAt ??= evt.Timestamp;
        var paused = _glows.Pause(evt.Timestamp);
        Trace.TraceInformation($"Skill notifier: quickslot bar gone at {evt.Timestamp.TotalSeconds:0.00} s, {paused} glow(s) paused");
    }

    /// <summary>
    /// The bar is back: the paused glows show again for the time they had left, unless the bar was gone longer than
    /// <see cref="ResumableGlows.ResumeLimit"/>. Nothing else alerts for the return; a skill that came ready meanwhile
    /// gets its cell glow only (<see cref="SkillReady.Missed"/>, see <see cref="ReadyMeanwhile"/>).
    /// </summary>
    private void OnQuickslotBarShown(QuickslotBarShown evt)
    {
        _barHidden = false;
        _hiddenFor = _hiddenAt is { } at ? evt.Timestamp - at : null;
        _hiddenAt = null;
        if (_hiddenFor > ResumableGlows.ResumeLimit)
        {
            StopAllGlows(); // forgets the paused glows
            _earlyGlow.Clear();
            _earlyBorder.Clear();
            _glows.Clear();
            Trace.TraceInformation($"Skill notifier: quickslot bar back at {evt.Timestamp.TotalSeconds:0.00} s after {_hiddenFor?.TotalSeconds:0.0} s, paused glows dropped");
        }
        else
        {
            var resumed = _glows.Resume(evt.Timestamp);
            Trace.TraceInformation($"Skill notifier: quickslot bar back at {evt.Timestamp.TotalSeconds:0.00} s after {_hiddenFor?.TotalSeconds:0.0} s, {resumed} glow(s) resumed");
        }
        if (_replayWhenShown && _bossFight)
        {
            _replayWhenShown = false;
            DropHeldBursts();
            if (_glowWhenShown)
            {
                GlowReady(evt.Timestamp);
            }
        }
        _glowWhenShown = false;
    }

    /// <summary>
    /// Seen ready when the bar came back, having come ready while it was gone: only its cell glow, at its full length,
    /// if the glow is on and not "Skips only" (a return isn't a skip; the burst and mini burst glow as usual). No banner,
    /// sound or screen glow. Not after the bar was gone longer than <see cref="ResumableGlows.ResumeLimit"/>, the same
    /// cut-off as the paused glows (the login screen, character select, a long cash shop visit).
    /// </summary>
    private void ReadyMeanwhile(WatchedSkill skill, SkillReady evt)
    {
        if (_hiddenFor > ResumableGlows.ResumeLimit)
        {
            return;
        }
        Alert(skill, evt.Timestamp, skipped: false, only: "Glow");
    }

    /// <summary>True between <see cref="BossFightStarted"/> and <see cref="BossFightEnded"/>.</summary>
    private bool _bossFight;

    /// <summary>
    /// Skills that came ready outside a boss fight while set to alert only during one, and haven't been used since
    /// (key: id). They alert once when the next fight starts: everything, or only the screen glow when that alone
    /// waited (the rest went off when the skill came ready).
    /// </summary>
    private readonly Dictionary<string, Held> _held = new(StringComparer.Ordinal);

    private readonly record struct Held(bool Skipped, bool ScreenGlowOnly);

    /// <summary>A watched skill's screen glow waits for a boss fight (its other alerts don't).</summary>
    private bool ScreenGlowWaits(WatchedSkill skill) => !_bossFight && !skill.IsReadyCheck && Settings.ScreenGlowWaitsForBossFights;

    /// <summary>The skill's alerts wait for a boss fight: its switch is on and no fight is on.</summary>
    private bool WaitsForBossFight(WatchedSkill skill) =>
        !_bossFight && (skill.IsReadyCheck ? Settings.BurstOnlyInBossFights : Settings.SkillsOnlyInBossFights);

    private void OnBossFightStarted(BossFightStarted evt)
    {
        var first = !_bossFight; // once per fight, however often the start is reported
        _bossFight = true;
        if (first)
        {
            _readySinceFightStart.Clear();
        }
        if (_barHidden)
        {
            _replayWhenShown = true; // nothing alerts while the bar is gone
            _glowWhenShown |= first;
            return;
        }
        DropHeldBursts();
        if (first)
        {
            GlowReady(evt.Timestamp);
        }
    }

    /// <summary>
    /// The fight is over: what is set to show only in boss fights stops at once rather than running out. With "Skills"
    /// on, the watched skills' cell glows (early-warning glows too) and screen glow; with "Screen glow" on, their screen
    /// glow; with "Burst/Mini" on, the burst's and mini burst's. A glow paused while the bar is gone goes too. Banners and
    /// sounds, short anyway, finish; everything else runs as usual.
    /// </summary>
    private void OnBossFightEnded(BossFightEnded evt)
    {
        _bossFight = false;
        _replayWhenShown = false;
        _glowWhenShown = false;
        var stopped = 0;
        foreach (var id in _glowing.Union(_earlyGlow).ToList())
        {
            if (Settings.Find(id) is { } skill && (skill.IsReadyCheck ? Settings.BurstOnlyInBossFights : Settings.SkillsOnlyInBossFights))
            {
                if (!_glowing.Contains(id))
                {
                    _glows.Cancel(id); // an early-warning glow alone
                }
                StopGlow(id);
                stopped++;
            }
        }
        if (_borderSkill is { } border && Settings.Find(border) is { } shown
            && (shown.IsReadyCheck ? Settings.BurstOnlyInBossFights : Settings.ScreenGlowWaitsForBossFights))
        {
            StopBorder();
            stopped++;
        }
        if (stopped > 0)
        {
            Trace.TraceInformation($"Skill notifier: boss fight ended at {evt.Timestamp.TotalSeconds:0.00} s, {stopped} boss-only glow(s) stopped");
        }
    }

    /// <summary>
    /// A fight is on: the burst and mini burst held for it show at the start as any ready one does (<see cref="GlowReady"/>),
    /// so what they held is let go. A watched skill's waits for the look at the bar (<see cref="OnSkillsUpAtFightStart"/>).
    /// </summary>
    private void DropHeldBursts()
    {
        foreach (var id in _held.Keys.Where(id => Settings.Find(id) is not { IsReadyCheck: false }).ToList())
        {
            _held.Remove(id);
        }
    }

    /// <summary>
    /// Watched skills, Burst and Mini burst seen ready (<see cref="SkillReady"/>, also <see cref="SkillReady.Missed"/>, or
    /// found up when watching started, <see cref="SkillSeenReady"/>) and not used since. Kept while the bar is gone (the detectors don't report a skill that was ready again on return,
    /// and see its use after); forgotten when detection pauses, the character or preset changes, or the module stops.
    /// </summary>
    private readonly HashSet<string> _ready = new(StringComparer.Ordinal);

    /// <summary>A fight started while the bar was gone: the ready skills glow once it is back.</summary>
    private bool _glowWhenShown;

    /// <summary>
    /// A boss fight started: Burst and Mini burst, if ready and not used since, show what is up as the fight begins
    /// (<see cref="ShowAtFightStart"/>), however they were found ready, every time, as they do when they come ready; the
    /// mini burst not while the burst is ready or about to be. Watched skills go by the look at the bar instead
    /// (<see cref="OnSkillsUpAtFightStart"/>).
    /// </summary>
    private void GlowReady(TimeSpan now)
    {
        foreach (var id in _ready.ToList())
        {
            if (Settings.Find(id) is not { Enabled: true, IsReadyCheck: true } skill)
            {
                continue;
            }
            if (skill.Id == SkillNotifierSettings.MiniBurstReadyId && (_burstIsReady || BurstComesWithin(now)))
            {
                continue;
            }
            ShowAtFightStart(skill, now, skipped: true);
        }
    }

    /// <summary>
    /// A skill up at a fight start: its cell glow and its screen glow, whatever the "Only in boss fights" boxes say, and
    /// never a banner or sound (it had those when it came ready, or they would only repeat what the glows show). The cell
    /// glow if on and not limited to skips (a fight start isn't a skip; the burst and mini burst glow every time); a glow
    /// already showing is left running rather than restarted. The screen glow on its own terms (skips only, in its burst).
    /// </summary>
    private void ShowAtFightStart(WatchedSkill skill, TimeSpan now, bool skipped)
    {
        if (_context?.Alerts is null)
        {
            return;
        }
        if (skill.Glow && (skill.IsReadyCheck || !skill.GlowOnSkipOnly) && CellOf(skill) is { } cell)
        {
            _glows.Flash(now, cell, skill.Color, skill.GlowStyle, skill.Id, null, TuningOf(skill), ResumableGlows.Join.Keep);
            _glowing.Add(skill.Id);
        }
        if (skill.BorderGlow)
        {
            Alert(skill, now, skipped, "Border");
        }
    }

    /// <summary>Watched skills that came ready (their flash) since the fight started: they alerted then, as usual.</summary>
    private readonly HashSet<string> _readySinceFightStart = new(StringComparer.Ordinal);

    /// <summary>
    /// The quickslot detector looked at every watched cell as the fight started. A skill found up gets its cell glow and
    /// screen glow (<see cref="ShowAtFightStart"/>), with no banner or sound, whatever the boss-only boxes say. What was seen of
    /// it before (a flash missed, a screen fade taken for a use) doesn't matter. Not again for a skill whose flash came
    /// since the fight started (it alerted then). A skill found not up waits for its flash, and nothing it held does.
    /// </summary>
    private void OnSkillsUpAtFightStart(SkillsUpAtFightStart evt)
    {
        if (!_bossFight)
        {
            return; // the fight ended meanwhile
        }
        foreach (var id in evt.NotUp)
        {
            if (Settings.Find(id) is { IsReadyCheck: false })
            {
                _held.Remove(id);
                _ready.Remove(id);
            }
        }
        var glowed = new List<string>();
        foreach (var id in evt.Up)
        {
            if (Settings.Find(id) is not { Enabled: true, IsReadyCheck: false } skill)
            {
                continue;
            }
            _ready.Add(id);
            var skipped = _held.Remove(id, out var wait) && wait.Skipped;
            if (_readySinceFightStart.Contains(id))
            {
                continue;
            }
            glowed.Add(id);
            ShowAtFightStart(skill, evt.Timestamp, skipped);
        }
        Trace.TraceInformation($"Skill notifier: fight start look at {evt.Timestamp.TotalSeconds:0.00} s, up: {string.Join(", ", evt.Up)}; alerted: {string.Join(", ", glowed)}; not up: {string.Join(", ", evt.NotUp)}");
    }

    private void SetBurstBuff(string buffId, bool showing, TimeSpan now)
    {
        for (var i = 0; i < 2; i++)
        {
            if (!BurstOf(i).UsesIcon || buffId != BurstSettings.IconId(_context?.Character, mini: i == 1))
            {
                continue;
            }
            _burstBuff[i] = showing;
            if (BurstOf(i).Source == BurstSource.Slot)
            {
                FollowIcon(i, showing, now);
            }
            // Seen again while the timer runs (a flicker, or detectors rebuilt): still the same burst.
            else if (showing && !(now < _burstUntil[i]))
            {
                _burstUntil[i] = now + TimeSpan.FromSeconds(BurstOf(i).Seconds);
            }
        }
    }

    /// <summary>
    /// A burst started by its button and ended by its icon: the icon has been seen since the use, so the icon alone counts
    /// from then on, and not the set time.
    /// </summary>
    private readonly bool[] _iconSeen = new bool[2];

    /// <summary>That icon has gone (not just been forgotten with the detectors) and not come back.</summary>
    private readonly bool[] _iconGone = new bool[2];

    private void FollowIcon(int burst, bool showing, TimeSpan now)
    {
        if (showing)
        {
            // Within the set time an icon coming, or back after a flicker, is this burst's. Later, one that comes back after
            // going is not: only the button starts a burst.
            _iconSeen[burst] = now < _burstUntil[burst] || (_iconSeen[burst] && !_iconGone[burst]);
        }
        _iconGone[burst] = !showing;
    }

    private void ForgetBursts()
    {
        Array.Clear(_iconSeen);
        Array.Clear(_iconGone);
        Array.Clear(_burstBuff);
        Array.Clear(_burstUntil);
        ForgetUses();
    }

    private void ForgetUses()
    {
        Array.Clear(_usedAt);
        Array.Clear(_numberOk);
        Array.Clear(_acceptedAt);
        ForgetNumbers();
    }

    /// <summary>The last number on the burst's slot since it last went dark, while no use of it is being settled.</summary>
    private (TimeSpan Remaining, TimeSpan At)? _lastNumber;

    /// <summary>A number that went up to the burst's own cooldown; the next one tells whether it was misread.</summary>
    private (TimeSpan Remaining, TimeSpan At)? _wentUp;

    /// <summary>Since when the slot shows whole minutes after such a number.</summary>
    private TimeSpan? _minutesSince;

    private void ForgetNumbers()
    {
        _lastNumber = null;
        _wentUp = null;
        _minutesSince = null;
    }

    /// <summary>
    /// A burst pressed a moment too early uses the mini burst, and pressed again the burst. Both slots are dark by then, so
    /// no use is seen: the number on the burst's slot goes up to its own cooldown, and counts down from there.
    /// </summary>
    private void SeePressedAgain(CooldownRead evt)
    {
        _minutesSince = null;
        if (_usedAt[0] is not null)
        {
            _wentUp = null; // a use is being settled: this number is part of it
        }
        else if (_wentUp is { } up)
        {
            _wentUp = null;
            if (evt.Remaining < up.Remaining && up.Remaining - evt.Remaining <= BurstCooldowns.RestartSeenWithin
                && evt.Timestamp - up.At <= BurstCooldowns.RestartSeenWithin)
            {
                AcceptPressedAgain(up.At);
            }
        }
        else if (evt.Remaining >= BurstCooldowns.Burst.From && _lastNumber is { } last && evt.Remaining > last.Remaining
            && evt.Timestamp - last.At <= BurstCooldowns.RestartSeenWithin)
        {
            _wentUp = (evt.Remaining, evt.Timestamp);
        }
        _lastNumber = (evt.Remaining, evt.Timestamp);
    }

    /// <summary>The same where the game shows whole minutes: seconds that turn into minutes that stay.</summary>
    private void SeePressedAgain(CooldownMinutesRead evt)
    {
        if (_usedAt[0] is not null || _lastNumber is not { } last || last.Remaining >= TimeSpan.FromMinutes(1))
        {
            return;
        }
        if (_minutesSince is not { } since)
        {
            _minutesSince = evt.Timestamp - last.At <= BurstCooldowns.RestartSeenWithin ? evt.Timestamp : null;
        }
        else if (evt.Timestamp - since > BurstCooldowns.RestartSeenWithin)
        {
            ForgetNumbers();
        }
        else if (BurstCooldowns.OnlyBurst(evt.Minutes, evt.Timestamp - since))
        {
            ForgetNumbers();
            AcceptPressedAgain(since);
        }
    }

    private void AcceptPressedAgain(TimeSpan at)
    {
        Accept(0, at);
        if (BurstOf(1).Source == BurstSource.Slot)
        {
            // The burst takes over from the mini burst pressed by mistake.
            _usedAt[1] = null;
            _burstUntil[1] = null;
            _iconSeen[1] = false;
        }
    }

    /// <summary>
    /// When each burst button's slot last went dark, until it is known whether the button was used. Using one button
    /// darkens the other's slot too: the burst's slot goes on a short cooldown when the mini burst is used, and the
    /// mini burst's goes on its full one when the burst is used. So the burst is judged by its cooldown number (near the
    /// longest seen on that slot is its own use), and the mini burst by the burst: if both went dark together and the
    /// burst was used, the mini burst was not.
    /// </summary>
    private readonly TimeSpan?[] _usedAt = new TimeSpan?[2];

    /// <summary>
    /// Whether the cooldown number read after the slot went dark was the button's own, once read. On the burst's slot a
    /// number that isn't can still be followed by its own (<see cref="BurstCooldowns.MiniShownFirst"/>).
    /// </summary>
    private readonly bool?[] _numberOk = new bool?[2];

    /// <summary>When each button's last use was accepted.</summary>
    private readonly TimeSpan?[] _acceptedAt = new TimeSpan?[2];

    /// <summary>With no number read this soon after the slot went dark, it counts as used.</summary>
    private static readonly TimeSpan UseVerdictWait = BurstCooldowns.NumberWait;

    /// <summary>The mini burst waits this long for the burst's slot to go dark too before it counts as used.</summary>
    private static readonly TimeSpan PairGrace = TimeSpan.FromMilliseconds(500);

    /// <summary>Two slots that go dark within this of each other went dark from one use.</summary>
    private static readonly TimeSpan PairWithin = BurstCooldowns.PairWithin;

    /// <summary>
    /// The cooldown numbers that are a button's own use. A number outside is the other button's cooldown on this slot.
    /// Nothing is learned, so the very first use is judged too.
    /// </summary>
    private static readonly (TimeSpan From, TimeSpan To)[] OwnCooldowns =
    [BurstCooldowns.Burst, BurstCooldowns.MiniBurst];

    private bool IsOn(int burst, TimeSpan now)
    {
        SettleUses(now);
        if (BurstOf(burst).Lasts == BurstLength.Timer)
        {
            return now < _burstUntil[burst];
        }
        return BurstOf(burst).Source == BurstSource.BuffIcon || _iconSeen[burst] ? _burstBuff[burst] : now < _burstUntil[burst];
    }

    /// <summary>Settles what can be settled; the burst first, as the mini burst's verdict depends on it.</summary>
    private void SettleUses(TimeSpan now)
    {
        if (_usedAt[0] is { } burst)
        {
            if (_numberOk[0] == true || (_numberOk[0] is null && now - burst > UseVerdictWait))
            {
                Accept(0, burst);
            }
            else if (_numberOk[0] == false && now - burst >= BurstCooldowns.MiniShownFirst)
            {
                _usedAt[0] = null;
            }
        }
        if (_usedAt[1] is not { } mini)
        {
            return;
        }
        if (_numberOk[1] == false)
        {
            _usedAt[1] = null;
        }
        else if (now - mini >= PairGrace || now - mini > UseVerdictWait)
        {
            // The burst's own verdict, when its slot went dark with this one, comes first.
            if (_usedAt[0] is { } waiting && Math.Abs((waiting - mini).TotalMilliseconds) <= PairWithin.TotalMilliseconds
                && now - mini <= UseVerdictWait)
            {
                return;
            }
            _usedAt[1] = null;
            if (!(_acceptedAt[0] is { } done && Math.Abs((done - mini).TotalMilliseconds) <= PairWithin.TotalMilliseconds))
            {
                Accept(1, mini);
            }
        }
    }

    private void Accept(int burst, TimeSpan at)
    {
        _usedAt[burst] = null;
        _acceptedAt[burst] = at;
        if (BurstOf(burst).Source != BurstSource.Slot)
        {
            return; // its icon starts it; the use only tells that the mini burst wasn't used
        }
        _burstUntil[burst] = at + TimeSpan.FromSeconds(BurstOf(burst).Seconds);
        _iconSeen[burst] = _burstBuff[burst]; // the use is settled a moment late, so the icon may be up already
    }

    /// <summary>True when the skill's screen border isn't limited to a burst, or one it is limited to is on.</summary>
    private bool InItsBurst(WatchedSkill skill, TimeSpan now) =>
        !(skill.BorderInBurst || skill.BorderInMiniBurst)
        || (skill.BorderInBurst && IsOn(0, now)) || (skill.BorderInMiniBurst && IsOn(1, now));

    public object? CreateWidget() => null;

    public object? CreateSettingsView() => new SkillNotifierSettingsView(
        Settings, Test, _context?.Quickslots ?? NoQuickslots.Instance, _context?.Character, _context?.Alerts, _context?.Actions,
        _context?.TemplateImages, TestPart);

    /// <summary>Fires the skill's chosen alerts as if it had just come off cooldown (the settings page's Test button).</summary>
    public void Test(WatchedSkill skill)
    {
        ArgumentNullException.ThrowIfNull(skill);
        Alert(skill, timestamp: null);
    }

    /// <summary>
    /// The Test button on one tab: only that tab's alert (on Alerts, the ready banner and sound; each sound line has its
    /// own play button), and on the glow tabs of Burst and Mini burst only the part open (<paramref name="part"/> is
    /// "Warn" or "Ready").
    /// </summary>
    public void TestPart(WatchedSkill skill, string tab, string part)
    {
        ArgumentNullException.ThrowIfNull(skill);
        if (_context?.Alerts is not { } alerts)
        {
            return;
        }
        if (skill.IsReadyCheck && part == "Warn" && tab == "Glow")
        {
            TestEarlyGlow(skill, alerts);
        }
        else if (skill.IsReadyCheck && tab == "Glow" && skill.GlowWithEarly == ReadyWithEarly.Overlap)
        {
            // Overlap: the test shows the early glow with the ready one over it, as it will happen.
            TestEarlyGlow(skill, alerts);
            Alert(skill, timestamp: null, only: tab, overlap: true);
        }
        else
        {
            Alert(skill, timestamp: null, only: tab);
        }
    }

    private void TestEarlyGlow(WatchedSkill skill, IAlertServices alerts)
    {
        var early = skill.EarlyLook ?? skill;
        if (CellOf(skill) is { } cell)
        {
            alerts.Flash.Flash(cell, early.Color, early.GlowStyle, skill.Id, null,
                new GlowTuning(early.GlowMilliseconds, early.GlowIntensity, early.GlowStopFadeMilliseconds, early.GlowSpeedPercent, early.GlowPlayOnce));
        }
    }

    /// <summary>The banner text, like the game's own notifier; the skill is shown by its icon next to it.</summary>
    public const string BannerText = "Available";

    /// <summary>
    /// A skill found already up when watching started (no flash was seen): nothing alerts, but it counts as ready, so it
    /// glows when a boss fight starts. The burst found up also keeps the mini burst quiet, as when it comes ready.
    /// </summary>
    private void OnSkillSeenReady(SkillSeenReady evt)
    {
        if (Settings.Find(evt.SkillId) is not { Enabled: true } skill)
        {
            return;
        }
        if (skill.Id == SkillNotifierSettings.BurstReadyId)
        {
            _burstIsReady = true;
            _burstLeft = null;
        }
        _ready.Add(skill.Id);
    }

    private void OnSkillReady(SkillReady evt)
    {
        if (Settings.Find(evt.SkillId) is not { Enabled: true } skill)
        {
            return;
        }
        if (Settings.SiblingOf(skill) is { } other)
        {
            // The slot is ready again as the other look: whatever the one before showed for it is over.
            _held.Remove(other.Id);
            StopGlow(other.Id);
            if (_borderSkill == other.Id)
            {
                StopBorder();
            }
        }
        if (skill.Id == SkillNotifierSettings.BurstReadyId)
        {
            _burstIsReady = true;
            _burstLeft = null;
        }
        else if (skill.Id == SkillNotifierSettings.MiniBurstReadyId)
        {
            // The mini burst has the burst's skills, only fewer: when the burst is up so is the mini, and only the burst alerts.
            // Likewise when the burst is about to be: its cooldown number, read when the mini comes ready, is within the gap.
            if (_burstIsReady || BurstComesWithin(evt.Timestamp))
            {
                return;
            }
        }
        _ready.Add(skill.Id);
        if (_bossFight && !evt.Missed)
        {
            _readySinceFightStart.Add(skill.Id);
        }
        if (WaitsForBossFight(skill))
        {
            _held[skill.Id] = new Held(evt.Skipped, ScreenGlowOnly: false);
            return;
        }
        if (ScreenGlowWaits(skill) && skill.BorderGlow)
        {
            _held[skill.Id] = new Held(evt.Skipped, ScreenGlowOnly: true);
        }
        if (evt.Missed)
        {
            ReadyMeanwhile(skill, evt);
            return;
        }
        Alert(skill, evt.Timestamp, evt.Skipped);
    }

    private bool _burstIsReady;

    /// <summary>The burst button's last cooldown number and when it was read.</summary>
    private (TimeSpan Remaining, TimeSpan At)? _burstLeft;

    /// <summary>A number older than this isn't trusted: the burst may have been used or the bar covered since.</summary>
    private static readonly TimeSpan BurstReadingLife = TimeSpan.FromSeconds(3);

    private void OnCooldownRead(CooldownRead evt)
    {
        // With the burst's alerts off its slot may be watched only to tell its use: it keeps no mini burst quiet then.
        if (evt.SkillId == SkillNotifierSettings.BurstReadyId && Settings.BurstReady.Enabled)
        {
            _burstLeft = (evt.Remaining, evt.Timestamp);
        }
        for (var i = 0; i < 2; i++)
        {
            if (evt.SkillId != (i == 0 ? SkillNotifierSettings.BurstReadyId : SkillNotifierSettings.MiniBurstReadyId))
            {
                continue;
            }
            // The first number after the slot went dark tells whose cooldown it is; on the burst's, one that is its own always does.
            if (_usedAt[i] is { } at && (_numberOk[i] is null || (i == 0 && _numberOk[i] == false)) && evt.Timestamp >= at && evt.Timestamp - at <= UseVerdictWait)
            {
                _numberOk[i] = evt.Remaining >= OwnCooldowns[i].From && evt.Remaining <= OwnCooldowns[i].To;
            }
        }
        SettleUses(evt.Timestamp);
        if (evt.SkillId == SkillNotifierSettings.BurstReadyId)
        {
            SeePressedAgain(evt);
        }
        WarnBeforeReady(evt);
    }

    /// <summary>The game shows no seconds yet: minutes that stay on the burst's slot are the burst's own cooldown.</summary>
    private void OnCooldownMinutesRead(CooldownMinutesRead evt)
    {
        if (evt.SkillId == SkillNotifierSettings.BurstReadyId && _usedAt[0] is { } at && _numberOk[0] is null
            && evt.Timestamp >= at && BurstCooldowns.OnlyBurst(evt.Minutes, evt.Timestamp - at))
        {
            _numberOk[0] = true;
        }
        SettleUses(evt.Timestamp);
        if (evt.SkillId == SkillNotifierSettings.BurstReadyId)
        {
            SeePressedAgain(evt);
        }
    }

    /// <summary>Which early warnings of a burst or mini burst have been given in its cooldown (key: id and alert).</summary>
    private readonly HashSet<string> _warned = [];

    /// <summary>The burst and mini burst whose early-warning glow was started and goes on into the ready alert.</summary>
    private readonly HashSet<string> _earlyGlow = [];

    /// <summary>The screen glow layers that have started early (key: id and layer), so the ready alert doesn't start them again.</summary>
    private readonly HashSet<string> _earlyBorder = [];

    private sealed record BorderLayer(int Index, AlertColor Color, double Intensity, TimeSpan Length, ScreenGlowLook Look, double Lead);

    /// <summary>The screen glow's one or two layers, an effect ahead of a frame so that the frame is drawn over it.</summary>
    private static List<BorderLayer> BorderLayers(WatchedSkill skill, ScreenGlowLook look, TimeSpan length)
    {
        List<BorderLayer> layers =
        [
            new(0, AlertColor.ParseOr(skill.BorderColor, AlertColor.DefaultGlow), skill.BorderIntensity, length, look with { Second = null }, skill.BorderLeadSeconds),
        ];
        var extras = ScreenGlowLimits.ExtraLayers(skill.BorderPattern, skill.BorderSecond);
        for (var next = look.Second; next is not null && layers.Count <= extras.Count; next = next.Look.Second)
        {
            layers.Add(new(layers.Count, next.Color, next.Intensity, next.Length, next.Look with { Second = null }, extras[layers.Count - 1].LeadSeconds));
        }
        return [.. layers.OrderBy(l => ScreenGlowLimits.DrawOrder(l.Look.Pattern))];
    }

    private ScreenGlowLook BorderLook(WatchedSkill skill, bool hold, bool keep, bool layer) => ScreenGlowLimits.Combine(
        new ScreenGlowLook(skill.BorderPattern, skill.BorderMotion, hold, !skill.BorderFade, skill.BorderFadeMilliseconds, keep, ScreenGlowMotions.HasRampTime(skill.BorderMotion, skill.BorderCycles, skill.BorderAfter) ? skill.BorderRampMilliseconds : null, layer, skill.BorderMotionSpeed / 100.0, ScreenGlowLimits.BarPercentFor(skill.BorderPattern, skill.BorderBarPercent), ScreenGlowLimits.CanRepeat(skill.BorderPattern) && skill.BorderRepeat, FadeInMilliseconds: skill.BorderFadeInMilliseconds, PatternSpeed: skill.BorderPatternSpeed / 100.0, Corners: skill.BorderCorners, SizePercent: ScreenGlowLimits.SizePercentFor(skill.BorderPattern, skill.BorderSizePercent), Sides: skill.BorderSides, Area: skill.BorderArea, Choppy: ScreenGlowLimits.CanBeChoppy(skill.BorderPattern) && skill.BorderChoppy, Cycles: ScreenGlowMotions.CyclesFor(skill.BorderMotion, skill.BorderCycles), After: skill.BorderAfter),
        skill.BorderMilliseconds, TimeSpan.FromMilliseconds(skill.BorderMilliseconds), skill.BorderSecond);

    /// <summary>Runs an action on the UI thread after a wait; disposing what it returns drops it. Replaced in tests.</summary>
    public Func<TimeSpan, Action, IDisposable> Later { get; set; } = static (wait, action) =>
    {
        var timer = new System.Windows.Threading.DispatcherTimer { Interval = wait };
        timer.Tick += (_, _) =>
        {
            timer.Stop();
            action();
        };
        timer.Start();
        return new Waiting(timer);
    };

    private sealed class Waiting(System.Windows.Threading.DispatcherTimer timer) : IDisposable
    {
        public void Dispose() => timer.Stop();
    }

    /// <summary>Screen glow layers still to come: the Test button's, and those whose early start is a part of a second away.</summary>
    private readonly List<IDisposable> _testLayers = [];

    private void DropTestLayers()
    {
        _testLayers.ForEach(waiting => waiting.Dispose());
        _testLayers.Clear();
    }

    // The Test button: with a layer that starts early, the layers come in the order and with the gap they will have, the
    // one that starts first at once. There is no use to wait for, so each ends by itself.
    private void TestBorder(WatchedSkill skill, IAlertServices alerts, AlertColor color, TimeSpan length, ScreenGlowLook look)
    {
        DropTestLayers();
        var layers = BorderLayers(skill, look, length);
        var longest = skill.IsReadyCheck ? layers.Max(l => l.Lead) : 0;
        if (longest == 0)
        {
            alerts.Flash.FlashBorder(color, skill.BorderIntensity, length, look);
            return;
        }
        var first = true;
        foreach (var layer in layers.OrderByDescending(l => l.Lead))
        {
            var shown = layer.Look with { Layer = !first };
            void Show() => alerts.Flash.FlashBorder(layer.Color, layer.Intensity, TimeSpan.FromSeconds(layer.Lead) + layer.Length, shown);
            first = false;
            if (layer.Lead == longest)
            {
                Show();
            }
            else
            {
                _testLayers.Add(Later(TimeSpan.FromSeconds(longest - layer.Lead), Show));
            }
        }
    }

    /// <summary>Starts each screen glow layer whose start-early time has come; it lasts the time left plus its own length.</summary>
    private void WarnBorder(WatchedSkill skill, int left, TimeSpan now)
    {
        var look = BorderLook(skill, hold: true, keep: false, layer: false);
        foreach (var layer in BorderLayers(skill, look, TimeSpan.FromMilliseconds(skill.BorderMilliseconds)))
        {
            var key = skill.Id + "|border" + layer.Index;
            // The number counts whole seconds: an early start between two of them waits from the one before.
            var from = (int)Math.Ceiling(layer.Lead);
            var wait = TimeSpan.FromSeconds(Math.Round(from - layer.Lead, 1));
            if (left > from)
            {
                _warned.Remove(key); // a new cooldown started
                continue;
            }
            if (!skill.BorderGlow || layer.Lead <= 0 || left < 1 || !_warned.Add(key))
            {
                continue;
            }
            var over = _borderSkill == skill.Id && _earlyBorder.Any(k => k.StartsWith(skill.Id + "|", StringComparison.Ordinal));
            void Show() => _glows.FlashBorder(now + wait, layer.Color, layer.Intensity, TimeSpan.FromSeconds(left) - wait + layer.Length, layer.Look with { Layer = over });
            if (wait > TimeSpan.Zero && left == from)
            {
                _testLayers.Add(Later(wait, Show)); // dropped with the glow, by a use, a pause and the rest
            }
            else
            {
                wait = TimeSpan.Zero;
                Show();
            }
            _borderSkill = skill.Id; // stopped by a use, a pause and the rest
            _earlyBorder.Add(key);
        }
    }

    /// <summary>
    /// The burst or mini burst's cooldown number reached an alert's early-warning time: that alert goes off once, ahead
    /// of the ready alert. Each alert has its own time (0: none), so the sound can come before the glow.
    /// </summary>
    private void WarnBeforeReady(CooldownRead evt)
    {
        if (!SkillNotifierSettings.IsReadyCheckId(evt.SkillId) || Settings.Find(evt.SkillId) is not { Enabled: true } skill
            || _context?.Alerts is not { } alerts || WaitsForBossFight(skill))
        {
            return;
        }
        if (evt.SkillId == SkillNotifierSettings.MiniBurstReadyId && Settings.MiniBurstGapSeconds > 0 && BurstCloseTo(evt, Settings.MiniBurstGapSeconds))
        {
            return; // the burst warns for both
        }
        var left = (int)Math.Ceiling(evt.Remaining.TotalSeconds);
        WarnBanner(skill, left, alerts);
        WarnSound(skill, left, alerts);
        CountDown(skill, left, alerts);
        WarnBorder(skill, left, evt.Timestamp);
        var leads = new (string Kind, bool On, int Lead)[]
        {
            ("glow", skill.Glow, skill.GlowLeadSeconds),
        };
        foreach (var (kind, on, lead) in leads)
        {
            var key = skill.Id + "|" + kind;
            if (left > lead)
            {
                _warned.Remove(key); // a new cooldown started
                continue;
            }
            if (!on || lead <= 0 || left < 1 || !_warned.Add(key))
            {
                continue;
            }
            switch (kind)
            {
                case "glow" when CellOf(skill) is { } cell:
                    // The warning has its own look. With "keep going", its glow is one glow with the ready one: it lasts
                    // the time left plus the ready glow's length, and the ready alert leaves it running (see Alert).
                    var early = skill.EarlyLook ?? skill;
                    var tuning = new GlowTuning(early.GlowMilliseconds, early.GlowIntensity, early.GlowStopFadeMilliseconds, early.GlowSpeedPercent, early.GlowPlayOnce);
                    var glowLength = TimeSpan.FromMilliseconds(early.GlowMilliseconds);
                    if (skill.GlowWithEarly != ReadyWithEarly.Replace)
                    {
                        glowLength = TimeSpan.FromSeconds(left)
                            + TimeSpan.FromMilliseconds(skill.HasOwnGlow ? skill.GlowMilliseconds : alerts.GlowDefaults.Milliseconds);
                    }
                    _glows.Flash(evt.Timestamp, cell, early.Color, early.GlowStyle, skill.Id, glowLength, tuning);
                    _glowing.Add(skill.Id);
                    if (skill.GlowWithEarly != ReadyWithEarly.Replace)
                    {
                        _earlyGlow.Add(skill.Id);
                    }
                    break;
            }
        }
    }

    /// <summary>The banner warns once at each of its times; the countdown shows it each second itself, so it covers those.</summary>
    private void WarnBanner(WatchedSkill skill, int left, IAlertServices alerts)
    {
        foreach (var lead in skill.BannerLeads)
        {
            var key = skill.Id + "|banner" + lead;
            if (left > lead)
            {
                _warned.Remove(key); // a new cooldown started
            }
            else if (skill.ShowBanner && left >= 1 && _warned.Add(key) && !(skill.CountdownSeconds >= lead && skill.CountdownSeconds > 0))
            {
                alerts.BurstBanner.Show($"{skill.Name} ready in {left}s", skill.ShownIcon?.ToImage(), skill.Id);
            }
        }
    }

    /// <summary>The sound warns once at each of its times, with its own early warning sound.</summary>
    private void WarnSound(WatchedSkill skill, int left, IAlertServices alerts)
    {
        foreach (var lead in skill.SoundLeads)
        {
            var key = skill.Id + "|sound" + lead;
            if (left > lead)
            {
                _warned.Remove(key);
            }
            else if (skill.PlaySound && left >= 1 && _warned.Add(key))
            {
                alerts.Sound.Play(skill.WarnSoundPath, skill.WarnSoundVolume);
            }
        }
    }

    /// <summary>The seconds left last shown by the countdown of each burst or mini burst.</summary>
    private readonly Dictionary<string, int> _counted = [];

    /// <summary>
    /// For the last <see cref="WatchedSkill.CountdownSeconds"/> the banner counts down a second at a time, each with
    /// the countdown sound if it is on. Each second shows once, however often the number is read.
    /// </summary>
    private void CountDown(WatchedSkill skill, int left, IAlertServices alerts)
    {
        if (skill.CountdownSeconds <= 0 || left > skill.CountdownSeconds)
        {
            _counted.Remove(skill.Id); // not in it, or a new cooldown started
            return;
        }
        if (left < 1 || (_counted.TryGetValue(skill.Id, out var last) && left >= last))
        {
            return;
        }
        _counted[skill.Id] = left;
        if (skill.ShowBanner)
        {
            alerts.BurstBanner.Show($"{skill.Name} ready in {left}s", skill.ShownIcon?.ToImage(), skill.Id);
        }
        if (skill.TickSound)
        {
            alerts.Sound.PlayTick(skill.TickSoundPath, skill.TickSoundVolume);
        }
    }

    /// <summary>The burst's cooldown number is within <paramref name="closeSeconds"/> of the mini burst's (it was read a moment ago).</summary>
    private bool BurstCloseTo(CooldownRead mini, int closeSeconds)
    {
        if (_burstLeft is not { } read || Settings.BurstReady is not { Enabled: true }
            || mini.Timestamp - read.At > BurstReadingLife)
        {
            return false;
        }
        var burst = read.Remaining - (mini.Timestamp - read.At);
        return Math.Abs((burst - mini.Remaining).TotalSeconds) <= closeSeconds;
    }

    private void ForgetWarnings(string skillId)
    {
        _warned.RemoveWhere(k => k.StartsWith(skillId + "|", StringComparison.Ordinal));
        _counted.Remove(skillId);
    }

    /// <summary>The burst's cooldown number, counted down to <paramref name="now"/>, is within <see cref="SkillNotifierSettings.MiniBurstGapSeconds"/>.</summary>
    private bool BurstComesWithin(TimeSpan now)
    {
        if (_burstLeft is not { } read || Settings.BurstReady is not { Enabled: true } || now - read.At > BurstReadingLife)
        {
            return false;
        }
        return read.Remaining - (now - read.At) <= TimeSpan.FromSeconds(Settings.MiniBurstGapSeconds);
    }

    /// <summary>The skill was used (its cell went dark): its glow stops early with a short fade; banner and sound are left alone.</summary>
    private void OnSkillUsed(SkillUsed evt)
    {
        _held.Remove(evt.SkillId); // used before the fight: nothing to tell at its start
        _ready.Remove(evt.SkillId);
        if (evt.SkillId == SkillNotifierSettings.BurstReadyId)
        {
            _burstIsReady = false;
            _burstLeft = null;
            ForgetNumbers(); // a use that is seen is told by what comes after it
        }
        if (SkillNotifierSettings.IsReadyCheckId(evt.SkillId))
        {
            ForgetWarnings(evt.SkillId); // used: a new cooldown starts
        }
        // A burst started by its own button runs from the use. The burst's use counts either way: it darkens the mini burst's slot.
        for (var i = 0; i < 2; i++)
        {
            var id = i == 0 ? SkillNotifierSettings.BurstReadyId : SkillNotifierSettings.MiniBurstReadyId;
            if (evt.SkillId == id)
            {
                _usedAt[i] = evt.Timestamp; // settled by the next cooldown number, or after a moment without one
                _numberOk[i] = null;
            }
        }
        if (_borderSkill == evt.SkillId)
        {
            StopBorder(); // a screen glow that waits for the use ends with it
        }
        _earlyGlow.Remove(evt.SkillId);
        _earlyBorder.RemoveWhere(k => k.StartsWith(evt.SkillId + "|", StringComparison.Ordinal));
        if (Settings.Find(evt.SkillId) is not null)
        {
            if (_glowing.Remove(evt.SkillId))
            {
                Trace.TraceInformation($"Skill notifier: {evt.SkillId} seen used at {evt.Timestamp.TotalSeconds:0.00} s, its glow ended");
            }
            _glows.Cancel(evt.SkillId);
        }
    }

    /// <summary>
    /// Detection paused or started over: a use can no longer be seen, so no glow may wait for one. Every glow this
    /// module started stops (a skill may be used meanwhile, and a glow over a minimized game would hang in the air).
    /// </summary>
    private void OnDetectionPaused(DetectionPaused evt)
    {
        if (_glowing.Count > 0 || _borderSkill is not null)
        {
            Trace.TraceInformation($"Skill notifier: detection paused at {evt.Timestamp.TotalSeconds:0.00} s (resumes: {evt.Resumes}), {_glowing.Count} glow(s) stopped");
        }
        StopAllGlows();
        _held.Clear(); // a held skill may be used while nothing watches
        _ready.Clear();
        _burstIsReady = false; // what the detectors knew is gone
        _burstLeft = null;
        Array.Clear(_burstBuff); // rebuilt detectors report a showing buff again
        ForgetUses();
        _warned.Clear();
        _earlyGlow.Clear();
        _earlyBorder.Clear();
        if (!evt.Resumes)
        {
            Array.Clear(_burstUntil);
            Array.Clear(_iconSeen);
            Array.Clear(_iconGone);
        }
    }

    /// <summary>The skill's own glow length, strength, fade and speed (null: the Alerts page's).</summary>
    private static GlowTuning? TuningOf(WatchedSkill skill) =>
        skill.HasOwnGlow
            ? new GlowTuning(skill.GlowMilliseconds, skill.GlowIntensity, skill.GlowStopFadeMilliseconds, skill.GlowSpeedPercent, skill.GlowPlayOnce)
            : null;

    private void StopGlow(string skillId)
    {
        _earlyGlow.Remove(skillId);
        if (_glowing.Remove(skillId))
        {
            _glows.Cancel(skillId);
        }
    }

    private void StopAllGlows()
    {
        foreach (var id in _glowing.ToList())
        {
            StopGlow(id);
        }
        StopBorder();
    }

    private void StopBorder()
    {
        DropTestLayers();
        if (_borderSkill is not null)
        {
            _borderSkill = null;
            _glows.CancelBorder();
        }
    }

    private void Alert(WatchedSkill skill, TimeSpan? timestamp, bool skipped = false, string? only = null, bool overlap = false)
    {
        var alerts = _context?.Alerts;
        if (alerts is null)
        {
            return;
        }
        // A warning's glow that is still up goes on as the ready glow (not for the Test button).
        var earlyGlow = timestamp is not null && _earlyGlow.Remove(skill.Id);
        // The screen glow layers already up from starting early (none for the Test button, or once another skill's glow took over).
        var startedEarly = new HashSet<int>();
        for (var i = 0; i < 2; i++)
        {
            if (timestamp is not null && _earlyBorder.Remove(skill.Id + "|border" + i) && _borderSkill == skill.Id)
            {
                startedEarly.Add(i);
            }
        }
        var keepGlow = earlyGlow && skill.GlowWithEarly == ReadyWithEarly.Skip;
        var layerGlow = overlap || (earlyGlow && skill.GlowWithEarly == ReadyWithEarly.Overlap);
        if (skill.IsReadyCheck)
        {
            ForgetWarnings(skill.Id); // it is ready: the next cooldown warns afresh
        }
        if (skill.ShowBanner && !(skill.IsReadyCheck && skill.ReadyBannerOff) && only is null or "Banner" or "Alerts")
        {
            // The player's own captured icon of the skill (none: text only); one banner per skill. The burst and mini
            // burst share a banner of their own, and say which of the two is up.
            if (skill.IsReadyCheck)
            {
                alerts.BurstBanner.Show($"{skill.Name} ready", skill.ShownIcon?.ToImage(), skill.Id);
            }
            else
            {
                alerts.Banner.Show(BannerText, skill.ShownIcon?.ToImage() ?? _context?.TemplateImages.Get(skill.Id), skill.Id);
            }
        }
        // The burst and mini burst have no cooldown to skip: their glow and screen glow show every time.
        skipped |= skill.IsReadyCheck;
        // The Test button (no timestamp) shows the glow whatever it is set to show for.
        var glowDue = timestamp is null || skipped || !skill.GlowOnSkipOnly;
        if (skill.Glow && glowDue && only is null or "Glow" && CellOf(skill) is { } cell)
        {
            // The Test button always uses the normal length: no use will come to end a test glow.
            var tuning = TuningOf(skill);
            TimeSpan? glowFor = null;
            var join = keepGlow ? ResumableGlows.Join.Keep : layerGlow ? ResumableGlows.Join.Layer : ResumableGlows.Join.Replace;
            if (timestamp is { } now)
            {
                _glows.Flash(now, cell, skill.Color, skill.GlowStyle, skill.Id, glowFor, tuning, join);
            }
            else if (layerGlow)
            {
                // The Test button: shown straight away, even while the bar is hidden (on the login screen, say).
                alerts.Flash.FlashLayered(cell, skill.Color, skill.GlowStyle, skill.Id, glowFor, tuning);
            }
            else
            {
                alerts.Flash.Flash(cell, skill.Color, skill.GlowStyle, skill.Id, glowFor, tuning);
            }
            _glowing.Add(skill.Id);
        }
        // The Test button shows the border whatever it is limited to.
        var borderDue = timestamp is not { } at
            || ((skipped || !skill.BorderOnSkipOnly) && (skill.IsReadyCheck || InItsBurst(skill, at)) && !ScreenGlowWaits(skill));
        if (skill.BorderGlow && borderDue && only is null or "Border")
        {
            // Held for the max duration and ended when the skill is used. The Test button has no use to wait for.
            var hold = timestamp is not null;
            var borderColor = AlertColor.ParseOr(skill.BorderColor, AlertColor.DefaultGlow);
            var borderFor = TimeSpan.FromMilliseconds(skill.BorderMilliseconds);
            var borderLook = BorderLook(skill, hold, keep: false, layer: overlap);
            if (timestamp is not { } now)
            {
                TestBorder(skill, alerts, borderColor, borderFor, borderLook);
            }
            else if (startedEarly.Count == 0)
            {
                _glows.FlashBorder(now, borderColor, skill.BorderIntensity, borderFor, borderLook);
            }
            else
            {
                // Only the layer that did not start early comes now, along with the one that is up.
                foreach (var layer in BorderLayers(skill, borderLook, borderFor).Where(l => !startedEarly.Contains(l.Index)))
                {
                    _glows.FlashBorder(now, layer.Color, layer.Intensity, layer.Length, layer.Look with { Layer = true });
                }
            }
            _borderSkill = skill.Id;
        }
        // Several skills ready in the same frame play one sound, not a stack of identical ones.
        if (skill.PlaySound && !(skill.IsReadyCheck && skill.ReadySoundOff) && only is null or "Sound" or "Alerts" && (timestamp is null || timestamp != _lastSoundAt))
        {
            _lastSoundAt = timestamp;
            alerts.Sound.Play(skill.SoundPath, skill.SoundVolume);
        }
    }

    private ClientRect? CellOf(WatchedSkill skill)
    {
        if (!_cells.TryGetValue(skill.Id, out var cell))
        {
            cell = Locate(skill);
            _cells[skill.Id] = cell;
        }
        return cell;
    }

    private ClientRect? Locate(WatchedSkill skill)
    {
        if (_context is not { } context)
        {
            return null;
        }
        if (skill.Slot is { } slot)
        {
            if (context.Quickslots.Cell(slot) is { } cell)
            {
                return cell;
            }
            if (IsMissing(slot))
            {
                return null;
            }
        }
        // Boxed during calibration (before slots, or for a size the layout rules don't cover).
        return context.TemplateImages.Get(skill.Id)?.Source is { IsEmpty: false } source ? source : null;
    }

    private bool IsMissing(QuickslotSlot slot) =>
        _context?.Quickslots is { IsSetUp: true } quickslots && slot.Column >= quickslots.Columns;

    /// <summary>
    /// Once the bar is set up, a skill that only has a box from calibration gets the slot that box is in (and its
    /// template as the icon), so it works at every resolution from then on.
    /// </summary>
    private void AdoptSlots()
    {
        if (_context is not { Quickslots.IsSetUp: true } context)
        {
            return;
        }
        foreach (var skill in Settings.Skills.Where(s => s.Slot is null).ToList())
        {
            if (context.TemplateImages.Get(skill.Id) is { Source: { IsEmpty: false } source } template
                && context.Quickslots.SlotAt(source) is { } slot)
            {
                skill.Icon = SkillIcon.From(template);
                skill.Slot = slot;
            }
        }
    }

    private string StatusOf(WatchedSkill skill, bool located) => skill.Slot switch
    {
        _ when Settings.MainOf(skill) is { } main && skill.Slot is { } shared && !IsMissing(shared) =>
            $"Alternative look of \"{main.Name}\": Row {shared.Row + 1} \u2022 Slot {shared.Column + 1}"
            + (located ? "" : ". Its place on screen isn't known at this size yet."),
        { } slot when IsMissing(slot) => $"Slot missing: the bar has only {_context!.Quickslots.Columns} columns.",
        { } slot => $"Row {slot.Row + 1} \u2022 Slot {slot.Column + 1}"
            + (located ? "" : ". Its place on screen isn't known at this size yet."),
        null when skill.IsReadyCheck => "Pick the slot of the button that runs the whole sequence.",
        null => located ? "Using the box from calibration." : "Pick the skill's slot.",
    };

    /// <summary>The cells may be elsewhere now (a profile or the bar was saved, or the client size changed): running glows stop too.</summary>
    /// <summary>Copies the pictures boxed in calibration into the Burst and Mini burst entries that use one.</summary>
    private void SyncPictures()
    {
        if (_context is null)
        {
            return;
        }
        foreach (var check in Settings.ReadyChecks.Where(r => r.UsesCalibratedPicture))
        {
            var mini = check.Id == SkillNotifierSettings.MiniBurstReadyId;
            if (_context.TemplateImages.Get(BurstSettings.PictureId(_context.Character, mini)) is { } template)
            {
                check.DisplayIcon = SkillIcon.From(template);
            }
        }
    }

    private void OnCellsMoved(object? sender, EventArgs e)
    {
        if (_glowing.Count > 0 || _borderSkill is not null)
        {
            Trace.TraceInformation($"Skill notifier: calibration or quickslot bar changed, {_glowing.Count} glow(s) stopped");
        }
        SyncPictures();
        StopAllGlows();
        AdoptSlots();
        RefreshCells();
    }

    // With characters, the skills are the active character's; the rest is shared.
    private void Load()
    {
        ReadSaved();
        var images = _context!.TemplateImages;
        bool Calibrated(bool mini) => images.IsCalibratedAnywhere(BurstSettings.IconId(_context.Character, mini));
        _loading = true;
        bool older;
        try
        {
            older = Settings.Burst.TakeOlder(() => Calibrated(mini: false), BurstSettings.DefaultSeconds)
                | Settings.MiniBurst.TakeOlder(() => Calibrated(mini: true), BurstSettings.DefaultMiniSeconds);
        }
        finally
        {
            _loading = false;
        }
        if (older)
        {
            Save(); // decided once: an icon calibrated later doesn't change it back
        }
    }

    private void ReadSaved()
    {
        var context = _context!;
        _loading = true;
        try
        {
            if (context.Character is not { } character)
            {
                Settings.CopyFrom(context.Settings.Get<SkillNotifierSettings>());
                return;
            }
            var shared = context.Settings.Get<SkillNotifierSharedSettings>();
            var all = new SkillNotifierSettings
            {
                RecentColors = shared.RecentColors,
            };
            var own = character.Settings.Get<SkillNotifierCharacterSettings>();
            all.Presets = own.Presets;
            all.ActivePreset = own.ActivePreset;
            all.Burst = own.Burst;
            all.MiniBurst = own.MiniBurst;
            all.MiniBurstGapSeconds = own.MiniBurstGapSeconds;
            all.BurstReady = own.BurstReady;
            all.MiniBurstReady = own.MiniBurstReady;
            all.Skills = new(own.Skills);
            all.NextSkillNumber = Math.Max(all.NextSkillNumber, shared.NextSkillNumber);
            Settings.CopyFrom(all);
        }
        finally
        {
            _loading = false;
        }
    }

    private void Save()
    {
        // While loading, the settings hold a mix of two characters; writing that would corrupt one of them.
        if (_loading || _seeding || _context is not { } context)
        {
            return;
        }
        if (context.Character is not { } character)
        {
            context.Settings.Set(Settings);
            return;
        }
        context.Settings.Set(new SkillNotifierSharedSettings
        {
            NextSkillNumber = Settings.NextSkillNumber,
            RecentColors = Settings.RecentColors,
        });
        character.Settings.Set(new SkillNotifierCharacterSettings
        {
            Skills = [.. Settings.Skills],
            Presets = Settings.Presets,
            ActivePreset = Settings.ActivePreset,
            Burst = Settings.Burst,
            MiniBurst = Settings.MiniBurst,
            MiniBurstGapSeconds = Settings.MiniBurstGapSeconds,
            BurstReady = Settings.BurstReady,
            MiniBurstReady = Settings.MiniBurstReady,
        });
    }

    /// <summary>Gives a skill saved by an older version the glow settings all skills shared then, as its own.</summary>
    private void SeedGlowSettings()
    {
        if (_seeding || _loading || _context?.Alerts is not { } alerts)
        {
            return;
        }
        var unseeded = Settings.Skills.Concat(Settings.ReadyChecks).Where(s => !s.HasOwnGlow).ToList();
        if (unseeded.Count == 0)
        {
            return;
        }
        _seeding = true;
        try
        {
            foreach (var skill in unseeded)
            {
                // A style picked before skills had their own settings is kept.
                skill.UseGlowDefaults(alerts.GlowDefaults, skill.GlowStyle ?? alerts.DefaultGlowStyle);
            }
        }
        finally
        {
            _seeding = false;
        }
        Save(); // once, with every copied value
    }

    private void OnCharacterChanged(object? sender, EventArgs e)
    {
        StopAllGlows(); // another character's skills must not keep glowing, even under the same id
        ForgetBursts();
        _burstIsReady = false;
        _ready.Clear(); // the other character's skills share ids
        Load();
        _preset = Settings.Presets[Settings.ActivePreset];
        SeedGlowSettings();
        AdoptSlots();
        RefreshCells();
        QuickslotWatchesChanged?.Invoke(this, EventArgs.Empty);
    }

    private void OnSettingsChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(SkillNotifierSettings.SkillsOnlyInBossFights) or nameof(SkillNotifierSettings.BurstOnlyInBossFights)
            or nameof(SkillNotifierSettings.ScreenGlowOnlyInBossFights))
        {
            _held.Clear(); // only what comes ready from now on waits for a fight
        }
        if (e.PropertyName is nameof(SkillNotifierSettings.Burst) or nameof(SkillNotifierSettings.MiniBurst))
        {
            ForgetBursts(); // told another way from now on
            QuickslotWatchesChanged?.Invoke(this, EventArgs.Empty);
        }
        if (e.PropertyName is nameof(SkillNotifierSettings.BurstReady) or nameof(SkillNotifierSettings.MiniBurstReady))
        {
            SeedGlowSettings();
            foreach (var id in _glowing.ToList())
            {
                if (Settings.Find(id) is not { Enabled: true, Glow: true })
                {
                    StopGlow(id);
                }
            }
            if (_borderSkill is { } shown && Settings.Find(shown) is not { Enabled: true, BorderGlow: true })
            {
                StopBorder();
            }
            RefreshCells();
            QuickslotWatchesChanged?.Invoke(this, EventArgs.Empty);
        }
        if (e.PropertyName == nameof(SkillNotifierSettings.Skills))
        {
            // Presets share skill ids, on other slots: nothing may stay glowing across a switch.
            if (!_loading && !ReferenceEquals(_preset, Settings.Presets[Settings.ActivePreset]))
            {
                _preset = Settings.Presets[Settings.ActivePreset];
                StopAllGlows();
                _held.Clear();
                _ready.Clear();
            }
            SeedGlowSettings();
            // A removed or switched-off skill, or one whose glow was switched off, can't be watched for its use any more.
            foreach (var id in _glowing.ToList())
            {
                if (Settings.Find(id) is not { Enabled: true, Glow: true })
                {
                    StopGlow(id);
                }
            }
            if (_borderSkill is { } border && Settings.Find(border) is not { Enabled: true, BorderGlow: true })
            {
                StopBorder();
            }
            RefreshCells();
            QuickslotWatchesChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    /// <summary>Forgets the cached cells and updates each skill's status.</summary>
    private void RefreshCells()
    {
        _cells.Clear();
        foreach (var skill in Settings.Skills.Concat(Settings.ReadyChecks))
        {
            var located = CellOf(skill) is not null;
            skill.IsCalibrated = located;
            skill.Status = StatusOf(skill, located);
        }
    }
}
