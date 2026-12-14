using System.Text.Json.Nodes;
using MapleOverlay.Core.Alerts;
using MapleOverlay.Core.Settings;

namespace MapleOverlay.App.Alerts;

/// <summary>
/// Saved volumes used to be the amplitude itself and are now a position on <see cref="SoundDefaults.AmplitudeOf"/>.
/// Once, each is moved to the position that sounds the same, except that one at or below the old default (70%) ends
/// no higher than the new default: its owner had not asked for anything louder than the default. Run after
/// <see cref="SoundMigration"/>.
/// </summary>
internal static class VolumeCurveMigration
{
    public const string SectionKey = "volume-curve-migration";

    private const double OldDefault = 0.7;

    /// <param name="sections">Every section that holds sounds.</param>
    public static void Run(ISettingsStore store, IEnumerable<ISettingsSection> sections)
    {
        ArgumentNullException.ThrowIfNull(store);
        ArgumentNullException.ThrowIfNull(sections);
        var marker = store.Global(SectionKey);
        if (marker.Get<SoundMigration.Marker>().Done)
        {
            return;
        }
        foreach (var section in sections)
        {
            var data = section.Get<Dictionary<string, JsonNode?>>();
            var changed = false;
            foreach (var node in data.Values)
            {
                changed |= Move(node);
            }
            // The Fatal tracker's volume is at the top of its section.
            if (data.TryGetValue("soundVolume", out var own) && Convert(own) is { } moved)
            {
                data["soundVolume"] = moved;
                changed = true;
            }
            if (changed)
            {
                section.Set(data);
            }
        }
        marker.Set(new SoundMigration.Marker { Done = true });
    }

    // Skills and summons sit in lists, also inside their presets.
    private static bool Move(JsonNode? node)
    {
        var changed = false;
        if (node is JsonArray list)
        {
            foreach (var item in list)
            {
                changed |= Move(item);
            }
        }
        else if (node is JsonObject values)
        {
            if (values.TryGetPropertyValue("soundVolume", out var volume) && Convert(volume) is { } moved)
            {
                values["soundVolume"] = moved;
                changed = true;
            }
            foreach (var child in values.Select(p => p.Value).Where(v => v is JsonArray or JsonObject).ToList())
            {
                changed |= Move(child);
            }
        }
        return changed;
    }

    /// <summary>The new position for a saved volume, or null if it stays as it is.</summary>
    private static double? Convert(JsonNode? node)
    {
        if (node is not JsonValue value || !value.TryGetValue<double>(out var old))
        {
            return null;
        }
        var position = Math.Round(SoundDefaults.VolumeOf(old), 2);
        // The volume slider can save 70% as 0.7000000000000001.
        if (old < OldDefault + 0.001)
        {
            position = Math.Min(position, SoundDefaults.Volume);
        }
        return position == old ? null : position;
    }
}
