using System.IO;
using System.Text.Json;
using MapleOverlay.Core;
using MapleOverlay.Features.DamageGraph;
using MapleOverlay.Features.DamageGraph.Graph;
using MapleOverlay.TestSupport;

namespace MapleOverlay.App.Tests.DamageGraph;

/// <summary>
/// Opt-in: with MAPLEOVERLAY_RENDER_FIGHTS set to a folder of saved fights and MAPLEOVERLAY_RENDER_DIR to a folder for the
/// pictures, draws the graph window of each fight of a minute or more. A settings.json in the folder above gives names and
/// pictures. Everything is only read. Real fights stay outside the repository.
/// </summary>
public class SavedFightPictureTests
{
    [Fact]
    public void Saved_fights_are_drawn() => StaThread.Run(() =>
    {
        if (Environment.GetEnvironmentVariable("MAPLEOVERLAY_RENDER_FIGHTS") is not { Length: > 0 } folder)
        {
            return;
        }
        var store = new FightFileStore(folder);
        var items = new Dictionary<string, WatchedItem>(StringComparer.Ordinal);
        var settings = Path.Combine(folder, "..", "settings.json");
        if (File.Exists(settings))
        {
            using var json = JsonDocument.Parse(File.ReadAllBytes(settings));
            Collect(json.RootElement, items);
        }
        foreach (var name in store.List().Where(n => store.Load(n) is { Seconds: >= 60 }))
        {
            FightGraphWindowTests.Draw(store.Load(name)!, new GraphOptions(), new SkillLooks(null, items.GetValueOrDefault), "saved-" + name);
        }
    });

    // Every object with an id and a name, with the picture kept beside it.
    private static void Collect(JsonElement at, Dictionary<string, WatchedItem> into)
    {
        if (at.ValueKind == JsonValueKind.Array)
        {
            foreach (var item in at.EnumerateArray())
            {
                Collect(item, into);
            }
        }
        if (at.ValueKind != JsonValueKind.Object)
        {
            return;
        }
        var values = at.EnumerateObject().GroupBy(p => p.Name, StringComparer.OrdinalIgnoreCase).ToDictionary(g => g.Key, g => g.Last().Value, StringComparer.OrdinalIgnoreCase);
        if (Text("id") is { Length: > 0 } id && Text("name") is { Length: > 0 } name)
        {
            into.TryAdd(id, new WatchedItem(id, name, Picture: Picture("icon") ?? Picture("picture")));
        }
        foreach (var value in values.Values)
        {
            Collect(value, into);
        }

        string? Text(string key) => values.TryGetValue(key, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;

        TemplateImageData? Picture(string key) => values.TryGetValue(key, out var v) && v.ValueKind == JsonValueKind.Object
            ? v.Deserialize<RecordedPicture>(new JsonSerializerOptions { PropertyNameCaseInsensitive = true })?.ToImage() : null;
    }
}
