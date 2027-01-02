using System.ComponentModel;
using MapleOverlay.Core.Alerts;

namespace MapleOverlay.Features.Summons;

/// <summary>
/// Several summons edited together: what the page shows in place of one summon, with the same names. It keeps nothing
/// itself. A setting reads as the first summon's, or null for a switch that differs (<see cref="IsMixed"/>), and a change is
/// written to every summon, only that one setting. Dispose it when another selection is shown.
/// </summary>
internal sealed class SummonGroup : ISoundChoice, IGlowColorChoice, IMixedValues, IDisposable
{
    private static readonly Dictionary<string, Func<Summon, object?>> Readers = new(StringComparer.Ordinal)
    {
        [nameof(Enabled)] = s => s.Enabled,
        [nameof(ShowBanner)] = s => s.ShowBanner,
        [nameof(PlaySound)] = s => s.PlaySound,
        [nameof(SoundPath)] = s => s.SoundPath,
        [nameof(SoundVolume)] = s => s.SoundVolume,
        [nameof(CountdownSeconds)] = s => s.CountdownSeconds,
        [nameof(TickSound)] = s => s.TickSound,
        [nameof(OnlyInBossFights)] = s => s.OnlyInBossFights,
        [nameof(EndsWithIcon)] = s => s.EndsWithIcon,
        [nameof(RepeatUntilRecast)] = s => s.RepeatUntilRecast,
        [nameof(RepeatSeconds)] = s => s.RepeatSeconds,
        [nameof(Glow)] = s => s.Glow,
        [nameof(GlowColor)] = s => s.GlowColor,
        [nameof(GlowStyleChoice)] = s => s.GlowStyleChoice,
        [nameof(GlowSpeedPercent)] = s => s.GlowSpeedPercent,
        [nameof(GlowPlayOnce)] = s => s.GlowPlayOnce,
        [nameof(GlowIntensity)] = s => s.GlowIntensity,
        [nameof(GlowSeconds)] = s => s.GlowSeconds,
        [nameof(GlowStopFadeMilliseconds)] = s => s.GlowStopFadeMilliseconds,
        [nameof(GlowWhenReady)] = s => s.GlowWhenReady,
        [nameof(BorderGlow)] = s => s.BorderGlow,
    };

    // Shown by the page itself, not by a binding.
    private static readonly string[] AlsoShown =
        [nameof(Summon.WarnSeconds), nameof(Summon.ExtraWarnings), nameof(Summon.BannerOff), nameof(Summon.SoundOff), nameof(Summon.Slot)];

    private readonly IReadOnlyList<Summon> _added;

    public SummonGroup(IReadOnlyList<Summon> summons)
    {
        ArgumentNullException.ThrowIfNull(summons);
        ArgumentOutOfRangeException.ThrowIfZero(summons.Count);
        Summons = [.. summons];
        _added = [.. Summons.Where(s => s.IsClassSummon)];
        ScreenGlow = new ScreenGlowGroup([.. Summons.Select(s => s.BorderGlowOptions)]);
        TickSoundOptions = new TickChoice(this);
        foreach (var summon in Summons)
        {
            summon.PropertyChanged += OnSummonChanged;
        }
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    /// <summary>Something changed, and everything bound to it has been told.</summary>
    public event EventHandler? Changed;

    public IReadOnlyList<Summon> Summons { get; }

    /// <summary>A change is part way through: some summons have it, the others not yet.</summary>
    public bool Writing { get; private set; }

    /// <summary>Their screen effects, layer by layer.</summary>
    public ScreenGlowGroup ScreenGlow { get; }

    public ISwitchedSoundChoice TickSoundOptions { get; }

    public string Name => $"{Summons.Count} Summons Selected";

    /// <summary>Some are summons the player added, which alone can be deleted and have <see cref="OnlyInBossFights"/>.</summary>
    public bool IsClassSummon => _added.Count > 0;

    public int Added => _added.Count;

    public bool? Enabled { get => Same(s => s.Enabled); set => Write(value, (s, on) => s.Enabled = on); }

    public bool? ShowBanner { get => Same(s => s.ShowBanner); set => Write(value, (s, on) => s.ShowBanner = on); }

    public bool? PlaySound { get => Same(s => s.PlaySound); set => Write(value, (s, on) => s.PlaySound = on); }

    public string? SoundPath { get => First.SoundPath; set => Edit(s => s.SoundPath = value); }

    public double SoundVolume { get => First.SoundVolume; set => Edit(s => s.SoundVolume = value); }

    public int CountdownSeconds { get => First.CountdownSeconds; set => Edit(s => s.CountdownSeconds = value); }

    public bool? TickSound { get => Same(s => s.TickSound); set => Write(value, (s, on) => s.TickSound = on); }

    /// <summary>Of the added summons only: the others are for mobbing and have no such setting.</summary>
    public bool? OnlyInBossFights
    {
        get => !IsClassSummon ? false : IsMixed(nameof(OnlyInBossFights)) ? null : _added[0].OnlyInBossFights;
        set => Write(value, (s, on) =>
        {
            if (s.IsClassSummon)
            {
                s.OnlyInBossFights = on;
            }
        });
    }

    public bool? EndsWithIcon { get => Same(s => s.EndsWithIcon); set => Write(value, (s, on) => s.EndsWithIcon = on); }

    public bool? RepeatUntilRecast { get => Same(s => s.RepeatUntilRecast); set => Write(value, (s, on) => s.RepeatUntilRecast = on); }

    public int RepeatSeconds { get => First.RepeatSeconds; set => Edit(s => s.RepeatSeconds = value); }

    public bool? Glow { get => Same(s => s.Glow); set => Write(value, (s, on) => s.Glow = on); }

    public string GlowColor { get => First.GlowColor; set => Edit(s => s.GlowColor = value); }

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

    public int GlowSpeedPercent { get => First.GlowSpeedPercent; set => Edit(s => s.GlowSpeedPercent = value); }

    public bool? GlowPlayOnce { get => Same(s => s.GlowPlayOnce); set => Write(value, (s, on) => s.GlowPlayOnce = on); }

    /// <summary>At least one of them has a style that can play once.</summary>
    public bool OffersGlowPlayOnce => Summons.Any(s => s.OffersGlowPlayOnce);

    public double GlowIntensity { get => First.GlowIntensity; set => Edit(s => s.GlowIntensity = value); }

    public double GlowSeconds { get => First.GlowSeconds; set => Edit(s => s.GlowSeconds = value); }

    public int GlowStopFadeMilliseconds { get => First.GlowStopFadeMilliseconds; set => Edit(s => s.GlowStopFadeMilliseconds = value); }

    public bool? GlowWhenReady { get => Same(s => s.GlowWhenReady); set => Write(value, (s, on) => s.GlowWhenReady = on); }

    public bool? BorderGlow { get => Same(s => s.BorderGlow); set => Write(value, (s, on) => s.BorderGlow = on); }

    /// <summary>They warn at different times, or not each with the same banner and sound.</summary>
    public bool TimesDiffer => Summons.Any(s => !s.HasTimesOf(First));

    private Summon First => Summons[0];

    public bool IsMixed(string property) =>
        Readers.TryGetValue(property, out var read) && Differ(property == nameof(OnlyInBossFights) ? _added : Summons, read);

    /// <summary>Changes every summon, and tells of it once.</summary>
    public void Edit(Action<Summon> change)
    {
        ArgumentNullException.ThrowIfNull(change);
        Writing = true;
        try
        {
            ChangesTogether.Make(() =>
            {
                foreach (var summon in Summons)
                {
                    change(summon);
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
        foreach (var summon in Summons)
        {
            summon.PropertyChanged -= OnSummonChanged;
        }
    }

    private static bool Differ(IReadOnlyList<Summon> summons, Func<Summon, object?> read) => summons.Select(read).Distinct().Skip(1).Any();

    private void Write(bool? value, Action<Summon, bool> write)
    {
        if (value is { } on)
        {
            Edit(s => write(s, on));
        }
    }

    private bool? Same(Func<Summon, bool> read) => Summons.All(s => read(s) == read(First)) ? read(First) : null;

    private void OnSummonChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (!Writing && e.PropertyName is { } name
            && (Readers.ContainsKey(name) || AlsoShown.Contains(name) || name is nameof(Summon.TickSoundPath) or nameof(Summon.TickSoundVolume)))
        {
            Tell();
        }
    }

    private void Tell()
    {
        foreach (var name in Readers.Keys.Append(nameof(OffersGlowPlayOnce)))
        {
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
        }
        ((TickChoice)TickSoundOptions).Tell();
        Changed?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Their countdown sounds.</summary>
    private sealed class TickChoice(SummonGroup group) : ISwitchedSoundChoice, IMixedValues
    {
        public event PropertyChangedEventHandler? PropertyChanged;

        public bool IsTick => true;

        public bool? On { get => group.TickSound; set => group.TickSound = value; }

        public string? SoundPath { get => group.First.TickSoundPath; set => group.Edit(s => s.TickSoundPath = value); }

        public double SoundVolume { get => group.First.TickSoundVolume; set => group.Edit(s => s.TickSoundVolume = value); }

        public bool IsMixed(string property) => property switch
        {
            nameof(On) => Differ(group.Summons, s => s.TickSound),
            nameof(SoundPath) => Differ(group.Summons, s => s.TickSoundPath),
            nameof(SoundVolume) => Differ(group.Summons, s => s.TickSoundVolume),
            _ => false,
        };

        public void Tell()
        {
            foreach (var name in new[] { nameof(On), nameof(SoundPath), nameof(SoundVolume) })
            {
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
            }
        }
    }
}
