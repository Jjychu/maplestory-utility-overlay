using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Text.Json.Serialization;
using MapleOverlay.Core.Alerts;
using MapleOverlay.Features.Common;

namespace MapleOverlay.Features.Fatal;

/// <summary>When the Fatal widget is on screen.</summary>
public enum FatalDisplayMode
{
    /// <summary>Always, until the module is turned off. Before the first trigger and after the countdown ran out it shows the dark icon without digits.</summary>
    AlwaysOn,

    /// <summary>Only while a boss fight is in progress (told by the boss HP bar detector).</summary>
    BossFightsOnly,

    /// <summary>Hide once Fatal stops triggering (the countdown ran out and no new trigger came within the grace period).</summary>
    HideWhenStopped,
}

/// <summary>A choice for the settings view.</summary>
public sealed record FatalDisplayModeOption(FatalDisplayMode Mode, string Label, string? ToolTip = null);

/// <summary>
/// The Fatal tracker's settings. The settings view binds to it, the module reacts to changes and saves them
/// to its settings section (the "fatal" section of the settings file).
/// </summary>
public sealed class FatalSettings : INotifyPropertyChanged, IRecentColors
{
    private const int MaxRecentColors = 3;
    public const double MinIconSize = 24;
    public const double MaxIconSize = 128;
    public const double DefaultIconSize = 48;

    /// <summary>Lead alerts: whole seconds before 0, from <see cref="MinLeadSeconds"/> to <see cref="MaxLeadSeconds"/>.</summary>
    public const int MinLeadSeconds = 1;
    public const int MaxLeadSeconds = 29;

    /// <summary>Countdown digit height as a percentage of the icon height (the digits' overall height, outline included).</summary>
    public const int MinDigitSizePercent = 20;
    public const int MaxDigitSizePercent = 70;
    public const int DefaultDigitSizePercent = 45;

    private int _digitSizePercent = DefaultDigitSizePercent;
    private double _iconSize = DefaultIconSize;
    private string _digitStyleId = DigitStyle.Classic.Id;
    private string _digitColorHex = DigitColor.Gold.Hex;
    private bool? _playSound;
    private bool _playSoundAtZero;
    private string? _soundPath;
    private double _soundVolume = SoundDefaults.Volume;
    private FatalDisplayMode _displayMode = FatalDisplayMode.AlwaysOn;
    private readonly ObservableCollection<int> _leadAlertSeconds = [];
    private bool _replacingLeads;
    private List<string> _recentColors = [];

    public FatalSettings()
    {
        Watch(_leadAlertSeconds);
    }

    /// <summary>The choices for <see cref="DisplayMode"/>, as the settings view lists them.</summary>
    public static IReadOnlyList<FatalDisplayModeOption> DisplayModeOptions { get; } =
    [
        new(FatalDisplayMode.AlwaysOn, "Always"),
        new(FatalDisplayMode.HideWhenStopped, "While active"),
        new(FatalDisplayMode.BossFightsOnly, "Boss Fights",
            "Only while a boss HP bar is on screen. How long after the bar goes the fight ends: App > Boss fights."),
    ];

    public event PropertyChangedEventHandler? PropertyChanged;

    /// <summary>
    /// The widget's own width and height in device-independent pixels, clamped to [<see cref="MinIconSize"/>,
    /// <see cref="MaxIconSize"/>]. There is no control for it any more: the player resizes the widget in
    /// edit-layout mode, which scales it from this size. Old files keep their value, so an existing
    /// player's widget keeps its size.
    /// </summary>
    public double IconSize
    {
        get => _iconSize;
        set => Set(ref _iconSize, double.IsNaN(value) ? DefaultIconSize : Math.Clamp(value, MinIconSize, MaxIconSize));
    }

    /// <summary>
    /// How big the countdown digits are, as a percentage of the icon's height, from <see cref="MinDigitSizePercent"/>
    /// to <see cref="MaxDigitSizePercent"/>. Files saved before this setting existed load with <see cref="DefaultDigitSizePercent"/>.
    /// </summary>
    public int DigitSizePercent
    {
        get => _digitSizePercent;
        set => Set(ref _digitSizePercent, Math.Clamp(value, MinDigitSizePercent, MaxDigitSizePercent));
    }

    /// <summary>The shape of the countdown digits, a <see cref="DigitStyle"/> id; unknown values load as the default.</summary>
    public string DigitStyleId
    {
        get => _digitStyleId;
        set => Set(ref _digitStyleId, DigitStyle.Find(value).Id);
    }

    /// <summary>The colour of the countdown digits, <c>#RRGGBB</c>; anything else loads as the default.</summary>
    public string DigitColorHex
    {
        get => _digitColorHex;
        set => Set(ref _digitColorHex, DigitColor.Find(value).Hex);
    }

    /// <summary>The digit colours last picked in the colour picker, newest first.</summary>
    public List<string> RecentColors
    {
        get => _recentColors;
        set
        {
            _recentColors = [.. (value ?? []).Where(c => AlertColor.TryParse(c, out _)).Distinct().Take(MaxRecentColors)];
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(RecentColors)));
        }
    }

    public void RememberColor(string color)
    {
        if (AlertColor.TryParse(color, out var parsed))
        {
            RecentColors = [parsed.ToHex(), .. _recentColors];
        }
    }

    /// <summary><see cref="DigitColorHex"/> as the colour controls take it.</summary>
    [JsonIgnore]
    public IGlowColorChoice DigitColorChoice => new ColorChoice(this);

    private sealed class ColorChoice(FatalSettings settings) : IGlowColorChoice
    {
        private PropertyChangedEventHandler? _changed;

        // Subscribed to the settings only while someone listens here.
        public event PropertyChangedEventHandler? PropertyChanged
        {
            add
            {
                if (_changed is null)
                {
                    settings.PropertyChanged += Forward;
                }
                _changed += value;
            }
            remove
            {
                _changed -= value;
                if (_changed is null)
                {
                    settings.PropertyChanged -= Forward;
                }
            }
        }

        public string GlowColor
        {
            get => settings.DigitColorHex;
            set => settings.DigitColorHex = value;
        }

        private void Forward(object? sender, PropertyChangedEventArgs e)
        {
            if (e.PropertyName == nameof(DigitColorHex))
            {
                _changed?.Invoke(this, new PropertyChangedEventArgs(nameof(IGlowColorChoice.GlowColor)));
            }
        }
    }

    /// <summary>A .wav or .mp3 for the Fatal tracker; null plays the built-in sound.</summary>
    public string? SoundPath
    {
        get => _soundPath;
        set => Set(ref _soundPath, string.IsNullOrWhiteSpace(value) ? null : value.Trim());
    }

    /// <summary>The Fatal tracker's volume, 0 to 1.</summary>
    public double SoundVolume
    {
        get => _soundVolume;
        set => Set(ref _soundVolume, SoundDefaults.Clamp(value));
    }

    /// <summary>
    /// The sound's switch. Off keeps the chosen times. Files saved before the switch existed load with it on if any
    /// time was chosen.
    /// </summary>
    public bool PlaySound
    {
        get => _playSound ?? (PlaySoundAtZero || LeadAlertSeconds.Count > 0);
        set
        {
            var was = PlaySound;
            _playSound = value;
            if (was != value)
            {
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(PlaySound)));
            }
        }
    }

    /// <summary>Play the sound when the countdown reaches zero.</summary>
    public bool PlaySoundAtZero
    {
        get => _playSoundAtZero;
        set => Set(ref _playSoundAtZero, value);
    }

    /// <summary>When to show the icon. Files saved before this setting existed load with the default, <see cref="FatalDisplayMode.AlwaysOn"/>.</summary>
    [JsonConverter(typeof(LenientEnumConverter<FatalDisplayMode>))]
    public FatalDisplayMode DisplayMode
    {
        get => _displayMode;
        set => Set(ref _displayMode, Enum.IsDefined(value) ? value : FatalDisplayMode.AlwaysOn);
    }

    /// <summary>
    /// Lead alerts: play the alert sound this many whole seconds (1-29) before the countdown reaches 0.
    /// Kept distinct, in range and sorted from the longest lead to the shortest; the old files have none.
    /// </summary>
    public ObservableCollection<int> LeadAlertSeconds
    {
        get => _leadAlertSeconds;
        set
        {
            var cleaned = Normalize(value ?? []);
            if (cleaned.SequenceEqual(_leadAlertSeconds))
            {
                return;
            }
            ReplaceLeads(cleaned);
        }
    }

    /// <summary>Adds a lead alert (rounded and clamped into 1-29). Returns false if that lead is already in the list.</summary>
    public bool AddLeadAlert(int seconds)
    {
        seconds = Math.Clamp(seconds, MinLeadSeconds, MaxLeadSeconds);
        if (_leadAlertSeconds.Contains(seconds))
        {
            return false;
        }
        ReplaceLeads(Normalize(_leadAlertSeconds.Append(seconds)));
        return true;
    }

    /// <summary>Removes a lead alert. Returns false if it wasn't in the list.</summary>
    public bool RemoveLeadAlert(int seconds)
    {
        if (!_leadAlertSeconds.Contains(seconds))
        {
            return false;
        }
        ReplaceLeads(_leadAlertSeconds.Where(s => s != seconds).ToList());
        return true;
    }

    /// <summary>Copies every setting from <paramref name="other"/>, raising change notifications for those that differ.</summary>
    public void CopyFrom(FatalSettings other)
    {
        ArgumentNullException.ThrowIfNull(other);
        IconSize = other.IconSize;
        DigitSizePercent = other.DigitSizePercent;
        DigitStyleId = other.DigitStyleId;
        DigitColorHex = other.DigitColorHex;
        RecentColors = [.. other.RecentColors];
        PlaySoundAtZero = other.PlaySoundAtZero;
        SoundPath = other.SoundPath;
        SoundVolume = other.SoundVolume;
        DisplayMode = other.DisplayMode;
        LeadAlertSeconds = new ObservableCollection<int>(other.LeadAlertSeconds);
        // The switch as stored, so one never touched keeps following the chosen times.
        var was = PlaySound;
        _playSound = other._playSound;
        if (was != PlaySound)
        {
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(PlaySound)));
        }
    }

    /// <summary>True if every setting the page can change is the same.</summary>
    public bool SameAs(FatalSettings other)
    {
        ArgumentNullException.ThrowIfNull(other);
        return DigitSizePercent == other.DigitSizePercent && DigitStyleId == other.DigitStyleId
            && DigitColorHex == other.DigitColorHex && PlaySound == other.PlaySound
            && PlaySoundAtZero == other.PlaySoundAtZero && SoundPath == other.SoundPath && SoundVolume == other.SoundVolume
            && DisplayMode == other.DisplayMode && LeadAlertSeconds.SequenceEqual(other.LeadAlertSeconds);
    }

    private static List<int> Normalize(IEnumerable<int> seconds) =>
        seconds.Where(s => s is >= MinLeadSeconds and <= MaxLeadSeconds).Distinct().OrderByDescending(s => s).ToList();

    // The list instance stays the same (the settings view binds to it); only its content changes.
    private void ReplaceLeads(List<int> cleaned)
    {
        _replacingLeads = true;
        try
        {
            _leadAlertSeconds.Clear();
            foreach (var seconds in cleaned)
            {
                _leadAlertSeconds.Add(seconds);
            }
        }
        finally
        {
            _replacingLeads = false;
        }
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(LeadAlertSeconds)));
    }

    private void Watch(ObservableCollection<int> list) =>
        list.CollectionChanged += (_, _) =>
        {
            if (!_replacingLeads)
            {
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(LeadAlertSeconds)));
            }
        };

    private void Set<T>(ref T field, T value, [CallerMemberName] string? name = null)
    {
        if (EqualityComparer<T>.Default.Equals(field, value))
        {
            return;
        }
        field = value;
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
    }
}
