using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;
using MapleOverlay.Core;
using MapleOverlay.Features.DamageGraph;
using MapleOverlay.Features.DamageGraph.Graph;
using MapleOverlay.Features.DamageGraph.Stats;
using MapleOverlay.TestSupport;

namespace MapleOverlay.App.Tests.DamageGraph;

/// <summary>
/// Opt-in: with MAPLEOVERLAY_RENDER_FIGHTS set to a folder of saved fights and MAPLEOVERLAY_RENDER_DIR to a folder for the
/// pictures, draws the graph window and the stats of each fight of a minute or more. A settings.json in the folder above gives names,
/// pictures and, for the stats, what the player chose. Everything is only read. Real fights stay outside the repository.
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
        var looks = LooksBeside(folder);
        var options = OptionsBeside(folder); // the same for all, so that skills keep their colours
        options.ShowInWindow = false;
        foreach (var name in store.List().Where(n => store.Load(n) is { Seconds: >= 60 }))
        {
            FightGraphWindowTests.Draw(store.Load(name)!, options, looks, "saved-" + name);
            FightGraphWindowTests.DrawPanel(store.Load(name)!, options, looks, "show-" + name);
        }
    });

    [Fact]
    public void Stats_of_saved_fights_are_drawn() => StaThread.Run(() =>
    {
        if (Environment.GetEnvironmentVariable("MAPLEOVERLAY_RENDER_FIGHTS") is not { Length: > 0 } folder)
        {
            return;
        }
        var (store, looks) = (new FightFileStore(folder), LooksBeside(folder));
        foreach (var name in store.List().Where(n => store.Load(n) is { Seconds: >= 60 }))
        {
            foreach (var view in Enum.GetValues<SkillsView>())
            {
                var options = OptionsBeside(folder);
                options.StatsSkills = view;
                var panel = StatsPanelTests.Open(FightGraphWindowTests.StatsOf(store.Load(name)!, options, looks), looks);
                StatsPanelTests.Render(panel, $"skills-{name}-{view}", StatsPanel.Widest);
                panel.Alone = true;
                StatsPanelTests.Render(panel, $"skills-{name}-{view}-wide", 1040);
            }
            foreach (var what in new[] { "on", "off", "first" })
            {
                var options = OptionsBeside(folder);
                (options.StatsLeaveOut, options.StatsFirst) = (what != "off", what == "first");
                var panel = StatsPanelTests.Open(FightGraphWindowTests.StatsOf(store.Load(name)!, options, looks), looks);
                StatsPanelTests.Render(panel, $"stats-{name}-{what}", StatsPanel.Widest);
                panel.Alone = true;
                StatsPanelTests.Render(panel, $"stats-{name}-{what}-wide", 1040);
            }
        }
    });

    // As the player set the graph and the stats, such as what counts as a burst.
    private static GraphOptions OptionsBeside(string folder)
    {
        var settings = Path.Combine(folder, "..", "settings.json");
        if (!File.Exists(settings))
        {
            return new GraphOptions();
        }
        using var json = JsonDocument.Parse(File.ReadAllBytes(settings));
        return json.RootElement.TryGetProperty("modules", out var modules) && modules.TryGetProperty("damage-graph", out var module) && module.TryGetProperty("graph", out var graph)
            ? graph.Deserialize<GraphOptions>(new JsonSerializerOptions(JsonSerializerDefaults.Web) { Converters = { new JsonStringEnumConverter() } })! : new GraphOptions();
    }

    private static SkillLooks LooksBeside(string folder)
    {
        var items = new Dictionary<string, WatchedItem>(StringComparer.Ordinal);
        var settings = Path.Combine(folder, "..", "settings.json");
        if (File.Exists(settings))
        {
            using var json = JsonDocument.Parse(File.ReadAllBytes(settings));
            Collect(json.RootElement, items);
        }
        return new SkillLooks(null, items.GetValueOrDefault);
    }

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
