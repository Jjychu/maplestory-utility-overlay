using System.IO;
using System.Text.Json;
using System.Text.Json.Nodes;
using MapleOverlay.Features.DamageGraph;

namespace MapleOverlay.Features.Tests.DamageGraph;

public sealed class FightFileStoreTests : IDisposable
{
    private readonly string _folder = Path.Combine(Path.GetTempPath(), "MapleOverlayTests", Guid.NewGuid().ToString("N"), "fights");
    private readonly FightFileStore _store;

    public FightFileStoreTests() => _store = new FightFileStore(_folder);

    public void Dispose()
    {
        if (Directory.Exists(Path.GetDirectoryName(_folder)))
        {
            Directory.Delete(Path.GetDirectoryName(_folder)!, recursive: true);
        }
    }

    // Started at a local time, so the file name is the same whatever the time zone of the PC.
    private static SavedFight Fight(double seconds = 65.25, int minute = 5) => new()
    {
        Kind = FightKind.Boss,
        StartedUtc = new DateTimeOffset(new DateTime(2026, 3, 4, 21, minute, 6, DateTimeKind.Local)).ToUniversalTime(),
        Seconds = seconds,
        Damage = [new DamageReading(0.5, 0), new DamageReading(1.625, 2_205_460_638_112_000)],
        BossHp = [new HpReading(0.25, 100), new HpReading(65.25, 0.1)],
        Marks = [new FightMark(3, FightMarkTypes.SkillUsed, "skill-notifier-1"), new FightMark(4, FightMarkTypes.BindAppeared, null)],
        Names = new Dictionary<string, string> { ["skill-notifier-1"] = "Orbit" },
    };

    [Fact]
    public void A_fight_comes_back_as_it_was_saved_from_a_file_named_by_its_local_time()
    {
        Assert.Null(_store.LoadLast()); // no folder yet

        _store.Save(Fight());

        Assert.Equal(["2026-03-04_21-05-06.json"], Directory.GetFiles(_folder).Select(Path.GetFileName));
        var (saved, loaded) = (Fight(), _store.LoadLast()!);
        Assert.Equal(saved.Kind, loaded.Kind);
        Assert.Equal(saved.StartedUtc, loaded.StartedUtc);
        Assert.Equal(saved.Seconds, loaded.Seconds);
        Assert.Equal(saved.Damage, loaded.Damage);
        Assert.Equal(saved.BossHp, loaded.BossHp);
        Assert.Equal(saved.Marks, loaded.Marks);
        Assert.Equal(saved.Names, loaded.Names);
    }

    [Fact]
    public void Fights_are_listed_newest_first_and_loaded_by_name()
    {
        Assert.Empty(_store.List()); // no folder yet
        _store.Save(Fight(seconds: 10, minute: 5));
        _store.Save(Fight(seconds: 20, minute: 6));
        File.WriteAllText(Path.Combine(_folder, "2026-03-04_21-07-06.json"), "{");

        Assert.Equal(["2026-03-04_21-07-06", "2026-03-04_21-06-06", "2026-03-04_21-05-06"], _store.List());
        Assert.Equal([null, 20, 10], _store.List().Select(n => _store.Load(n)?.Seconds));
        Assert.Null(_store.Load("gone"));
        Assert.Equal(20, _store.LoadLast()!.Seconds);
    }

    [Fact]
    public void A_fight_from_a_video_is_listed_by_when_it_was_made()
    {
        _store.Save(Fight(seconds: 10, minute: 5));
        var made = new DateTimeOffset(new DateTime(2026, 3, 9, 8, 0, 0, DateTimeKind.Local));
        _store.Save(Fight(seconds: 20, minute: 1) with { MadeUtc = made });

        Assert.Equal(["2026-03-09_08-00-00", "2026-03-04_21-05-06"], _store.List());
        Assert.Contains("2026-03-09 08:00", _store.LoadLast()!.Describe());
        Assert.EndsWith("from a video of 2026-03-04 21:01", _store.LoadLast()!.Describe());
    }

    [Fact]
    public void Only_the_newest_temporary_fights_are_kept_and_one_the_player_did_something_with_stays()
    {
        var store = new FightFileStore(_folder, File.Delete);
        store.Save(Fight(minute: 0)); // not temporary
        for (var minute = 1; minute <= 5; minute++)
        {
            store.Save(Fight(minute: minute) with { Temporary = true }, [1]);
        }
        store.Keep("2026-03-04_21-01-06");
        store.Rename("2026-03-04_21-02-06", "Clear");
        Assert.False(store.Load("2026-03-04_21-01-06")!.Temporary);

        store.TrimTemporary(2);

        Assert.Equal([5, 4, 2, 1, 0], store.List().Select(n => int.Parse(n[14..16], System.Globalization.CultureInfo.InvariantCulture)));
        Assert.Equal(4, Directory.GetFiles(_folder, "*.jpg").Length);
        store.TrimTemporary(0); // the newest stays in any case
        Assert.Equal(4, store.List().Count);
    }

    [Fact]
    public void The_picture_is_beside_its_fight_and_can_be_deleted_apart_from_it()
    {
        var recycled = new List<string>();
        var store = new FightFileStore(_folder, path =>
        {
            recycled.Add(Path.GetFileName(path));
            File.Delete(path);
        });
        store.Save(Fight(minute: 5), [1, 2, 3]);
        store.Save(Fight(minute: 6), null);
        var (with, without) = ("2026-03-04_21-05-06", "2026-03-04_21-06-06");
        Assert.Equal([without, with], store.List());
        Assert.Equal([1, 2, 3], store.Picture(with));
        Assert.Null(store.Picture(without));

        store.DeletePicture(without); // nothing to delete
        store.DeletePicture(with);
        Assert.Null(store.Picture(with));
        Assert.NotNull(store.Load(with));

        store.Save(Fight(minute: 7), [4]);
        store.Delete("2026-03-04_21-07-06");
        Assert.Equal([without, with], store.List());
        Assert.Equal([with + ".jpg", "2026-03-04_21-07-06.jpg", "2026-03-04_21-07-06.json"], recycled);
    }

    [Fact]
    public void A_fight_is_saved_also_when_its_picture_cant_be()
    {
        Directory.CreateDirectory(Path.Combine(_folder, "2026-03-04_21-05-06.jpg")); // in the picture's way
        _store.Save(Fight(), [1]);

        Assert.NotNull(_store.LoadLast());
        Assert.Empty(Directory.GetFiles(_folder, "*.tmp"));
    }

    [Fact]
    public void A_name_is_kept_in_the_file_and_nothing_else_in_it_changes()
    {
        _store.Save(Fight());
        var name = _store.List()[0];
        var path = Path.Combine(_folder, name + ".json");
        File.WriteAllText(path, "{\"added\":1," + File.ReadAllText(path)[1..]);
        var before = File.ReadAllText(path);

        _store.Rename(name, "  Second try ");
        Assert.Equal("Second try", _store.Load(name)!.Title);
        Assert.StartsWith("Second try, ", _store.Load(name)!.Describe());
        _store.SetGroup(name, "Weekly");
        Assert.Equal(("Second try", "Weekly"), (_store.Load(name)!.Title, _store.Load(name)!.Group));
        _store.SetGroup(name, null);
        _store.SetNotes(name, "Died twice.\nNo bind in phase 2.");
        Assert.Equal("Died twice.\nNo bind in phase 2.", _store.Load(name)!.Notes);
        _store.SetNotes(name, "");
        _store.SetIgnoredBursts(name, [12.5, 80]);
        Assert.Equal([12.5, 80], _store.Load(name)!.IgnoredBursts!);
        _store.SetIgnoredBursts(name, []);
        _store.Rename(name, " ");
        Assert.Null(_store.Load(name)!.Title);
        Assert.True(JsonNode.DeepEquals(JsonNode.Parse(before), JsonNode.Parse(File.ReadAllText(path))));
    }

    [Fact]
    public void The_boss_and_a_linked_video_are_kept_in_the_file_and_taken_out_again()
    {
        _store.Save(Fight());
        var name = _store.List()[0];
        var path = Path.Combine(_folder, name + ".json");
        var before = File.ReadAllText(path);

        _store.SetBoss(name, " Big Slime ");
        _store.SetRecording(name, @"C:\Videos\fight.mp4", -2.5);
        var fight = _store.Load(name)!;
        Assert.Equal(("Big Slime", @"C:\Videos\fight.mp4", -2.5), (fight.Boss, fight.Recording, fight.RecordingStart));

        _store.SetRecording(name, @"C:\Videos\other.mp4", null); // the start isn't known
        fight = _store.Load(name)!;
        Assert.Equal((@"C:\Videos\other.mp4", null), (fight.Recording, fight.RecordingStart));

        _store.SetRecording(name, @"C:\Videos\other.mp4", 0);
        Assert.Equal(0, _store.Load(name)!.RecordingStart);
        _store.SetRecording(name, " ", 4); // no video, so no start either
        _store.SetBoss(name, null);
        Assert.True(JsonNode.DeepEquals(JsonNode.Parse(before), JsonNode.Parse(File.ReadAllText(path))));
    }

    [Fact]
    public void The_file_holds_exactly_the_agreed_fields_and_short_arrays()
    {
        _store.Save(Fight());

        using var json = JsonDocument.Parse(File.ReadAllText(Directory.GetFiles(_folder).Single()));
        var root = json.RootElement;
        Assert.Equal(
            ["version", "kind", "startedUtc", "seconds", "damage", "bossHp", "marks", "names"], // no character's name
            root.EnumerateObject().Select(p => p.Name));
        Assert.Equal(1, root.GetProperty("version").GetInt32());
        Assert.Equal("boss", root.GetProperty("kind").GetString());
        Assert.Equal("[[0.5,0],[1.625,2205460638112000]]", root.GetProperty("damage").GetRawText());
        Assert.Equal("[[0.25,100],[65.25,0.1]]", root.GetProperty("bossHp").GetRawText());
        Assert.Equal("[[3,\"skill-used\",\"skill-notifier-1\"],[4,\"bind-appeared\",null]]", root.GetProperty("marks").GetRawText());
        Assert.Equal("{\"skill-notifier-1\":\"Orbit\"}", root.GetProperty("names").GetRawText());
    }

    [Fact]
    public void A_file_from_before_names_were_saved_still_loads()
    {
        Directory.CreateDirectory(_folder);
        File.WriteAllText(
            Path.Combine(_folder, "2026-01-01_00-00-00.json"),
            "{\"version\":1,\"kind\":\"boss\",\"startedUtc\":\"2026-01-01T00:00:00+00:00\",\"seconds\":5,\"damage\":[],\"bossHp\":[],"
            + "\"marks\":[[3,\"skill-used\",\"skill-notifier-1\"]]}");

        var fight = _store.LoadLast()!;

        Assert.Single(fight.Marks);
        Assert.Empty(fight.Names);
    }

    [Fact]
    public void Two_fights_with_the_same_start_are_both_kept_and_the_later_one_is_the_last()
    {
        _store.Save(Fight(seconds: 10));
        _store.Save(Fight(seconds: 20));

        Assert.Equal(2, Directory.GetFiles(_folder, "*.json").Length);
        Assert.Equal(20, _store.LoadLast()!.Seconds);
    }

    [Fact]
    public void Files_that_cannot_be_used_are_passed_over_and_left_alone()
    {
        _store.Save(Fight(seconds: 10));
        File.WriteAllText(Path.Combine(_folder, "2027-01-01_00-00-00.json"), "{ \"version\": 1, \"kind\"");
        File.WriteAllText(Path.Combine(_folder, "2027-01-02_00-00-00.json"), "{ \"version\": 1 }");
        File.WriteAllText(
            Path.Combine(_folder, "2027-01-03_00-00-00.json"),
            "{ \"version\": 2, \"kind\": \"boss\", \"startedUtc\": \"2027-01-03T00:00:00+00:00\", \"seconds\": 5 }");
        File.WriteAllText(Path.Combine(_folder, "2027-01-04_00-00-00.json.tmp"), "half");

        Assert.Equal(10, _store.LoadLast()!.Seconds);
        Assert.Equal(5, Directory.GetFiles(_folder).Length);
    }

    [Fact]
    public void A_folder_that_cannot_be_made_throws_for_the_module_to_report()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(_folder)!);
        File.WriteAllText(_folder, "a file where the folder should be");

        Assert.ThrowsAny<Exception>(() => _store.Save(Fight()));
    }

    [Fact]
    public void The_line_on_the_page_says_what_when_how_long_and_how_much()
    {
        Assert.Equal("Boss Fight, 2026-03-04 21:05, 1:05 long, 2,205.5T damage, boss HP 100.0% to 0.1%", Fight().Describe());
        var run = Fight(seconds: 600) with { Kind = FightKind.Run, Damage = [], BossHp = [] };
        Assert.Equal("Run Without a Boss, 2026-03-04 21:05, 10:00 long, no damage read", run.Describe());
        Assert.Equal(["950", "12.5M", "3B", "1T"], new[] { 950, 12_500_000, 3_000_000_000, 1_000_000_000_000 }.Select(SavedFight.Short));
    }
}
