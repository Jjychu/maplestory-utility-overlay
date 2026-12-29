using System.Text.Json;
using System.Text.Json.Serialization;
using MapleOverlay.Features.DamageGraph.Graph;

namespace MapleOverlay.Features.DamageGraph;

/// <summary>What the Damage Graph module saves in its settings section.</summary>
public sealed class DamageGraphSettings
{
    /// <summary>How the graph window was last set.</summary>
    public GraphOptions Graph { get; set; } = new();

    /// <summary>What else is saved in the section, kept as it is when the graph's options are saved.</summary>
    [JsonExtensionData]
    public Dictionary<string, JsonElement>? Others { get; set; }
}
