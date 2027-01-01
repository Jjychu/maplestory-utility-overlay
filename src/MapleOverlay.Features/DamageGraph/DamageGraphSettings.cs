using System.Text.Json;
using System.Text.Json.Serialization;
using MapleOverlay.Features.DamageGraph.Graph;

namespace MapleOverlay.Features.DamageGraph;

/// <summary>What the Damage Graph module saves in its settings section.</summary>
public sealed class DamageGraphSettings
{
    /// <summary>How the graph window was last set.</summary>
    public GraphOptions Graph { get; set; } = new();

    /// <summary>Whether a picture of the game is kept with each boss fight, taken as it starts.</summary>
    public bool PictureAtStart { get; set; } = true;

    public const int MaxShortestSeconds = 600, DefaultShortestSeconds = 60;

    /// <summary>Whether a log started by hand is saved however short it is.</summary>
    public bool ByHandIgnoresShortest { get; set; }

    /// <summary>Whether a banner says that a fight is being recorded, as it starts.</summary>
    [JsonPropertyName("recordingBanner")] // "bannerAtStart" was off until the player turned it on
    public bool BannerAtStart { get; set; } = true;

    /// <summary>Whether a banner says that a fight was saved.</summary>
    public bool BannerWhenSaved { get; set; } = true;

    public const int MaxRemindAfterSeconds = 600, DefaultRemindAfterSeconds = 30;

    /// <summary>After how many seconds with nothing going on a banner says that it is still recording; 0 for never.</summary>
    public int RemindAfterSeconds { get; set; } = DefaultRemindAfterSeconds;

    /// <summary>Whether a banner says to start Battle Analysis again after a transition.</summary>
    public bool RemindAfterTransition { get; set; }

    /// <summary>Whether a banner says once, at the start of a log, that the boss's HP % is covered.</summary>
    public bool BannerWhenHpCovered { get; set; } = true;

    public const int MinLogEndSeconds = 0, MaxLogEndSeconds = 60, DefaultLogEndSeconds = 60;

    /// <summary>A recorded boss fight whose boss is gone ends once its HP has been off the screen this long with Battle Analysis missing or standing still, whatever the app's own wait is.</summary>
    public int LogEndSeconds { get; set; } = DefaultLogEndSeconds;

    public const int MaxTemporaryToKeep = 200, DefaultTemporaryToKeep = 10;

    /// <summary>How many boss fights recorded by themselves are kept.</summary>
    public int TemporaryToKeep { get; set; } = DefaultTemporaryToKeep;

    /// <summary>Whether a boss fight is recorded by itself, as its bar shows.</summary>
    public bool RecordBossFights { get; set; }

    /// <summary>Whether a "REC" label shows over the game while recording.</summary>
    public bool RecordingLabel { get; set; } = true;

    /// <summary>Whether a recording begins as Battle Analysis moves on, with a boss or without.</summary>
    public bool RecordAnalysis { get; set; } = true;

    /// <summary>The Windows virtual-key code of the key that starts and stops a recording by hand; 0 for none.</summary>
    public int RecordKey { get; set; }

    public System.Windows.Input.ModifierKeys RecordModifiers { get; set; }

    /// <summary>A fight or run shorter than this isn't saved.</summary>
    public int ShortestSeconds { get; set; } = DefaultShortestSeconds;

    /// <summary>The lists on the page that are unfolded.</summary>
    public HashSet<string> OpenLists { get; set; } = [RecordedListCard.Skills, RecordedListCard.Buffs];

    /// <summary>What else is saved in the section, kept as it is when the graph's options are saved.</summary>
    [JsonExtensionData]
    public Dictionary<string, JsonElement>? Others { get; set; }
}
