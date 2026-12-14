using System.Text.Json.Nodes;
using MapleOverlay.Core.Alerts;
using MapleOverlay.Core.Settings;

namespace MapleOverlay.App.Alerts;

/// <summary>
/// The default volume was lowered from 70%, but every skill, summon and the Fatal tracker saves its volume, so an
/// existing player would hear no difference. Once, every saved volume still at the old default is brought to the new
/// one; any other volume was chosen by the player and stays. Run after <see cref="SoundMigration"/>.
/// </summary>
internal static class QuieterSoundMigration
{
    public const string SectionKey = "quieter-sound-migration";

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
                changed |= Lower(node);
            }
            // The Fatal tracker's volume is at the top of its section.
            if (data.TryGetValue("soundVolume", out var own) && IsOldDefault(own))
            {
                data["soundVolume"] = SoundDefaults.Volume;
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
    private static bool Lower(JsonNode? node)
    {
        var changed = false;
        if (node is JsonArray list)
        {
            foreach (var item in list)
            {
                changed |= Lower(item);
            }
        }
        else if (node is JsonObject values)
        {
            if (values.TryGetPropertyValue("soundVolume", out var volume) && IsOldDefault(volume))
            {
                values["soundVolume"] = SoundDefaults.Volume;
                changed = true;
            }
            foreach (var child in values.Select(p => p.Value).Where(v => v is JsonArray or JsonObject).ToList())
            {
                changed |= Lower(child);
            }
        }
        return changed;
    }

    // The volume slider can save 70% as 0.7000000000000001.
    private static bool IsOldDefault(JsonNode? node) =>
        node is JsonValue value && value.TryGetValue<double>(out var volume) && Math.Abs(volume - OldDefault) < 0.001;
}
