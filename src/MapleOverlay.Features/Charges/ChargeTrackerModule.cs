using System.ComponentModel;
using System.Text.Json;
using MapleOverlay.Core;
using MapleOverlay.Core.Alerts;
using MapleOverlay.Core.Calibration;
using MapleOverlay.Core.Events;
using MapleOverlay.Core.Settings;

namespace MapleOverlay.Features.Charges;

/// <summary>
/// Charge tracker: shows the count on any skill icon (quickslot charges or buff stacks) large, with the icon, in a
/// widget of its own that the player puts anywhere.
/// </summary>
public sealed partial class ChargeTrackerModule : IFeatureModule, IChargeWatcher, IMultiWidgetModule, ILayoutPreview, IGlowColorChoice, IRecentColors, IWatchedItems
{
    private const int MaxRecentColors = 3;
    /// <summary>Keys the saved settings: never change it.</summary>
    public const string ModuleId = "charge-tracker";

    public const string IconPrefix = "charge-";

    public const int MaxSkills = 10;

    private readonly Dictionary<string, ChargeWidgetModel> _models = new(StringComparer.Ordinal);
    private readonly Dictionary<string, ChargeWidget> _views = new(StringComparer.Ordinal);
    private readonly List<IDisposable> _running = [];
    private IModuleContext? _context;
    private ChargeSharedSettings _shared = new();
    private ChargeCharacterSettings _own = new();
    private string? _characterId;
    private bool _bossFight;
    private bool _layoutPreview;

    public string Id => ModuleId;

    public string DisplayName => "Charge Tracker";

    public bool IsRunning => _running.Count > 0;

    public IReadOnlyList<ChargeSkill> Skills => _own.Skills;

    public IReadOnlyList<ChargeWatch> ChargeWatches =>
        [.. Skills.Where(s => s.IsWatched).Select(s => new ChargeWatch(s.Id, s.IsBuff ? null : s.Slot))];

    /// <summary>The buffs, and the quickslot skills whose count says when they are used.</summary>
    public IReadOnlyList<WatchedItem> WatchedItems =>
    [
        .. Skills.Where(s => s.IsBuff || s.UsedWhen != ChargeUse.Never).Select(s => new WatchedItem(
            s.Id, s.Name, !s.IsBuff && s.IsWatched ? s.Slot : null, IsOn: s.IsWatched, Picture: s.CleanPicture?.ToImage() ?? s.Picture?.ToImage(), IsBuff: s.IsBuff,
            OffSlot: s.IsBuff || s.IsWatched ? null : s.Slot,
            UsedBy: s.UsedWhen == ChargeUse.Never ? null : new CountRule(s.UsedWhen == ChargeUse.AtNumber ? s.UsedAt : null, s.NoNumberIsZero))),
    ];

    public bool OwnsChargeIcon(string iconId) => iconId.StartsWith(IconPrefix, StringComparison.Ordinal);

    public IReadOnlyList<ModuleWidget> Widgets
    {
        get
        {
            var widgets = new List<ModuleWidget>();
            foreach (var skill in Skills.Where(s => s.IsWatched))
            {
                if (!_views.TryGetValue(skill.Id, out var view))
                {
                    _views[skill.Id] = view = new ChargeWidget { DataContext = Model(skill.Id) };
                }
                widgets.Add(new ModuleWidget(skill.Id, skill.Name, view));
            }
            return widgets;
        }
    }

    public event EventHandler? ChargeWatchesChanged;

    public event EventHandler? WidgetsChanged;

    /// <summary>The skills, a picture or the calibration changed: the settings page redraws.</summary>
    public event EventHandler? Changed;

    /// <summary>Something in the saved settings was changed: the settings page's "Undo all" may now have work to do.</summary>
    internal event EventHandler? Saved;

    /// <summary>The character's skills and the shared look as one string, to go back to with <see cref="Restore"/>.</summary>
    public string Snapshot() => JsonSerializer.Serialize(new State(
        _characterId, _own, _shared.DigitSizePercent, _shared.DigitStyleId, _shared.DigitColorHex));

    /// <summary>Puts a <see cref="Snapshot"/> back; one of another character is left alone. Skill numbers are not reused.</summary>
    public void Restore(string snapshot)
    {
        var state = JsonSerializer.Deserialize<State>(snapshot)!;
        if (state.CharacterId != _characterId)
        {
            return;
        }
        _own = state.Own;
        _shared.DigitSizePercent = state.DigitSizePercent;
        _shared.DigitStyleId = state.DigitStyleId;
        _shared.DigitColorHex = state.DigitColorHex;
        _context?.Settings.Set(_shared);
        foreach (var id in _models.Keys.Where(id => Skills.All(s => s.Id != id)).ToList())
        {
            _models.Remove(id);
            _views.Remove(id);
        }
        foreach (var skill in Skills)
        {
            Model(skill.Id).Icon = IconOf(skill);
        }
        ApplyAll();
        SkillsChanged();
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(IGlowColorChoice.GlowColor)));
    }

    private sealed record State(
        string? CharacterId, ChargeCharacterSettings Own, int DigitSizePercent, string DigitStyleId, string DigitColorHex);

    public CalibrationRequirements CalibrationRequirements
    {
        get
        {
            var shown = Skills.Where(s => s.Enabled).ToList();
            var buffs = shown.Where(s => s.IsBuff).ToList();
            RegionRequirement[] regions = buffs.Count == 0
                ? []
                :
                [
                    new RegionRequirement(KnownRegions.BuffBar, "Buff bar"),
                    new RegionRequirement(KnownRegions.BuffFavorites, "Buff favorites", IsOptional: true),
                ];
            return new CalibrationRequirements(
                regions,
                [
                    .. buffs.Select(s => new IconRequirement(
                        s.Id, $"{s.Name} icon", [KnownRegions.BuffBar, KnownRegions.BuffFavorites])),
                    .. shown.Select(s => new IconRequirement(
                        s.CleanIconId, $"{s.Name} clean icon", [],
                        "Box it where no key or number covers it, such as in the skill menu. It is only used for show.",
                        Anywhere: true, IsOptional: true)),
                ]);
        }
    }

    /// <summary>What a tracked skill's widget shows.</summary>
    public ChargeWidgetModel Model(string skillId)
    {
        if (!_models.TryGetValue(skillId, out var model))
        {
            _models[skillId] = model = new ChargeWidgetModel();
            if (Skills.FirstOrDefault(s => s.Id == skillId) is { } skill)
            {
                model.Icon = IconOf(skill);
            }
            Apply(skillId, model);
        }
        return model;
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
        if (context.Character is { } character)
        {
            character.Changed += OnCharacterChanged;
        }
        context.TemplateImages.Changed += (_, _) => RefreshIcons();
    }

    /// <summary>Digit height as a percentage of the icon's (saved, shared by all counts).</summary>
    public int DigitSizePercent
    {
        get => _shared.DigitSizePercent;
        set
        {
            _shared.DigitSizePercent = value;
            SaveLook();
        }
    }

    /// <summary>A <see cref="Common.DigitStyle"/> id (saved, shared by all counts).</summary>
    public string DigitStyleId
    {
        get => _shared.DigitStyleId;
        set
        {
            _shared.DigitStyleId = value;
            SaveLook();
        }
    }

    /// <summary><c>#RRGGBB</c> (saved, shared by all counts).</summary>
    public string DigitColorHex
    {
        get => _shared.DigitColorHex;
        set
        {
            _shared.DigitColorHex = value;
            SaveLook();
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(IGlowColorChoice.GlowColor)));
        }
    }

    public List<string> RecentColors => _shared.RecentColors ?? [];

    public void RememberColor(string color)
    {
        if (AlertColor.TryParse(color, out var parsed))
        {
            var hex = parsed.ToHex();
            _shared.RecentColors = [hex, .. RecentColors.Where(c => c != hex).Take(MaxRecentColors - 1)];
            SaveLook();
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(RecentColors)));
        }
    }

    // The digit colour as the colour controls take it.
    string IGlowColorChoice.GlowColor
    {
        get => DigitColorHex;
        set => DigitColorHex = value;
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    private void SaveLook()
    {
        _context?.Settings.Set(_shared);
        ApplyAll();
        Saved?.Invoke(this, EventArgs.Empty);
    }

    public void SetBossFightsOnly(ChargeSkill skill, bool only)
    {
        ArgumentNullException.ThrowIfNull(skill);
        skill.BossFightsOnly = only;
        OwnSection?.Set(_own);
        ApplyAll();
        Saved?.Invoke(this, EventArgs.Empty);
        EvaluateAll();
    }

    public void SetNoNumberIsZero(ChargeSkill skill, bool isZero)
    {
        ArgumentNullException.ThrowIfNull(skill);
        skill.NoNumberIsZero = isZero;
        OwnSection?.Set(_own);
        Saved?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>When the skill counts as used, and the number for "at a number".</summary>
    public void SetUsed(ChargeSkill skill, ChargeUse when, int at)
    {
        ArgumentNullException.ThrowIfNull(skill);
        (skill.UsedWhen, skill.UsedAt) = (when, Math.Clamp(at, 1, ChargeAlert.MaxNumber));
        OwnSection?.Set(_own);
        Saved?.Invoke(this, EventArgs.Empty);
    }

    private void Apply(string skillId, ChargeWidgetModel model)
    {
        model.DigitSizePercent = _shared.DigitSizePercent;
        model.DigitStyleId = _shared.DigitStyleId;
        model.DigitColorHex = _shared.DigitColorHex;
        model.ShowsSample = _layoutPreview;
        model.IsVisible = _layoutPreview || _bossFight || Skills.FirstOrDefault(s => s.Id == skillId) is not { BossFightsOnly: true };
    }

    private void ApplyAll()
    {
        foreach (var (skillId, model) in _models)
        {
            Apply(skillId, model);
        }
    }

    public void SetLayoutPreview(bool on)
    {
        _layoutPreview = on;
        ApplyAll();
    }

    private void SetBossFight(bool inFight)
    {
        _bossFight = inFight;
        ApplyAll();
        EvaluateAll();
    }

    public void Start()
    {
        var context = _context ?? throw new InvalidOperationException("Initialize must be called before Start.");
        if (IsRunning)
        {
            return;
        }
        _running.Add(context.Events.Subscribe<ChargeCountRead>(OnCountRead));
        _running.Add(context.Events.Subscribe<ChargeIconSeen>(OnIconSeen));
        _running.Add(context.Events.Subscribe<BossFightStarted>(_ => SetBossFight(true)));
        _running.Add(context.Events.Subscribe<BossFightEnded>(_ => SetBossFight(false)));
    }

    public void Stop()
    {
        foreach (var item in _running)
        {
            item.Dispose();
        }
        _running.Clear();
        SetBossFight(false);
        foreach (var id in _shown.Keys.ToList())
        {
            Forget(id);
        }
        _buffBoxes.Clear();
        foreach (var model in _models.Values)
        {
            model.Count = null;
        }
    }

    public object? CreateWidget() => null;

    public object? CreateSettingsView() => new ChargeSettingsView(this, _context);

    /// <summary>Adds a skill on a quickslot; null when the list is full.</summary>
    public ChargeSkill? AddQuickslotSkill(QuickslotSlot slot, TemplateImageData? picture) =>
        Add(new ChargeSkill { Slot = slot, Picture = ChargePicture.From(picture) });

    /// <summary>Adds a buff, whose icon is then calibrated; null when the list is full.</summary>
    public ChargeSkill? AddBuff() => Add(new ChargeSkill { IsBuff = true });

    public void Remove(ChargeSkill skill)
    {
        if (!_own.Skills.Remove(skill))
        {
            return;
        }
        _models.Remove(skill.Id);
        _views.Remove(skill.Id);
        SkillsChanged();
    }

    public void SetEnabled(ChargeSkill skill, bool enabled)
    {
        ArgumentNullException.ThrowIfNull(skill);
        if (skill.Enabled != enabled)
        {
            skill.Enabled = enabled;
            SkillsChanged();
        }
    }

    public void Rename(ChargeSkill skill, string name)
    {
        ArgumentNullException.ThrowIfNull(skill);
        if (name.Trim() is { Length: > 0 } clean && clean != skill.Name)
        {
            skill.Name = clean;
            SkillsChanged();
        }
    }

    public void SetSlot(ChargeSkill skill, QuickslotSlot slot, TemplateImageData? picture)
    {
        ArgumentNullException.ThrowIfNull(skill);
        skill.Slot = slot;
        skill.Picture = ChargePicture.From(picture);
        skill.CleanPicture = null; // it was of the skill that was there before
        Model(skill.Id).Count = null;
        Model(skill.Id).Icon = IconOf(skill);
        SkillsChanged();
    }

    private ChargeSkill? Add(ChargeSkill skill)
    {
        if (_own.Skills.Count >= MaxSkills)
        {
            return null;
        }
        var number = _shared.NextNumber++;
        skill.Id = IconPrefix + number;
        skill.Name = $"{(skill.IsBuff ? "Buff" : "Skill")} {number}";
        _context?.Settings.Set(_shared);
        _own.Skills.Add(skill);
        SkillsChanged();
        return skill;
    }

    private void OnCountRead(ChargeCountRead evt)
    {
        if (Skills.FirstOrDefault(s => s.Id == evt.Id && s.IsWatched) is { } skill)
        {
            var model = Model(evt.Id);
            if (evt.NoNumber && !skill.NoNumberIsZero && model.Count is not null)
            {
                return; // couldn't be read: the last number stays
            }
            model.Count = evt.Count;
            Evaluate(skill);
        }
    }

    private TemplateImageData? IconOf(ChargeSkill skill)
    {
        // A cleaner icon boxed since it was last looked at is taken into the settings.
        if (_context?.TemplateImages.Get(skill.CleanIconId) is { } boxed
            && !(skill.CleanPicture?.Bgra.AsSpan().SequenceEqual(boxed.Bgra.Span) ?? false))
        {
            skill.CleanPicture = ChargePicture.From(boxed);
            OwnSection?.Set(_own);
        }
        return skill.CleanPicture?.ToImage()
            ?? (skill.IsBuff ? _context?.TemplateImages.Get(skill.Id) : skill.Picture?.ToImage());
    }

    private void RefreshIcons()
    {
        foreach (var skill in Skills)
        {
            Model(skill.Id).Icon = IconOf(skill);
        }
        Changed?.Invoke(this, EventArgs.Empty);
    }

    private ISettingsSection? OwnSection => _context is null ? null : _context.Character?.Settings ?? _context.Settings;

    private void Load()
    {
        _characterId = _context!.Character?.Id;
        _shared = _context.Settings.Get<ChargeSharedSettings>();
        _own = OwnSection!.Get<ChargeCharacterSettings>();
        _own.Skills ??= [];
        WatchAlerts();
    }

    private void SkillsChanged()
    {
        OwnSection?.Set(_own);
        WatchAlerts();
        EvaluateAll();
        Saved?.Invoke(this, EventArgs.Empty);
        ChargeWatchesChanged?.Invoke(this, EventArgs.Empty);
        WidgetsChanged?.Invoke(this, EventArgs.Empty);
        Changed?.Invoke(this, EventArgs.Empty);
    }

    private void OnCharacterChanged(object? sender, EventArgs e)
    {
        if (_context?.Character?.Id is { } id && id == _characterId)
        {
            Changed?.Invoke(this, EventArgs.Empty); // renamed: the page names the character
            return;
        }
        foreach (var shown in _shown.Keys.ToList())
        {
            Forget(shown);
        }
        _buffBoxes.Clear();
        Load();
        foreach (var model in _models.Values)
        {
            model.Count = null;
        }
        RefreshIcons();
        ChargeWatchesChanged?.Invoke(this, EventArgs.Empty);
        WidgetsChanged?.Invoke(this, EventArgs.Empty);
        Changed?.Invoke(this, EventArgs.Empty);
    }
}
