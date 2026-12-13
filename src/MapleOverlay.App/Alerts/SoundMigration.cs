using System.Text.Json;
using System.Text.Json.Nodes;
using MapleOverlay.Core.Alerts;
using MapleOverlay.Core.Settings;

namespace MapleOverlay.App.Alerts;

/// <summary>
/// There used to be one sound and volume for everything, on the Alerts page. Each skill and the Fatal tracker now keeps
/// its own: the first time, they all get the old one. Run after the characters exist and before the modules start.
/// </summary>
internal static class SoundMigration
{
    public const string SectionKey = "sound-migration";

    /// <param name="skillSections">Where the skills are saved: one section per character.</param>
    public static void Run(ISettingsStore store, IEnumerable<ISettingsSection> skillSections, ISettingsSection fatal)
    {
        ArgumentNullException.ThrowIfNull(store);
        var marker = store.Global(SectionKey);
        if (marker.Get<Marker>().Done)
        {
            return;
        }
        var old = store.Global(AlertSettings.SectionKey).Get<AlertSettings>();
        foreach (var section in skillSections)
        {
            var data = section.Get<Dictionary<string, JsonElement>>();
            if (data.TryGetValue("skills", out var skills) && skills.ValueKind == JsonValueKind.Array
                && JsonNode.Parse(skills.GetRawText()) is JsonArray list)
            {
                foreach (var skill in list.OfType<JsonObject>())
                {
                    Copy(skill, old);
                }
                data["skills"] = JsonSerializer.SerializeToElement(list);
                section.Set(data);
            }
        }
        var values = fatal.Get<Dictionary<string, JsonElement>>();
        values["soundVolume"] = JsonSerializer.SerializeToElement(old.Volume);
        if (old.CustomSoundPath is { Length: > 0 } path)
        {
            values["soundPath"] = JsonSerializer.SerializeToElement(path);
        }
        // "Only during boss fights" can't be chosen until boss fights can be detected.
        if (values.TryGetValue("displayMode", out var mode)
            && mode.ToString() is var saved && (saved == "1" || string.Equals(saved, "BossFightsOnly", StringComparison.OrdinalIgnoreCase)))
        {
            values.Remove("displayMode");
        }
        fatal.Set(values);
        marker.Set(new Marker { Done = true });
    }

    private static void Copy(JsonObject skill, AlertSettings old)
    {
        skill["soundVolume"] = old.Volume;
        if (old.CustomSoundPath is { Length: > 0 } path)
        {
            skill["soundPath"] = path;
        }
    }

    public sealed class Marker
    {
        public bool Done { get; set; }
    }
}
