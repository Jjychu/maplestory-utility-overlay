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

    /// <summary>The lists on the page that are unfolded.</summary>
    public HashSet<string> OpenLists { get; set; } = [RecordedListCard.Skills, RecordedListCard.Buffs];

    /// <summary>What else is saved in the section, kept as it is when the graph's options are saved.</summary>
    [JsonExtensionData]
    public Dictionary<string, JsonElement>? Others { get; set; }
}
