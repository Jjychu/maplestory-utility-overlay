using System.Text.Json.Nodes;
using MapleOverlay.Core.Settings;
using MapleOverlay.TestSupport;

namespace MapleOverlay.Core.Tests.Settings;

public sealed class SettingsStoreTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "MapleOverlayTests", Guid.NewGuid().ToString("N"));
    private readonly FakeClock _clock = new(utcStart: new DateTimeOffset(2026, 12, 10, 13, 14, 15, TimeSpan.Zero));
    private readonly List<Exception> _errors = [];

    private string SettingsPath => Path.Combine(_dir, "MapleOverlay", "settings.json");

    public void Dispose()
    {
        if (Directory.Exists(_dir))
        {
            Directory.Delete(_dir, recursive: true);
        }
    }

    private SettingsStore NewStore() => new(SettingsPath, _clock, _errors.Add);

    private void WriteFile(string text)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(SettingsPath)!);
        File.WriteAllText(SettingsPath, text);
    }

    private string[] Backups() =>
        Directory.GetFiles(Path.GetDirectoryName(SettingsPath)!, "settings.json.*.bak").Select(Path.GetFileName).ToArray()!;

    [Fact]
    public void Default_path_is_in_appdata()
    {
        var expected = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "MapleOverlay", "settings.json");

        Assert.Equal(expected, SettingsStore.DefaultPath);
    }

    [Fact]
    public void Missing_file_gives_defaults_and_writes_nothing()
    {
        var store = NewStore();

        var settings = store.Module("fatal").Get<TestSettings>();

        Assert.Equal(new TestSettings().Size, settings.Size);
        Assert.True(settings.Enabled);
        Assert.False(File.Exists(SettingsPath));
        Assert.Empty(_errors);
        Assert.Null(store.BackupPath);
    }

    [Fact]
    public void Module_and_global_sections_round_trip_through_the_file()
    {
        var store = NewStore();
        store.Module("fatal").Set(new TestSettings { Size = 64, Enabled = false, Mode = TestMode.Loud });
        store.Global("updates").Set(new OtherSettings { Name = "x" });

        var reloaded = NewStore();
        var fatal = reloaded.Module("fatal").Get<TestSettings>();

        Assert.Equal(64, fatal.Size);
        Assert.False(fatal.Enabled);
        Assert.Equal(TestMode.Loud, fatal.Mode);
        Assert.Equal("x", reloaded.Global("updates").Get<OtherSettings>().Name);
        Assert.Empty(_errors);
    }

    [Fact]
    public void Writes_schema_version_and_keyed_sections()
    {
        NewStore().Module("skill-notifier").Set(new TestSettings { Size = 10, Mode = TestMode.Loud });

        var root = JsonNode.Parse(File.ReadAllText(SettingsPath))!.AsObject();

        Assert.Equal(SettingsStore.CurrentSchemaVersion, root["schemaVersion"]!.GetValue<int>());
        Assert.NotNull(root["global"]);
        Assert.Equal(10, root["modules"]!["skill-notifier"]!["size"]!.GetValue<int>());
        Assert.Equal("loud", root["modules"]!["skill-notifier"]!["mode"]!.GetValue<string>());
    }

    [Fact]
    public void Global_and_module_sections_with_the_same_key_are_separate()
    {
        var store = NewStore();
        store.Global("fatal").Set(new TestSettings { Size = 1 });
        store.Module("fatal").Set(new TestSettings { Size = 2 });

        Assert.Equal(1, store.Global("fatal").Get<TestSettings>().Size);
        Assert.Equal(2, store.Module("fatal").Get<TestSettings>().Size);
    }

    [Fact]
    public void Get_returns_a_copy()
    {
        var section = NewStore().Module("fatal");
        section.Set(new TestSettings { Size = 5 });

        section.Get<TestSettings>().Size = 99;

        Assert.Equal(5, section.Get<TestSettings>().Size);
    }

    [Fact]
    public void Missing_properties_keep_class_defaults_and_unknown_ones_are_ignored()
    {
        WriteFile("""
            {
              // comments and trailing commas are allowed for hand editing
              "schemaVersion": 1,
              "modules": { "fatal": { "size": 40, "somethingOld": true, } },
            }
            """);

        var settings = NewStore().Module("fatal").Get<TestSettings>();

        Assert.Equal(40, settings.Size);
        Assert.True(settings.Enabled);
        Assert.Empty(_errors);
    }

    [Fact]
    public void Sections_nobody_reads_survive_a_save()
    {
        WriteFile("""{ "schemaVersion": 1, "modules": { "removed-module": { "keep": 1 } } }""");

        NewStore().Module("fatal").Set(new TestSettings());

        var root = JsonNode.Parse(File.ReadAllText(SettingsPath))!;
        Assert.Equal(1, root["modules"]!["removed-module"]!["keep"]!.GetValue<int>());
    }

    [Theory]
    [InlineData("{ not json")]
    [InlineData("")]
    [InlineData("[1, 2]")]
    [InlineData("""{ "modules": {} }""")]
    [InlineData("""{ "schemaVersion": "one" }""")]
    [InlineData("""{ "schemaVersion": 0 }""")]
    [InlineData("""{ "schemaVersion": 1, "modules": [] }""")]
    [InlineData("""{ "schemaVersion": 1, "global": { "updates": 5 } }""")]
    public void Corrupt_file_is_backed_up_and_the_store_starts_fresh(string text)
    {
        WriteFile(text);

        var store = NewStore();

        Assert.Equal(new[] { "settings.json.corrupt-20261210-131415.bak" }, Backups());
        Assert.Equal(text, File.ReadAllText(store.BackupPath!));
        Assert.False(File.Exists(SettingsPath));
        Assert.NotEmpty(_errors);
        Assert.Equal(new TestSettings().Size, store.Module("fatal").Get<TestSettings>().Size);

        store.Module("fatal").Set(new TestSettings { Size = 3 });
        Assert.Equal(3, NewStore().Module("fatal").Get<TestSettings>().Size);
    }

    [Fact]
    public void A_bad_section_does_not_drop_good_ones_read_before_it()
    {
        WriteFile("""{ "schemaVersion": 1, "global": { "a": { "size": 1 } }, "modules": { "fatal": "oops" } }""");

        var store = NewStore();

        Assert.Equal(new TestSettings().Size, store.Global("a").Get<TestSettings>().Size);
        Assert.Single(Backups());
    }

    [Fact]
    public void Newer_schema_version_is_backed_up_under_its_version()
    {
        WriteFile($$"""{ "schemaVersion": {{SettingsStore.CurrentSchemaVersion + 1}}, "modules": {} }""");

        NewStore();

        Assert.Equal(new[] { $"settings.json.v{SettingsStore.CurrentSchemaVersion + 1}-20261210-131415.bak" }, Backups());
    }

    [Fact]
    public void Repeated_corruption_in_the_same_second_keeps_every_backup()
    {
        WriteFile("bad 1");
        NewStore();
        WriteFile("bad 2");
        NewStore();

        Assert.Equal(2, Backups().Length);
    }

    [Fact]
    public void Section_of_the_wrong_shape_gives_defaults_and_is_kept_until_replaced()
    {
        WriteFile("""{ "schemaVersion": 1, "modules": { "fatal": { "size": "big" } } }""");
        var store = NewStore();

        var settings = store.Module("fatal").Get<TestSettings>();

        Assert.Equal(new TestSettings().Size, settings.Size);
        Assert.Single(_errors);
        Assert.Single(Backups()); // a copy of the section, kept in case the defaults are saved over it
    }

    [Fact]
    public void Save_leaves_no_temp_file()
    {
        NewStore().Module("fatal").Set(new TestSettings());

        Assert.Equal(new[] { "settings.json" }, Directory.GetFiles(Path.GetDirectoryName(SettingsPath)!).Select(Path.GetFileName));
    }

    [Fact]
    public void Failed_save_is_reported_not_thrown_and_keeps_the_value_in_memory()
    {
        var store = NewStore();
        Directory.CreateDirectory(SettingsPath); // a directory where the file should be: the save must fail

        store.Module("fatal").Set(new TestSettings { Size = 7 });

        Assert.Single(_errors);
        Assert.Equal(7, store.Module("fatal").Get<TestSettings>().Size);
        Directory.Delete(SettingsPath);
        Assert.True(store.Flush()); // nothing left to retry after the test
    }

    [Theory]
    [InlineData("")]
    [InlineData("Fatal")]
    [InlineData("a b")]
    [InlineData("../x")]
    public void Rejects_invalid_keys(string key)
    {
        var store = NewStore();

        Assert.Throws<ArgumentException>(() => store.Module(key));
        Assert.Throws<ArgumentException>(() => store.Global(key));
    }

    [Fact]
    public void Set_rejects_values_that_are_not_json_objects()
    {
        var section = NewStore().Module("fatal");

        Assert.Throws<ArgumentException>(() => section.Set(new[] { 1, 2 }));
    }

    [Fact]
    public void In_memory_fake_behaves_like_a_section()
    {
        var section = new InMemorySettingsSection("fatal");
        Assert.Equal(new TestSettings().Size, section.Get<TestSettings>().Size);

        section.Set(new TestSettings { Size = 9, Mode = TestMode.Loud });

        Assert.Equal(9, section.Get<TestSettings>().Size);
        Assert.Equal(TestMode.Loud, section.Get<TestSettings>().Mode);
        Assert.Equal(1, section.SaveCount);
    }

    public enum TestMode
    {
        Quiet,
        Loud,
    }

    [Fact]
    public void A_section_that_cannot_be_read_is_kept_in_a_copy_before_defaults_replace_it()
    {
        WriteFile("""{ "schemaVersion": 1, "modules": { "fatal": { "size": 40, "mode": "NoSuchMode" } } }""");
        var store = NewStore();

        var settings = store.Module("fatal").Get<TestSettings>();
        store.Module("fatal").Get<TestSettings>(); // a second failed read doesn't write a second copy
        store.Module("fatal").Set(settings); // the defaults now replace it in the file

        var copy = Assert.Single(Backups());
        Assert.StartsWith("settings.json.fatal.unreadable-", copy);
        Assert.Contains("NoSuchMode", File.ReadAllText(Path.Combine(Path.GetDirectoryName(SettingsPath)!, copy)));
        Assert.DoesNotContain("NoSuchMode", File.ReadAllText(SettingsPath));
    }

    public sealed class TestSettings
    {
        public int Size { get; set; } = 32;

        public bool Enabled { get; set; } = true;

        public TestMode Mode { get; set; }
    }

    public sealed class OtherSettings
    {
        public string Name { get; set; } = "";
    }
}
