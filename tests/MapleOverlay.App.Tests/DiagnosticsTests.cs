using System.Diagnostics;
using System.IO;
using MapleOverlay.App.Diagnostics;

namespace MapleOverlay.App.Tests;

public sealed class DiagnosticsTests : IDisposable
{
    private readonly string _folder = Path.Combine(Path.GetTempPath(), "MapleOverlayTests-" + Guid.NewGuid().ToString("N"));

    private string LogPath => Path.Combine(_folder, AppLog.FileName);

    public void Dispose()
    {
        if (Directory.Exists(_folder))
        {
            Directory.Delete(_folder, recursive: true);
        }
    }

    [Fact]
    public void Log_writes_the_time_level_and_message()
    {
        var log = new AppLog(_folder, now: () => new DateTime(2026, 1, 2, 3, 4, 5));

        log.TraceEvent(null, "test", TraceEventType.Warning, 0, "Capture failed: {0}", "gone");

        Assert.Equal("2026-01-02 03:04:05.000 Warning: Capture failed: gone", File.ReadAllLines(LogPath).Single());
    }

    [Fact]
    public void Log_keeps_one_older_file_once_it_is_full()
    {
        var log = new AppLog(_folder, maxBytes: 10);

        log.WriteLine("first");
        log.WriteLine("second");
        log.WriteLine("third");

        Assert.EndsWith("third", File.ReadAllLines(LogPath).Single());
        Assert.EndsWith("second", File.ReadAllLines(Path.Combine(_folder, AppLog.OldFileName)).Single());
    }

    [Fact]
    public void Log_that_cannot_be_written_is_skipped()
    {
        Directory.CreateDirectory(LogPath); // a folder where the file should be

        new AppLog(_folder).WriteLine("lost");
    }

    [Fact]
    public void Error_after_start_is_reported_once_and_keeps_running()
    {
        var told = new List<string>();
        var quits = 0;
        var crashes = new CrashReporter(told.Add, () => quits++) { Started = true };

        crashes.OnUiError(new InvalidOperationException("one"));
        crashes.OnUiError(new InvalidOperationException("two"));

        Assert.Contains(AppLog.FileName, Assert.Single(told));
        Assert.Equal(0, quits);
    }

    [Fact]
    public void Error_during_startup_quits()
    {
        var quits = 0;

        new CrashReporter(_ => { }, () => quits++).OnUiError(new InvalidOperationException("startup"));

        Assert.Equal(1, quits);
    }

    [Fact]
    public void Only_one_copy_holds_the_instance_until_it_quits()
    {
        var name = @"Local\MapleOverlayTests-" + Guid.NewGuid().ToString("N");
        using (var first = SingleInstance.TryAcquire(TimeSpan.Zero, name))
        {
            Assert.NotNull(first);
            Assert.False(AcquireOnAnotherThread(name));
        }

        Assert.True(AcquireOnAnotherThread(name));
    }

    // A mutex lets its own thread in again, so a second copy has to be another thread.
    private static bool AcquireOnAnotherThread(string name)
    {
        var acquired = false;
        var thread = new Thread(() =>
        {
            using var instance = SingleInstance.TryAcquire(TimeSpan.Zero, name);
            acquired = instance is not null;
        });
        thread.Start();
        thread.Join();
        return acquired;
    }
}
