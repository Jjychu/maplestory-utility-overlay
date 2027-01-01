using System.ComponentModel;

namespace MapleOverlay.Core.Alerts;

/// <summary>Something that keeps its own alert sound; raises a change for each property.</summary>
public interface ISoundChoice : INotifyPropertyChanged
{
    /// <summary>A .wav or .mp3 file, or null for the built-in sound.</summary>
    string? SoundPath { get; set; }

    /// <summary>0 (silent) to 1.</summary>
    double SoundVolume { get; set; }

    /// <summary>The sound is a countdown tick: its play button plays the built-in tick, not the built-in alert sound.</summary>
    bool IsTick => false;
}

/// <summary>A sound that can be switched off on its own (the countdown tick): its line has a box for that.</summary>
public interface ISwitchedSoundChoice : ISoundChoice
{
    /// <summary>Null where several are edited together and differ.</summary>
    bool? On { get; set; }

    /// <summary>What the box does.</summary>
    string SwitchToolTip => "Play a sound at each second of the countdown";
}

/// <summary>Something that keeps its own glow colour; raises a change for it.</summary>
public interface IGlowColorChoice : INotifyPropertyChanged
{
    /// <summary><c>#RRGGBB</c>.</summary>
    string GlowColor { get; set; }
}

/// <summary>The colours last picked in the colour picker; raises a change for <see cref="RecentColors"/>.</summary>
public interface IRecentColors : INotifyPropertyChanged
{
    /// <summary>Newest first.</summary>
    List<string> RecentColors { get; }

    void RememberColor(string color);
}
