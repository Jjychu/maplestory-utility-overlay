using System.ComponentModel;
using MapleOverlay.Core.Alerts;

namespace MapleOverlay.Features.SkillNotifier;

/// <summary>
/// Several skills edited together: what the skill page shows in place of one skill, with the same names. It keeps nothing
/// itself. A setting reads as the first skill's, or null for a switch that differs (<see cref="IsMixed"/>), and a change is
/// written to every skill, only that one setting. Dispose it when another selection is shown.
/// </summary>
internal sealed class SkillGroup : ISoundChoice, IGlowColorChoice, IGlowPreviewChoice, IMixedValues, IDisposable
{
    private static readonly Dictionary<string, Func<WatchedSkill, object?>> Readers = new(StringComparer.Ordinal)
    {
        [nameof(Enabled)] = s => s.Enabled,
        [nameof(ShowBanner)] = s => s.ShowBanner,
        [nameof(PlaySound)] = s => s.PlaySound,
        [nameof(SoundPath)] = s => s.SoundPath,
        [nameof(SoundVolume)] = s => s.SoundVolume,
        [nameof(Glow)] = s => s.Glow,
        [nameof(GlowColor)] = s => s.GlowColor,
        [nameof(GlowStyleChoice)] = s => s.GlowStyleChoice,
        [nameof(GlowMilliseconds)] = s => s.GlowMilliseconds,
        [nameof(GlowIntensity)] = s => s.GlowIntensity,
        [nameof(GlowStopFadeMilliseconds)] = s => s.GlowStopFadeMilliseconds,
        [nameof(GlowSpeedPercent)] = s => s.GlowSpeedPercent,
        [nameof(GlowPlayOnce)] = s => s.GlowPlayOnce,
        [nameof(GlowOnSkipOnly)] = s => s.GlowOnSkipOnly,
        [nameof(ResetsMidCooldown)] = s => s.ResetsMidCooldown,
        [nameof(BorderGlow)] = s => s.BorderGlow,
        [nameof(BorderOnSkipOnly)] = s => s.BorderOnSkipOnly,
        [nameof(BorderInBurst)] = s => s.BorderInBurst,
        [nameof(BorderInMiniBurst)] = s => s.BorderInMiniBurst,
    };

    public SkillGroup(IReadOnlyList<WatchedSkill> skills)
    {
        ArgumentNullException.ThrowIfNull(skills);
        ArgumentOutOfRangeException.ThrowIfZero(skills.Count);
        Skills = [.. skills];
        ScreenGlow = new ScreenGlowGroup([.. Skills.Select(s => s.BorderGlowOptions)]);
        foreach (var skill in Skills)
        {
            skill.PropertyChanged += OnSkillChanged;
        }
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    /// <summary>Something changed, and everything bound to it has been told.</summary>
    public event EventHandler? Changed;

    public IReadOnlyList<WatchedSkill> Skills { get; }

    /// <summary>A change is part way through: some skills have it, the others not yet.</summary>
    public bool Writing { get; private set; }

    /// <summary>Their screen effects, layer by layer.</summary>
    public ScreenGlowGroup ScreenGlow { get; }

    public string Name => $"{Skills.Count} Skills Selected";

    public bool? Enabled { get => Same(s => s.Enabled); set => Write(value, (s, on) => s.Enabled = on); }

    public bool? ShowBanner { get => Same(s => s.ShowBanner); set => Write(value, (s, on) => s.ShowBanner = on); }

    public bool? PlaySound { get => Same(s => s.PlaySound); set => Write(value, (s, on) => s.PlaySound = on); }

    public string? SoundPath { get => First.SoundPath; set => Edit(s => s.SoundPath = value); }

    public double SoundVolume { get => First.SoundVolume; set => Edit(s => s.SoundVolume = value); }

    public bool? Glow { get => Same(s => s.Glow); set => Write(value, (s, on) => s.Glow = on); }

    public string GlowColor { get => First.GlowColor; set => Edit(s => s.GlowColor = value); }

    public GlowStyle? GlowStyle => First.GlowStyle;

    /// <summary>Null, so that nothing is selected, while the styles differ.</summary>
    public string? GlowStyleChoice
    {
        get => IsMixed(nameof(GlowStyleChoice)) ? null : First.GlowStyleChoice;
        set
        {
            if (value is not null)
            {
                Edit(s => s.GlowStyleChoice = value);
            }
        }
    }

    public int GlowMilliseconds { get => First.GlowMilliseconds; set => Edit(s => s.GlowMilliseconds = value); }

    public double GlowIntensity { get => First.GlowIntensity; set => Edit(s => s.GlowIntensity = value); }

    public int GlowStopFadeMilliseconds { get => First.GlowStopFadeMilliseconds; set => Edit(s => s.GlowStopFadeMilliseconds = value); }

    public int GlowSpeedPercent { get => First.GlowSpeedPercent; set => Edit(s => s.GlowSpeedPercent = value); }

    public bool? GlowPlayOnce { get => Same(s => s.GlowPlayOnce); set => Write(value, (s, on) => s.GlowPlayOnce = on); }

    /// <summary>At least one of them has a style that can play once.</summary>
    public bool OffersGlowPlayOnce => Skills.Any(s => s.OffersGlowPlayOnce);

    public bool? GlowOnSkipOnly { get => Same(s => s.GlowOnSkipOnly); set => Write(value, (s, on) => s.GlowOnSkipOnly = on); }

    public bool? ResetsMidCooldown { get => Same(s => s.ResetsMidCooldown); set => Write(value, (s, on) => s.ResetsMidCooldown = on); }

    public bool? BorderGlow { get => Same(s => s.BorderGlow); set => Write(value, (s, on) => s.BorderGlow = on); }

    public bool? BorderOnSkipOnly { get => Same(s => s.BorderOnSkipOnly); set => Write(value, (s, on) => s.BorderOnSkipOnly = on); }

    public bool? BorderInBurst { get => Same(s => s.BorderInBurst); set => Write(value, (s, on) => s.BorderInBurst = on); }

    public bool? BorderInMiniBurst { get => Same(s => s.BorderInMiniBurst); set => Write(value, (s, on) => s.BorderInMiniBurst = on); }

    /// <summary>Only Burst and Mini burst have one, and they can't be selected with skills.</summary>
    public WatchedSkill? EarlyLook => null;

    private WatchedSkill First => Skills[0];

    public bool IsMixed(string property) => Readers.TryGetValue(property, out var read) && Skills.Select(read).Distinct().Skip(1).Any();

    /// <summary>Changes every skill, and tells of it once.</summary>
    public void Edit(Action<WatchedSkill> change)
    {
        ArgumentNullException.ThrowIfNull(change);
        Writing = true;
        try
        {
            ChangesTogether.Make(() =>
            {
                foreach (var skill in Skills)
                {
                    change(skill);
                }
            });
        }
        finally
        {
            Writing = false;
        }
        Tell();
    }

    public void Dispose()
    {
        ScreenGlow.Dispose();
        foreach (var skill in Skills)
        {
            skill.PropertyChanged -= OnSkillChanged;
        }
    }

    private void Write(bool? value, Action<WatchedSkill, bool> write)
    {
        if (value is { } on)
        {
            Edit(s => write(s, on));
        }
    }

    private bool? Same(Func<WatchedSkill, bool> read) => Skills.All(s => read(s) == read(First)) ? read(First) : null;

    private void OnSkillChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (!Writing && e.PropertyName is { } name && (name == nameof(GlowStyle) || Readers.ContainsKey(name)))
        {
            Tell();
        }
    }

    private void Tell()
    {
        foreach (var name in Readers.Keys.Append(nameof(GlowStyle)).Append(nameof(OffersGlowPlayOnce)))
        {
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
        }
        Changed?.Invoke(this, EventArgs.Empty);
    }
}
