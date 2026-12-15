using System.ComponentModel;
using MapleOverlay.Core;
using MapleOverlay.Core.Alerts;
using MapleOverlay.Core.Calibration;
using MapleOverlay.Core.Events;

namespace MapleOverlay.Features.SkillNotifier;

/// <summary>
/// Better skill notifier: the player picks quickslot skills to watch; when one comes off cooldown (the quickslot
/// detector's <see cref="SkillReady"/>, from the icon's white ready flash) it shows a banner with the skill's icon and "Available",
/// plays the alert sound and/or glows around the skill's quickslot cell, as chosen per skill. A skill is found by
/// its slot on the quickslot bar (<see cref="IQuickslots"/>), so it works at every resolution; the App watches the
/// cells listed in <see cref="QuickslotWatches"/>. A skill boxed during calibration, from before slots, keeps using
/// that box until the bar is set up and it can be matched to a slot. When the skill is used (<see cref="SkillUsed"/>) its glow stops early. A skill set to glow
/// until used glows until then, at most <see cref="SkillNotifierSettings.GlowUntilUsedLimitSeconds"/>; every glow
/// also stops when detection pauses (<see cref="DetectionPaused"/>), the calibration changes, the skill is removed or
/// its glow switched off, or the module stops. No overlay widget.
/// </summary>
public sealed class SkillNotifierModule : IFeatureModule, IQuickslotWatcher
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
    }

    public event EventHandler? QuickslotWatchesChanged;

    public IReadOnlyList<QuickslotWatch> QuickslotWatches =>
        Settings.Skills.Where(s => s.Enabled)
            .Select(s => new QuickslotWatch(s.Id, s.Slot, s.Icon?.ToImage()))
            .Concat(Settings.ReadyChecks.Where(s => s.Enabled && s.Slot is not null)
                .Select(s => new QuickslotWatch(s.Id, s.Slot, s.Icon?.ToImage(), NoFlash: true)))
            .ToList();

    private BurstSettings BurstOf(int index) => index == 0 ? Settings.Burst : Settings.MiniBurst;

    /// <summary>Whether any skill's screen border waits for this burst.</summary>
    private bool IsUsed(int burst) =>
        Settings.Skills.Any(s => s is { Enabled: true, BorderGlow: true } && (burst == 0 ? s.BorderInBurst : s.BorderInMiniBurst));

    public string Id => ModuleId;

    public string DisplayName => "Skill notifier";

    /// <summary>
    /// Nothing while no skill is watched. Skills found by slot need no calibration; the player may draw the bar where
    /// the computed grid doesn't line up (optional). Until the bar is set up, a skill without a slot can still be
    /// boxed, so the wizard asks for the quickslots and its cell. Read again each time.
    /// </summary>
    public CalibrationRequirements CalibrationRequirements
    {
        get
        {
            var skills = Settings.Skills.ToList();
            if (skills.Count == 0)
            {
                return CalibrationRequirements.None;
            }
            var boxed = _context?.Quickslots.IsSetUp == true ? [] : skills.Where(s => s.Slot is null).ToList();
            var buffs = Enumerable.Range(0, 2).Where(i => IsUsed(i) && BurstOf(i).Source == BurstSource.BuffIcon).ToList();
            var regions = new List<RegionRequirement>
            {
                new(KnownRegions.QuickslotGrid, "Quickslot bar", IsOptional: true),
            };
            if (boxed.Count > 0)
            {
                regions.Add(new RegionRequirement(KnownRegions.Quickslots, "Quickslots"));
            }
            if (buffs.Count > 0)
            {
                regions.Add(new RegionRequirement(KnownRegions.BuffBar, "Buff bar"));
                regions.Add(new RegionRequirement(KnownRegions.BuffFavorites, "Buff favorites", IsOptional: true));
            }
            var icons = boxed.Select(s => new IconRequirement(
                s.Id, $"Quickslot cell of \"{s.Name}\" (box the skill's icon in the quickslots while it is ready)",
                [KnownRegions.Quickslots]));
            return new CalibrationRequirements(
                regions,
                icons.Concat(buffs.Select(i => new IconRequirement(
                    BurstSettings.IconId(_context?.Character, mini: i == 1), i == 0 ? "Burst buff" : "Mini burst buff",
                    [KnownRegions.BuffBar, KnownRegions.BuffFavorites]))));
        }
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
        _running.Add(context.Events.Subscribe<SkillUsed>(OnSkillUsed));
        _running.Add(context.Events.Subscribe<CooldownRead>(OnCooldownRead));
        _running.Add(context.Events.Subscribe<DetectionPaused>(OnDetectionPaused));
        _running.Add(context.Events.Subscribe<BuffAppeared>(e => SetBurstBuff(e.BuffId, showing: true, e.Timestamp)));
        _running.Add(context.Events.Subscribe<BuffDisappeared>(e => SetBurstBuff(e.BuffId, showing: false, e.Timestamp)));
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
    }

    private void SetBurstBuff(string buffId, bool showing, TimeSpan now)
    {
        for (var i = 0; i < 2; i++)
        {
            if (BurstOf(i).Source == BurstSource.BuffIcon && buffId == BurstSettings.IconId(_context?.Character, mini: i == 1))
            {
                _burstBuff[i] = showing;
                // Seen again while the timer runs (a flicker, or detectors rebuilt): still the same burst.
                if (showing && !(now < _burstUntil[i]))
                {
                    _burstUntil[i] = now + TimeSpan.FromSeconds(BurstOf(i).Seconds);
                }
            }
        }
    }

    private void ForgetBursts()
    {
        Array.Clear(_burstBuff);
        Array.Clear(_burstUntil);
    }

    private bool IsOn(int burst, TimeSpan now) =>
        BurstOf(burst).Source == BurstSource.BuffIcon && BurstOf(burst).Lasts == BurstLength.WhileShown
            ? _burstBuff[burst]
            : now < _burstUntil[burst];

    /// <summary>True when the skill's screen border isn't limited to a burst, or one it is limited to is on.</summary>
    private bool InItsBurst(WatchedSkill skill, TimeSpan now) =>
        !(skill.BorderInBurst || skill.BorderInMiniBurst)
        || (skill.BorderInBurst && IsOn(0, now)) || (skill.BorderInMiniBurst && IsOn(1, now));

    public object? CreateWidget() => null;

    public object? CreateSettingsView() => new SkillNotifierSettingsView(
        Settings, Test, _context?.Quickslots ?? NoQuickslots.Instance, _context?.Character, _context?.Alerts, _context?.Actions,
        _context?.TemplateImages);

    /// <summary>Fires the skill's chosen alerts as if it had just come off cooldown (the settings page's Test button).</summary>
    public void Test(WatchedSkill skill)
    {
        ArgumentNullException.ThrowIfNull(skill);
        Alert(skill, timestamp: null);
    }

    /// <summary>The banner text, like the game's own notifier; the skill is shown by its icon next to it.</summary>
    public const string BannerText = "Available";

    private void OnSkillReady(SkillReady evt)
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
        else if (skill.Id == SkillNotifierSettings.MiniBurstReadyId)
        {
            // The mini burst has the burst's skills, only fewer: when the burst is up so is the mini, and only the burst alerts.
            // Likewise when the burst is about to be: its cooldown number, read when the mini comes ready, is within the gap.
            if (_burstIsReady || BurstComesWithin(evt.Timestamp))
            {
                return;
            }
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
        if (evt.SkillId == SkillNotifierSettings.BurstReadyId)
        {
            _burstLeft = (evt.Remaining, evt.Timestamp);
        }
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
        if (evt.SkillId == SkillNotifierSettings.BurstReadyId)
        {
            _burstIsReady = false;
            _burstLeft = null;
        }
        // A burst told by its own button runs from the use.
        for (var i = 0; i < 2; i++)
        {
            var id = i == 0 ? SkillNotifierSettings.BurstReadyId : SkillNotifierSettings.MiniBurstReadyId;
            if (evt.SkillId == id && BurstOf(i).Source == BurstSource.Slot)
            {
                _burstUntil[i] = evt.Timestamp + TimeSpan.FromSeconds(BurstOf(i).Seconds);
            }
        }
        if (_borderSkill == evt.SkillId)
        {
            StopBorder(); // a screen glow that waits for the use ends with it
        }
        if (Settings.Find(evt.SkillId) is not null)
        {
            _glowing.Remove(evt.SkillId);
            _context?.Alerts.Flash.Cancel(evt.SkillId);
        }
    }

    /// <summary>
    /// Detection paused or started over: a use can no longer be seen, so no glow may wait for one. Every glow this
    /// module started stops (a skill may be used meanwhile, and a glow over a minimized game would hang in the air).
    /// </summary>
    private void OnDetectionPaused(DetectionPaused evt)
    {
        StopAllGlows();
        _burstIsReady = false; // what the detectors knew is gone
        _burstLeft = null;
        Array.Clear(_burstBuff); // rebuilt detectors report a showing buff again
        if (!evt.Resumes)
        {
            Array.Clear(_burstUntil);
        }
    }

    /// <summary>The glow's length: the safety limit for a skill that glows until used, else its usual length (null).</summary>
    private TimeSpan? GlowLengthFor(WatchedSkill skill) =>
        skill.GlowUntilUsed
            ? TimeSpan.FromSeconds(skill.HasOwnGlow ? skill.GlowUntilUsedSeconds : Settings.GlowUntilUsedLimitSeconds)
            : null;

    private void StopGlow(string skillId)
    {
        if (_glowing.Remove(skillId))
        {
            _context?.Alerts.Flash.Cancel(skillId);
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
        if (_borderSkill is not null)
        {
            _borderSkill = null;
            _context?.Alerts.Flash.CancelBorder();
        }
    }

    private void Alert(WatchedSkill skill, TimeSpan? timestamp, bool skipped = false)
    {
        var alerts = _context?.Alerts;
        if (alerts is null)
        {
            return;
        }
        if (skill.ShowBanner)
        {
            // The player's own captured icon of the skill (none: text only); one banner per skill. The burst and mini
            // burst share a banner of their own, and say which of the two is up.
            if (skill.IsReadyCheck)
            {
                alerts.BurstBanner.Show($"{skill.Name} ready", skill.Icon?.ToImage(), skill.Id);
            }
            else
            {
                alerts.Banner.Show(BannerText, skill.Icon?.ToImage() ?? _context?.TemplateImages.Get(skill.Id), skill.Id);
            }
        }
        // The burst and mini burst have no cooldown to skip: their glow and screen glow show every time.
        skipped |= skill.IsReadyCheck;
        // The Test button (no timestamp) shows the glow whatever it is set to show for.
        var glowDue = timestamp is null || skipped || !skill.GlowOnSkipOnly;
        if (skill.Glow && glowDue && CellOf(skill) is { } cell)
        {
            // The Test button always uses the normal length: no use will come to end a test glow.
            var tuning = skill.HasOwnGlow
                ? new GlowTuning(skill.GlowMilliseconds, skill.GlowIntensity, skill.GlowStopFadeMilliseconds)
                : null;
            alerts.Flash.Flash(
                cell, skill.Color, skill.GlowStyle, skill.Id, timestamp is null ? null : GlowLengthFor(skill), tuning);
            _glowing.Add(skill.Id);
        }
        // The Test button shows the border whatever it is limited to.
        var borderDue = timestamp is not { } at || ((skipped || !skill.BorderOnSkipOnly) && (skill.IsReadyCheck || InItsBurst(skill, at)));
        if (skill.BorderGlow && borderDue)
        {
            // Until used: held to the safety limit and ended when the skill is used. The Test button has no use to wait for.
            var hold = skill.BorderUntilUsed && timestamp is not null;
            alerts.Flash.FlashBorder(
                AlertColor.ParseOr(skill.BorderColor, AlertColor.DefaultGlow), skill.BorderIntensity,
                hold ? TimeSpan.FromSeconds(Settings.GlowUntilUsedLimitSeconds) : TimeSpan.FromMilliseconds(skill.BorderMilliseconds),
                new ScreenGlowLook(skill.BorderPattern, skill.BorderMotion, hold, !skill.BorderFade));
            _borderSkill = skill.Id;
        }
        // Several skills ready in the same frame play one sound, not a stack of identical ones.
        if (skill.PlaySound && (timestamp is null || timestamp != _lastSoundAt))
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
        { } slot when IsMissing(slot) => $"Slot missing: the bar has only {_context!.Quickslots.Columns} columns.",
        { } slot => $"Row {slot.Row + 1}, column {slot.Column + 1}."
            + (located ? "" : " Its place on screen isn't known at this size yet."),
        null when skill.IsReadyCheck => "Pick the slot of the button that runs the whole sequence.",
        null => located ? "Using the box from calibration." : "Pick the skill's slot.",
    };

    /// <summary>The cells may be elsewhere now (a profile or the bar was saved, or the client size changed): running glows stop too.</summary>
    private void OnCellsMoved(object? sender, EventArgs e)
    {
        StopAllGlows();
        AdoptSlots();
        RefreshCells();
    }

    // With characters, the skills are the active character's; the rest is shared.
    private void Load()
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
                GlowUntilUsedLimitSeconds = shared.GlowUntilUsedLimitSeconds,
                RecentColors = shared.RecentColors,
                GlowColor = shared.GlowColor,
                GlowOnSkipOnly = shared.GlowOnSkipOnly,
                GlowUntilUsed = shared.GlowUntilUsed,
                ScreenGlowColor = shared.ScreenGlowColor,
                ScreenGlowOnSkipOnly = shared.ScreenGlowOnSkipOnly,
                ScreenGlowIntensity = shared.ScreenGlowIntensity,
                ScreenGlowMilliseconds = shared.ScreenGlowMilliseconds,
                ScreenGlowPattern = shared.ScreenGlowPattern,
                ScreenGlowMotion = shared.ScreenGlowMotion,
                ScreenGlowFade = shared.ScreenGlowFade,
                ScreenGlowUntilUsed = shared.ScreenGlowUntilUsed,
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
            GlowUntilUsedLimitSeconds = Settings.GlowUntilUsedLimitSeconds,
            RecentColors = Settings.RecentColors,
            GlowColor = Settings.GlowColor,
            GlowOnSkipOnly = Settings.GlowOnSkipOnly,
            GlowUntilUsed = Settings.GlowUntilUsed,
            ScreenGlowColor = Settings.ScreenGlowColor,
            ScreenGlowOnSkipOnly = Settings.ScreenGlowOnSkipOnly,
            ScreenGlowIntensity = Settings.ScreenGlowIntensity,
            ScreenGlowMilliseconds = Settings.ScreenGlowMilliseconds,
            ScreenGlowPattern = Settings.ScreenGlowPattern,
            ScreenGlowMotion = Settings.ScreenGlowMotion,
            ScreenGlowFade = Settings.ScreenGlowFade,
            ScreenGlowUntilUsed = Settings.ScreenGlowUntilUsed,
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

    /// <summary>Gives a new skill (or one saved by an older version) the glow settings for all skills, as its own.</summary>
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
                skill.UseGlowDefaults(alerts.GlowDefaults, skill.GlowStyle ?? alerts.DefaultGlowStyle, Settings.GlowUntilUsedLimitSeconds);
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
        Load();
        _preset = Settings.Presets[Settings.ActivePreset];
        SeedGlowSettings();
        AdoptSlots();
        RefreshCells();
        QuickslotWatchesChanged?.Invoke(this, EventArgs.Empty);
    }

    private void OnSettingsChanged(object? sender, PropertyChangedEventArgs e)
    {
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
