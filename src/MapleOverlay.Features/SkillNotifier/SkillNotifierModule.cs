using System.ComponentModel;
using MapleOverlay.Core;
using MapleOverlay.Core.Calibration;
using MapleOverlay.Core.Events;

namespace MapleOverlay.Features.SkillNotifier;

/// <summary>
/// Better skill notifier: the player picks quickslot skills to watch; when one comes off cooldown (the quickslot
/// detector's <see cref="SkillReady"/>, from the icon's white ready flash) it shows a banner with the skill's icon and "Available",
/// plays the alert sound and/or glows around the skill's quickslot cell, as chosen per skill. Each watched skill is
/// a calibration icon (its quickslot cell, boxed inside the quickslot region), so the wizard asks for it and the
/// detector watches it. When the skill is used (<see cref="SkillUsed"/>) its glow stops early. A skill set to glow
/// until used glows until then, at most <see cref="SkillNotifierSettings.GlowUntilUsedLimitSeconds"/>; every glow
/// also stops when detection pauses (<see cref="DetectionPaused"/>), the calibration changes, the skill is removed or
/// its glow switched off, or the module stops. No overlay widget.
/// </summary>
public sealed class SkillNotifierModule : IFeatureModule
{
    public const string ModuleId = "skill-notifier";

    private readonly Dictionary<string, ClientRect?> _cells = new(StringComparer.Ordinal);
    private readonly List<IDisposable> _running = [];

    /// <summary>Skills whose glow this module started and hasn't stopped (a glow may also have ended on its own).</summary>
    private readonly HashSet<string> _glowing = new(StringComparer.Ordinal);
    private IModuleContext? _context;
    private TimeSpan? _lastSoundAt;

    public SkillNotifierModule()
        : this(new SkillNotifierSettings())
    {
    }

    public SkillNotifierModule(SkillNotifierSettings settings)
    {
        Settings = settings ?? throw new ArgumentNullException(nameof(settings));
    }

    public string Id => ModuleId;

    public string DisplayName => "Skill notifier";

    /// <summary>
    /// The quickslot region plus one icon (the quickslot cell) per watched skill, searched in the quickslot region.
    /// Nothing while no skill is watched, so players who don't use the notifier are never asked to box the quickslots.
    /// Read again each time, so a newly added skill shows up in the next calibration.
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
            return new CalibrationRequirements(
                [new RegionRequirement(KnownRegions.Quickslots, "Quickslots")],
                skills.Select(s => new IconRequirement(
                    s.Id, $"Quickslot cell of \"{s.Name}\" (box the skill's icon in the quickslots while it is ready)",
                    [KnownRegions.Quickslots])));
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
        Settings.CopyFrom(context.Settings.Get<SkillNotifierSettings>());
        Settings.PropertyChanged += (_, _) => context.Settings.Set(Settings);
        Settings.PropertyChanged += OnSettingsChanged;
        context.TemplateImages.Changed += OnTemplateImagesChanged;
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
        _running.Add(context.Events.Subscribe<DetectionPaused>(OnDetectionPaused));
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
    }

    public object? CreateWidget() => null;

    public object? CreateSettingsView() => new SkillNotifierSettingsView(Settings, Test);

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
        if (Settings.Find(evt.SkillId) is { } skill)
        {
            Alert(skill, evt.Timestamp);
        }
    }

    /// <summary>The skill was used (its cell went dark): its glow stops early with a short fade; banner and sound are left alone.</summary>
    private void OnSkillUsed(SkillUsed evt)
    {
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
    private void OnDetectionPaused(DetectionPaused evt) => StopAllGlows();

    /// <summary>The glow's length: the safety limit for a skill that glows until used, else the Alerts page's length.</summary>
    private TimeSpan? GlowLengthFor(WatchedSkill skill) =>
        skill.GlowUntilUsed ? TimeSpan.FromSeconds(Settings.GlowUntilUsedLimitSeconds) : null;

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
    }

    private void Alert(WatchedSkill skill, TimeSpan? timestamp)
    {
        var alerts = _context?.Alerts;
        if (alerts is null)
        {
            return;
        }
        if (skill.ShowBanner)
        {
            // The player's own calibrated icon of the skill (none: text only); one banner per skill.
            alerts.Banner.Show(BannerText, _context?.TemplateImages.Get(skill.Id), skill.Id);
        }
        if (skill.Glow && CellOf(skill.Id) is { } cell)
        {
            // The Test button always uses the Alerts page's length: no use will come to end a test glow.
            alerts.Flash.Flash(cell, skill.Color, skill.GlowStyle, skill.Id, timestamp is null ? null : GlowLengthFor(skill));
            _glowing.Add(skill.Id);
        }
        // Several skills ready in the same frame play one sound, not a stack of identical ones.
        if (skill.PlaySound && (timestamp is null || timestamp != _lastSoundAt))
        {
            _lastSoundAt = timestamp;
            alerts.Sound.Play();
        }
    }

    private ClientRect? CellOf(string skillId)
    {
        if (!_cells.TryGetValue(skillId, out var cell))
        {
            cell = _context?.TemplateImages.Get(skillId)?.Source is { IsEmpty: false } source ? source : null;
            _cells[skillId] = cell;
        }
        return cell;
    }

    /// <summary>A profile was saved or the client size changed: cells may have moved, so running glows stop too.</summary>
    private void OnTemplateImagesChanged(object? sender, EventArgs e)
    {
        StopAllGlows();
        RefreshCells();
    }

    private void OnSettingsChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(SkillNotifierSettings.Skills))
        {
            // A removed skill, or one whose glow was switched off, can't be watched for its use any more.
            foreach (var id in _glowing.ToList())
            {
                if (Settings.Find(id) is not { Glow: true })
                {
                    StopGlow(id);
                }
            }
            RefreshCells();
        }
    }

    /// <summary>Forgets the cached cells (a profile was saved or the client size changed) and updates each skill's calibrated flag.</summary>
    private void RefreshCells()
    {
        _cells.Clear();
        foreach (var skill in Settings.Skills)
        {
            skill.IsCalibrated = CellOf(skill.Id) is not null;
        }
    }
}
