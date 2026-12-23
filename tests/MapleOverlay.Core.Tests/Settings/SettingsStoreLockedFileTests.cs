using MapleOverlay.Core.Settings;
using MapleOverlay.TestSupport;

namespace MapleOverlay.Core.Tests.Settings;

/// <summary>
/// The settings file held by another program, at start or while saving. A file is held with a real handle; since only
/// Windows enforces those, the tests that need one do nothing elsewhere.
/// </summary>
public sealed class SettingsStoreLockedFileTests : IDisposable
{
    private const string SixCharacters = """
        {
          "schemaVersion": 1,
          "global": {
            "characters": { "names": ["a", "b", "c", "d", "e", "f"] },
            "character-1-skills": { "names": ["x"] }
          },
          "modules": { "fatal": { "names": ["y"] } }
        }
        """;

    private readonly string _dir = Path.Combine(Path.GetTempPath(), "MapleOverlayTests", Guid.NewGuid().ToString("N"));
    private readonly FakeClock _clock = new(utcStart: new DateTimeOffset(2026, 12, 10, 13, 14, 15, TimeSpan.Zero));
    private readonly List<Exception> _errors = [];
    private readonly List<TimeSpan> _waits = [];
    private readonly Queue<(TimeSpan Delay, Action Run)> _scheduled = new();
    private Action<int>? _onWait;

    private string SettingsPath => Path.Combine(_dir, "settings.json");

    public SettingsStoreLockedFileTests() => Directory.CreateDirectory(_dir);

    public void Dispose() => Directory.Delete(_dir, recursive: true);

    private SettingsStore NewStore() => new(SettingsPath, _clock, _errors.Add, new SettingsRetry
    {
        Wait = delay =>
        {
            _waits.Add(delay);
            _onWait?.Invoke(_waits.Count);
        },
        Schedule = (delay, run) => _scheduled.Enqueue((delay, run)),
    });

    private void RunScheduled() => _scheduled.Dequeue().Run();

    private FileStream Hold(FileShare share = FileShare.None) => new(SettingsPath, FileMode.Open, FileAccess.Read, share);

    private string[] OtherFiles() =>
        Directory.GetFiles(_dir).Select(p => Path.GetFileName(p)).Where(n => n != "settings.json").Order().ToArray();

    private static string[] Names(ISettingsSection section) => section.Get<Named>().Names;

    [Fact]
    public void Locked_at_start_and_released_while_retrying_loads_everything()
    {
        if (!OperatingSystem.IsWindows())
        {
            return;
        }
        File.WriteAllText(SettingsPath, SixCharacters);
        var held = Hold();
        _onWait = wait =>
        {
            if (wait == 3)
            {
                held.Dispose();
            }
        };

        var store = NewStore();
        store.Global("other").Set(new Named { Names = ["new"] });

        Assert.Equal(3, _waits.Count);
        Assert.Equal(SettingsLoadState.Loaded, store.LoadState);
        Assert.Empty(_errors);
        Assert.Empty(OtherFiles());
        _onWait = null;
        var reloaded = NewStore();
        Assert.Equal(6, Names(reloaded.Global("characters")).Length);
        Assert.Equal(["y"], Names(reloaded.Module("fatal")));
        Assert.Equal(["new"], Names(reloaded.Global("other")));
    }

    [Fact]
    public void The_wait_at_start_is_bounded()
    {
        if (!OperatingSystem.IsWindows())
        {
            return;
        }
        File.WriteAllText(SettingsPath, SixCharacters);
        using var held = Hold();

        NewStore();

        Assert.InRange(_waits.Sum(w => w.TotalSeconds), 1, 2);
    }

    [Fact]
    public void Locked_throughout_leaves_the_file_alone_and_keeps_changes_beside_it()
    {
        if (!OperatingSystem.IsWindows())
        {
            return;
        }
        File.WriteAllText(SettingsPath, SixCharacters);
        using (Hold())
        {
            var store = NewStore();
            Assert.Equal(SettingsLoadState.Unavailable, store.LoadState);
            Assert.Null(store.UnsavedPath);
            Assert.Null(store.BackupPath);
            Assert.Single(_errors);

            store.Global("characters").Set(new Named { Names = ["first"] });
            store.Module("fatal").Set(new Named { Names = ["changed"] });

            Assert.Equal(SettingsLoadState.Unavailable, store.LoadState);
            Assert.False(store.HasUnsavedChanges);
            Assert.Equal(["settings.json.unsaved-20261210-131415.bak"], OtherFiles());
            Assert.Equal(["changed"], Names(new SettingsStore(store.UnsavedPath!, _clock).Module("fatal")));
        }

        Assert.Equal(SixCharacters, File.ReadAllText(SettingsPath));
    }

    [Fact]
    public void Released_after_loading_gave_up_still_never_overwrites_a_healthy_file()
    {
        if (!OperatingSystem.IsWindows())
        {
            return;
        }
        File.WriteAllText(SettingsPath, SixCharacters);
        SettingsStore store;
        using (Hold())
        {
            store = NewStore();
        }

        // What the app does at once when it finds no characters, from a list it keeps in memory from then on.
        store.Global("characters").Set(new Named { Names = ["first"] });
        store.Global("characters").Set(new Named { Names = ["first", "second"] });

        Assert.Equal(SettingsLoadState.Unavailable, store.LoadState);
        Assert.Equal(["first", "second"], Names(store.Global("characters")));
        Assert.Equal(SixCharacters, File.ReadAllText(SettingsPath));
        Assert.Equal(["settings.json.unsaved-20261210-131415.bak"], OtherFiles());

        var next = NewStore();
        Assert.Equal(SettingsLoadState.Loaded, next.LoadState);
        Assert.Equal(6, Names(next.Global("characters")).Length);
    }

    [Fact]
    public void A_locked_file_that_turns_out_corrupt_is_put_aside_before_the_first_save()
    {
        if (!OperatingSystem.IsWindows())
        {
            return;
        }
        File.WriteAllText(SettingsPath, "{ not json");
        SettingsStore store;
        using (Hold())
        {
            store = NewStore();
            store.Module("fatal").Set(new Named { Names = ["1"] });
            Assert.NotNull(store.UnsavedPath);
        }

        store.Module("fatal").Set(new Named { Names = ["2"] });

        Assert.Equal(SettingsLoadState.BadFileReplaced, store.LoadState);
        Assert.Equal("{ not json", File.ReadAllText(store.BackupPath!));
        Assert.Null(store.UnsavedPath);
        Assert.Equal(["settings.json.corrupt-20261210-131415.bak"], OtherFiles());
        Assert.Equal(["2"], Names(NewStore().Module("fatal")));
    }

    [Fact]
    public void A_locked_file_that_is_gone_later_is_replaced()
    {
        if (!OperatingSystem.IsWindows())
        {
            return;
        }
        File.WriteAllText(SettingsPath, SixCharacters);
        SettingsStore store;
        using (Hold())
        {
            store = NewStore();
        }
        File.Delete(SettingsPath);

        store.Module("fatal").Set(new Named { Names = ["1"] });

        Assert.Equal(SettingsLoadState.Loaded, store.LoadState);
        Assert.Equal(["1"], Names(NewStore().Module("fatal")));
        Assert.Empty(OtherFiles());
    }

    [Fact]
    public void A_corrupt_file_that_can_be_read_but_not_moved_is_copied()
    {
        if (!OperatingSystem.IsWindows())
        {
            return;
        }
        File.WriteAllText(SettingsPath, "{ not json");
        using (Hold(FileShare.Read))
        {
            var store = NewStore();

            Assert.Equal(SettingsLoadState.BadFileReplaced, store.LoadState);
            Assert.Equal("{ not json", File.ReadAllText(store.BackupPath!));
            Assert.Empty(_waits); // readable: nothing to wait for
        }
    }

    [Fact]
    public void A_save_refused_once_is_retried_without_waiting_in_Set()
    {
        if (!OperatingSystem.IsWindows())
        {
            return;
        }
        File.WriteAllText(SettingsPath, SixCharacters);
        var store = NewStore();
        using (Hold(FileShare.Read))
        {
            store.Module("fatal").Set(new Named { Names = ["1"] });
        }
        Assert.True(store.HasUnsavedChanges);
        Assert.Empty(_waits);
        Assert.Single(_errors);
        Assert.Equal(SixCharacters, File.ReadAllText(SettingsPath));

        store.Module("fatal").Set(new Named { Names = ["2"] }); // allowed now

        Assert.False(store.HasUnsavedChanges);
        Assert.Equal(["2"], Names(NewStore().Module("fatal")));
        RunScheduled(); // the retry finds nothing left to do
        Assert.Empty(_scheduled);
        Assert.Single(_errors);
        Assert.Empty(OtherFiles());
    }

    [Fact]
    public void A_refused_save_reaches_the_disk_with_no_later_Set()
    {
        if (!OperatingSystem.IsWindows())
        {
            return;
        }
        File.WriteAllText(SettingsPath, SixCharacters);
        var store = NewStore();
        using (Hold(FileShare.Read))
        {
            store.Module("fatal").Set(new Named { Names = ["1"] });
            store.Module("fatal").Set(new Named { Names = ["2"] });
            Assert.Single(_scheduled); // one retry, however many saves were refused

            var first = _scheduled.Peek().Delay;
            RunScheduled();
            Assert.True(Assert.Single(_scheduled).Delay > first); // still refused: try again, later
            Assert.Single(_errors); // reported once, not at every try
        }

        RunScheduled();

        Assert.False(store.HasUnsavedChanges);
        Assert.Empty(_scheduled);
        var reloaded = NewStore();
        Assert.Equal(["2"], Names(reloaded.Module("fatal")));
        Assert.Equal(6, Names(reloaded.Global("characters")).Length);
    }

    [Fact]
    public void Retries_go_on_for_as_long_as_the_save_is_refused()
    {
        if (!OperatingSystem.IsWindows())
        {
            return;
        }
        File.WriteAllText(SettingsPath, SixCharacters);
        var store = NewStore();
        using (Hold(FileShare.Read))
        {
            store.Module("fatal").Set(new Named { Names = ["1"] });
            for (var i = 0; i < 20; i++)
            {
                RunScheduled();
            }
        }

        RunScheduled();

        Assert.Equal(["1"], Names(NewStore().Module("fatal")));
    }

    [Fact]
    public void Flush_waits_a_little_for_a_refused_save()
    {
        if (!OperatingSystem.IsWindows())
        {
            return;
        }
        File.WriteAllText(SettingsPath, SixCharacters);
        var store = NewStore();
        var held = Hold(FileShare.Read);
        store.Module("fatal").Set(new Named { Names = ["1"] });

        Assert.False(store.Flush());
        Assert.InRange(_waits.Sum(w => w.TotalSeconds), 0.1, 1);

        _waits.Clear();
        _onWait = _ => held.Dispose();
        Assert.True(store.Flush());
        Assert.Single(_waits);
        Assert.Equal(["1"], Names(NewStore().Module("fatal")));
    }

    [Fact]
    public void Flush_with_nothing_to_save_writes_nothing()
    {
        Assert.True(NewStore().Flush());

        Assert.Empty(_waits);
        Assert.False(File.Exists(SettingsPath));
    }

    [Fact]
    public async Task Sets_from_many_threads_while_the_file_is_held_now_and_then_all_reach_the_disk()
    {
        // The real background retry, with short waits.
        var store = new SettingsStore(SettingsPath, _clock, _ => { }, new SettingsRetry
        {
            SaveDelays = [TimeSpan.FromMilliseconds(5)],
        });
        store.Global("start").Set(new Named());

        var writers = Enumerable.Range(0, 4).Select(w => Task.Run(() =>
        {
            for (var i = 0; i <= 25; i++)
            {
                store.Module($"m{w}").Set(new Named { Names = [$"{i}"] });
            }
        })).ToArray();
        for (var i = 0; i < 20; i++)
        {
            try
            {
                using var held = Hold(FileShare.Read);
                await Task.Delay(2);
            }
            catch (IOException)
            {
                // The store is replacing it right now.
            }
            catch (UnauthorizedAccessException)
            {
                // Same.
            }
        }
        await Task.WhenAll(writers);
        for (var i = 0; i < 1000 && store.HasUnsavedChanges; i++)
        {
            await Task.Delay(5);
        }

        Assert.False(store.HasUnsavedChanges);
        var reloaded = NewStore();
        Assert.All(Enumerable.Range(0, 4), w => Assert.Equal(["25"], Names(reloaded.Module($"m{w}"))));
    }

    public sealed class Named
    {
        public string[] Names { get; set; } = [];
    }
}
